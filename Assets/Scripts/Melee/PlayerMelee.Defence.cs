using UnityEngine;

namespace DotGalacticos.Melee
{
    // Oyuncunun savunması: blok, savuşturma, darbe yeme ve öfke.
    // Boşluk tek başına yeter: kollar vuruşun geldiği yana kendiliğinden döner. Fareyle doğru yanı seçmek
    // bloğu kusursuz yapar (hasar geçmez), vuruştan hemen önce basmak ise savuşturur.
    public partial class PlayerMelee
    {
        // Blok bu kadar tutulunca denge erimeye başlar (saniye, saniyede kayıp)
        private const float BlockTire = 1.6f;
        private const float BlockDrain = 14f;

        // Bu süre içinde en çok bu kadar blok savuşturma şansı verir; tuşa durmadan basmak işe yaramasın
        private const float ParrySpam = 0.9f;
        private const int ParryTries = 2;

        private const float BreakTime = 0.95f;

        // Kendiliğinden dönen blok, vuruşa bu kadar kala o yana geçer (saniye)
        private const float AutoTurn = 0.42f;

        // Döndüğü yanda en az bu kadar kalır; darbe biter bitmez öne sıçramaz (saniye)
        private const float AutoStay = 0.45f;

        // Fareyle yan seçen, savuşturmak için bu kadar fazla süre kazanır (saniye)
        private const float PickBonus = 0.06f;

        private BlockSide side;
        // Fareyle seçilen yan; seçilmediyse None
        private BlockSide picked;
        private BlockSide autoSide;
        private float autoUntil;
        private float parryFrom;
        private float blockSince;
        private float parryWindowStart;
        private int parryTries;
        private float staggeredUntil;
        private bool isBounced;

        private Vector3 shove;
        private float swayUntil;

        private float rage;
        private float rageHeldUntil;
        private float handBlood;
        private AudioSource breath;

        public bool IsAlive => enabled && health.CurrentHealth > 0;
        public bool IsUnarmed => guns.IsUnarmed;

        // Vuruş, blok, tutuş ya da sersemlik yok: eğilebilir, atlayabilir
        public bool IsFree => fighter == null || fighter.State == FighterState.Ready;
        public bool IsBlocking => fighter != null && fighter.State == FighterState.Blocking;
        public Vector3 EyePosition => view.EyePosition;

        // İnfaz sırasında kimse vuramaz
        public bool IsUntouchable => fighter != null && fighter.State == FighterState.Finishing;

        public bool IsEnraged { get; private set; }

        // 0-1; göstergede mühür bununla kızarır
        public float Rage => rage / 100f;
        private float RagePower => IsEnraged ? 1.2f : 1f;

        #region Blok

        private void ReadDefence(bool isUnarmed)
        {
            bool wants = isUnarmed && held == null && Input.GetKey(KeyCode.Space);
            if (!wants)
            {
                if (fighter.State == FighterState.Blocking)
                {
                    fighter.State = FighterState.Ready;
                    arms.PushCamera(new Vector3(-0.35f, 0f, 0f) * settings.Camera);
                }
                side = picked = BlockSide.None;
                return;
            }
            bool left = leftAction.IsPressed();
            bool right = rightAction.IsPressed();
            BlockSide pick = left && !right ? BlockSide.Left : right && !left ? BlockSide.Right : BlockSide.None;

            if (fighter.State != FighterState.Blocking)
            {
                if (!CanRaiseBlock())
                    return;
                DropStrike();
                fighter.State = FighterState.Blocking;
                blockSince = parryFrom = Time.time;
                autoUntil = 0f;
                picked = pick;
                isBuffered = false;
                CountTry();
                // Omuzlar kalkar, baş içeri çekilir
                arms.CameraReturn = 19f;
                arms.PushCamera(new Vector3(0.9f, 0f, 0f) * settings.Camera);
                Play(settings.Whoosh, 0.3f, 0.7f);
            }
            else if (pick != picked)
            {
                // Boşluktan hemen sonra yan seçmek yeni bir deneme sayılmaz
                if (pick != BlockSide.None && Time.time - blockSince >= 0.25f)
                {
                    parryFrom = Time.time;
                    CountTry();
                }
                picked = pick;
            }
            side = picked != BlockSide.None ? picked : IncomingSide();
        }

        private void CountTry()
        {
            if (Time.time - parryWindowStart > ParrySpam)
            {
                parryWindowStart = Time.time;
                parryTries = 0;
            }
            parryTries++;
        }

        // Vurmak üzere olan düşmanın geldiği yan
        private BlockSide IncomingSide()
        {
            EnemyMelee attacker = MeleeRing.Attacker;
            if (attacker == null || !attacker.IsStriking(out StrikeKind kind, out bool isOnRight, out float timeLeft) || timeLeft > AutoTurn)
                return Time.time < autoUntil ? autoSide : BlockSide.Front;
            autoSide = Fighter.Needed(kind, isOnRight);
            autoUntil = Time.time + timeLeft + AutoStay;
            return autoSide;
        }

        private bool CanRaiseBlock()
        {
            return fighter.State == FighterState.Ready
                || fighter.State == FighterState.Windup
                || fighter.State == FighterState.Recovery && clock >= 0.3f;
        }

        private void Block()
        {
            guardUntil = Time.time + settings.GuardTime;
            if (Time.time - blockSince > BlockTire && fighter.LoseBalance(BlockDrain * Time.deltaTime))
                BreakGuard();
        }

        // Başladığı vuruştan vazgeçer
        private void DropStrike()
        {
            body.Lunge = Vector3.zero;
            arms.CameraLean = Vector3.zero;
            arms.EndStrike();
            leg.Clear();
            charge = 0f;
        }

        #endregion

        #region Darbe yeme

        // Düşmanın vuruşu oyuncuya ulaştı
        public BlowResult ReceiveBlow(IncomingBlow blow)
        {
            if (!IsAlive || IsUntouchable)
                return BlowResult.Missed;
            // Biri yakasından tutarken ötekinin yumruğu bedavaya gelmesin
            if (fighter.State == FighterState.Grabbed)
                return BlowResult.Missed;

            guardUntil = Time.time + settings.GuardTime;
            bool isUp = fighter.State == FighterState.Blocking;
            bool isPicked = isUp && picked != BlockSide.None;
            bool isRightSide = isUp && (!isPicked || picked == Fighter.Needed(blow.Kind, blow.IsOnRight));
            float weight = blow.Move.Weight;
            // Darbenin geldiği yan (kamera uzayı): sağdan gelen başı sola iter
            float from = blow.Kind == StrikeKind.Straight ? 0f : blow.IsOnRight ? 1f : -1f;

            if (isRightSide && CanParry(isPicked))
            {
                Parry(from);
                return BlowResult.Parried;
            }

            // İtme bloğun üstünden de iter: hasarı az, dengeyi ve gardı bozar
            if (blow.Kind == StrikeKind.Shove)
            {
                health.TakeDamage(2, blow.Point);
                ThrowBack(blow.Direction, 4.6f, 0.38f);
                return BlowResult.Body;
            }

            if (isRightSide)
            {
                // Darbe kollarda bir an asılı kalır, bütün gövde yutar, sonra kollar geri iter
                float hard = Mathf.Sqrt(weight);
                float hold = blow.Move.Freeze * settings.Freeze;
                arms.CameraReturn = 17f;
                arms.PushCamera(new Vector3(-1.5f - 0.5f * weight, -2.4f * from, 2f * from) * (hard * settings.Camera));
                // Yumuşak blokta baş da geri itilir
                Jerk(
                    new Vector3(-1.6f, -2f * from, 1.8f * from) * (isPicked ? 0.5f * hard : hard),
                    new Vector3(-0.012f * from, -0.012f, -0.035f) * (isPicked ? 0.6f * hard : hard), hold);
                arms.Brace(new Vector3(-0.05f * from, isPicked ? 0f : -0.012f, isPicked ? -0.05f : -0.085f) * hard, hold);
                Play(settings.Thud, 1f, Mathf.Max(0.65f, 1.05f - 0.16f * weight));
                Play(settings.Flesh, 0.6f, 0.68f);
                if (weight > 1.3f)
                    Play(settings.Thud, 0.8f, 0.5f);
                // Doğru yanı kendi seçen hiç yara almaz
                int leaked = isPicked ? 0 : Mathf.RoundToInt(blow.Damage * settings.BlockedDamage);
                if (leaked > 0)
                    health.TakeDamage(leaked, blow.Point);
                shove += Flat(blow.Direction) * ((isPicked ? 0.6f : 1.2f) * weight);
                blocksDone++;
                Tell(MeleeDeed.Blocked);
                AddRage(isPicked ? 6f : 3f);
                if (fighter.LoseBalance(blow.Move.Balance * (isPicked ? 0.4f : 0.75f)))
                    BreakGuard();
                return BlowResult.Blocked;
            }

            // Yanlış yanı kapatan blok darbenin yarısını keser
            float share = isUp ? settings.WrongBlockDamage : 1f;
            health.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(blow.Damage * share)), blow.Point);
            AddRage(4f);

            float power = weight * Mathf.Lerp(0.6f, 1f, share);
            FeelBlow(blow, from, share);
            shove += Flat(blow.Direction) * (1.9f * power);

            if (!IsAlive)
                return BlowResult.Head;

            bool isBroken = fighter.LoseBalance(blow.Move.Balance * 0.85f * share);
            if (isBroken)
                BreakGuard();
            else if (weight > 1.3f || fighter.State == FighterState.Windup)
                // Ağır darbe elindeki vuruşu yarıda keser; hafifi sadece sarsar
                Stagger(0.18f + 0.1f * weight);
            if (weight > 1.5f && held != null)
                LoseHold(0.2f);
            return blow.Kind == StrikeKind.Kick ? BlowResult.Body : BlowResult.Head;
        }

        private bool CanParry(bool isPicked)
        {
            return Time.time - parryFrom <= settings.ParryWindow + (isPicked ? PickBonus : 0f) && parryTries <= ParryTries;
        }

        private float sweepUntil;
        private float sweepSide;

        private void Parry(float from)
        {
            // Bloklayan kol, gelen kolu dışarı süpürür
            sweepUntil = Time.time + 0.2f;
            sweepSide = from != 0f ? from : 1f;
            parriesDone++;
            Tell(MeleeDeed.Parried);
            // Keskin ses, bloklayan kol darbeyi dışarı iter
            arms.CameraReturn = 26f;
            arms.PushCamera(new Vector3(-1.2f, 1.6f * from, -1.4f * from) * settings.Camera);
            arms.Brace(new Vector3(0f, 0.012f, 0.05f), 0.06f * settings.Freeze);
            Play(settings.Thud, 1f, 0.6f);
            Play(settings.Bone, 1f, 1.55f);
            Play(settings.Thud, 0.8f, 1.6f);
            Play(settings.Whoosh, 0.8f, 1.4f);
            AddRage(14f);
            parryTries = 0;
            // Karşılık vuruşu seri sayılır ve hızlı çıkar
            hasLanded = true;
            chain = 2;
            chainUntil = Time.time + 0.9f;
        }

        // Denge bitti: kollar düşer, kısa süre savunmasız kalır
        private void BreakGuard()
        {
            Stagger(BreakTime);
            swayUntil = Time.time + BreakTime;
            // Dizinin üstüne çöker, başı öne düşer, gözü kararır
            Jerk(new Vector3(9f, 0f, 6f), new Vector3(0.03f, -0.05f, 0.04f), 0.09f);
            flinch.Daze(0.6f);
            hurtScreen.Blackout(0.6f);
            Groan(1.6f);
            Play(settings.Thud, 1f, 0.5f);
            LoseHold(0f);
        }

        private void Stagger(float seconds)
        {
            if (fighter.State == FighterState.Grabbing || fighter.State == FighterState.Finishing)
                return;
            grabber = null;
            DropStrike();
            isBuffered = false;
            side = picked = BlockSide.None;
            staggeredUntil = Mathf.Max(staggeredUntil, Time.time + seconds);
            fighter.State = FighterState.Staggered;
        }

        // Vuruş düşmanın kolunda kaldı ya da savuşturuldu
        private void BounceOff(BlowResult result)
        {
            isBounced = true;
            hasLanded = false;
            chain = 0;
            Play(settings.Thud, 0.9f, 1.2f);
            if (result == BlowResult.Blocked)
                return;
            Play(settings.Bone, 0.8f, 1.5f);
            float turn = isRight ? 1f : -1f;
            arms.PushCamera(new Vector3(0.8f, 2.6f * turn, -2f * turn) * settings.Camera);
            if (fighter.LoseBalance(22f))
                BreakGuard();
            else
                Stagger(0.45f);
            arms.Jolt(new Vector3(0.16f, 0.03f, -0.1f));
        }

        #endregion

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.normalized;
        }

        // Her karede: ellerin durduğu yer, yürüme hızı, sersemlik, öfke
        private void TendBody(bool isUnarmed)
        {
            float deltaTime = Time.deltaTime;
            bool isBroken = fighter.State == FighterState.Staggered && Time.time < swayUntil;
            PlaceStance(isBroken);

            body.Pace =
                fighter.State == FighterState.Finishing || fighter.State == FighterState.Grabbed || isBound || IsLeaping ? 0f
                : flung != Vector3.zero || view.Floored > 0.05f ? 0.2f
                : isBroken ? 0.25f
                : Time.time - winceFrom < 0.4f ? 0.55f
                : held != null ? 0.5f
                : fighter.State == FighterState.Blocking ? 0.6f
                : 1f;

            arms.Loose = Mathf.MoveTowards(arms.Loose, fighter.State == FighterState.Ready ? 1f : 0f, 6f * deltaTime);
            // Yakasından tutulunca düşmanın bileklerini kavrar
            arms.Curl = fighter.State == FighterState.Grabbed ? 0.55f : fighter.State == FighterState.Finishing ? grasp : 1f;
            TendFlung(deltaTime);

            // Darbenin ittiği kadar kayar. Vuruşun kendi atılması sürerken onu bozmaz.
            if (shove.sqrMagnitude > 0.0025f)
            {
                if (fighter.State != FighterState.Strike && fighter.State != FighterState.Finishing)
                    body.Lunge = shove * 2.4f;
                shove *= Mathf.Exp(-8f * deltaTime);
                if (shove.sqrMagnitude <= 0.0025f)
                {
                    shove = Vector3.zero;
                    if (fighter.State != FighterState.Strike)
                        body.Lunge = Vector3.zero;
                }
            }

            if (isBroken)
                arms.CameraLean = new Vector3(3f + 2f * Mathf.Sin(Time.time * 3.1f), 2.5f * Mathf.Sin(Time.time * 2.3f), 5f * Mathf.Sin(Time.time * 2.7f));
            else if (fighter.State == FighterState.Staggered || fighter.State == FighterState.Ready || fighter.State == FighterState.Blocking)
                arms.CameraLean = Vector3.zero;

            // Yerdekine vururken eğilir ama ancak oyuncu kendisi yere bakıyorsa, baktığı kadar
            bool isStooping = isUnarmed && target != null && target.IsDown && move != null && !move.IsKick
                && (fighter.State == FighterState.Windup || fighter.State == FighterState.Strike || fighter.State == FighterState.Contact
                    || fighter.State == FighterState.Recovery || Time.time < chainUntil && fighter.State == FighterState.Ready);
            float stoop = isStooping ? Mathf.InverseLerp(20f, 45f, Mathf.DeltaAngle(0f, view.EyeAngles.x))
                : Mathf.Max(crouch, isBroken && Time.time < swayUntil - 0.3f ? KneeDrop : 0f);
            if (isBound && !isToppled)
                stoop = SeatedStoop;
            view.Stoop = Mathf.MoveTowards(view.Stoop, stoop, deltaTime / (isStooping ? 0.13f : 0.3f));

            TendRage(deltaTime);
        }

        private void PlaceStance(bool isBroken)
        {
            HandPose left = settings.LeftGuard;
            HandPose right = settings.RightGuard;
            float turn = 0f;
            Vector3 lean = Vector3.zero;
            float speed = 17f;
            if (isBroken)
            {
                left = right = settings.Broken;
                right.Wrist += new Vector3(0.03f, -0.03f, 0.02f);
                speed = 13f;
            }
            else if (fighter.State == FighterState.Blocking)
            {
                // Kalkarken hızlı, yan değiştirirken gözle görülür bir dönüş; ikisi de yumuşak başlar ve oturur
                speed = Mathf.Lerp(33f, 23f, Mathf.InverseLerp(0.12f, 0.3f, Time.time - blockSince));
                // Denge azaldıkça blok aşağı iner
                Vector3 sag = Vector3.down * (0.06f * Mathf.InverseLerp(0.6f, 0f, fighter.Share));
                if (side == BlockSide.Front)
                    left = right = settings.BlockFront;
                else
                {
                    bool isOnRight = side == BlockSide.Right;
                    left = isOnRight ? settings.BlockOther : settings.BlockSide;
                    right = isOnRight ? settings.BlockSide : settings.BlockOther;
                    turn = isOnRight ? 14f : -14f;
                }
                left.Wrist += sag;
                right.Wrist += sag;
                lean = new Vector3(0f, -0.02f, 0.02f);
                // Savuşturan kol dışarı doğru süpürür
                if (Time.time < sweepUntil)
                {
                    speed = 36f;
                    turn += 16f * sweepSide;
                    Vector3 sweep = new Vector3(0.13f, 0.01f, 0.09f);
                    if (sweepSide > 0f)
                        right.Wrist += sweep;
                    else
                        left.Wrist += sweep;
                }
            }
            else if (fighter.State == FighterState.Grabbed)
            {
                left = right = settings.Clutch;
                speed = 24f;
            }
            // Sol el yakadayken sağ yumruk vurmaya hazır, yüzün önünü kapatmadan yanda bekler
            else if (held != null)
                right.Wrist += new Vector3(0.055f, -0.015f, -0.05f);
            if (fighter.State != FighterState.Blocking && fighter.State != FighterState.Grabbed && !isBroken)
                PlaceWince(ref left, ref right, ref turn, ref lean);
            arms.Rest(left, right, turn, lean, speed);
        }

        #region Öfke

        // Öfke vurdukça, savuşturdukça ve öldürdükçe birikir. Çubuğu yok: eller titrer ve kanlanır, nefes sertleşir.
        private void AddRage(float amount)
        {
            if (!IsRageUnlocked)
                return;
            rage = Mathf.Min(100f, rage + amount);
            rageHeldUntil = Time.time + 5f;
            if (rage >= 100f)
                IsEnraged = true;
        }

        private void CountHit(EnemyReactions enemy, bool isHead, float weight)
        {
            AddRage(4f + 3f * weight + (enemy.IsLifeless ? 15f : 0f));
            if (isHead)
                handBlood = Mathf.Min(1f, handBlood + 0.06f * weight);
            if (enemy != held)
                return;
            holdHits++;
            if (move.IsKnee)
                FoldHeld();
        }

        private void TendRage(float deltaTime)
        {
            if (Time.time > rageHeldUntil)
                rage = Mathf.MoveTowards(rage, 0f, 9f * deltaTime);
            if (rage < 45f)
                IsEnraged = false;
            // Kan öfkeden çok daha yavaş kurur
            handBlood = Mathf.MoveTowards(handBlood, 0f, deltaTime / 90f);
            view.ShowBlood(handBlood);

            if (settings.Breath == null)
                return;
            float loud = Mathf.InverseLerp(35f, 100f, rage);
            if (breath == null)
            {
                if (loud <= 0f)
                    return;
                breath = gameObject.AddComponent<AudioSource>();
                breath.clip = settings.Breath;
                breath.loop = true;
                breath.spatialBlend = 0f;
                breath.volume = 0f;
                breath.Play();
            }
            breath.volume = Mathf.MoveTowards(
                breath.volume, loud * 0.5f * settings.Volume * PlayerPrefs.GetFloat("SFXVolume", 1f), 0.5f * deltaTime);
            breath.pitch = Mathf.Lerp(0.9f, 1.25f, loud);
        }

        #endregion
    }
}
