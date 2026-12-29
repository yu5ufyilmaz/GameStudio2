using UnityEngine;

namespace DotGalacticos.Melee
{
    // Oyuncunun savunması: üç yönlü blok, savuşturma, darbe yeme ve öfke.
    public partial class PlayerMelee
    {
        // Blok bu kadar tutulunca denge erimeye başlar (saniye, saniyede kayıp)
        private const float BlockTire = 1.6f;
        private const float BlockDrain = 14f;

        // Bu süre içinde en çok bu kadar blok savuşturma şansı verir; tuşa durmadan basmak işe yaramasın
        private const float ParrySpam = 0.9f;
        private const int ParryTries = 2;

        private const float BreakTime = 0.95f;

        private BlockSide side;
        private float sideSince;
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
        public bool IsBlocking => fighter != null && fighter.State == FighterState.Blocking;
        public Vector3 EyePosition => view.EyePosition;

        // İnfaz sırasında kimse vuramaz
        public bool IsUntouchable => fighter != null && fighter.State == FighterState.Finishing;

        public bool IsEnraged { get; private set; }
        private float RagePower => IsEnraged ? 1.2f : 1f;

        #region Blok

        private void ReadDefence(bool isUnarmed)
        {
            BlockSide want = BlockSide.None;
            if (isUnarmed && held == null && Input.GetKey(KeyCode.Space))
            {
                bool left = leftAction.IsPressed();
                bool right = rightAction.IsPressed();
                want = left && !right ? BlockSide.Left : right && !left ? BlockSide.Right : BlockSide.Front;
            }

            if (want == BlockSide.None)
            {
                if (fighter.State == FighterState.Blocking)
                    fighter.State = FighterState.Ready;
                side = BlockSide.None;
                return;
            }
            if (fighter.State != FighterState.Blocking && !CanRaiseBlock())
                return;

            if (fighter.State != FighterState.Blocking)
            {
                DropStrike();
                fighter.State = FighterState.Blocking;
                blockSince = Time.time;
                isBuffered = false;
            }
            if (want == side)
                return;
            // Boşluğa basınca önce karşı blok açılır; tıkla yan seçmek yeni bir deneme sayılmaz
            bool isChoice = side == BlockSide.Front && Time.time - blockSince < 0.25f;
            side = want;
            sideSince = Time.time;
            if (isChoice)
                return;
            if (Time.time - parryWindowStart > ParrySpam)
            {
                parryWindowStart = Time.time;
                parryTries = 0;
            }
            parryTries++;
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

            guardUntil = Time.time + settings.GuardTime;
            bool isUp = fighter.State == FighterState.Blocking && side != BlockSide.None;
            bool isRightSide = isUp && side == Fighter.Needed(blow.Kind, blow.IsOnRight);
            float weight = blow.Move.Weight;
            // Darbenin geldiği yan (kamera uzayı): sağdan gelen başı sola iter
            float from = blow.Kind == StrikeKind.Straight ? 0f : blow.IsOnRight ? 1f : -1f;

            if (isRightSide && Time.time - sideSince <= settings.ParryWindow && parryTries <= ParryTries)
            {
                Parry(blow, from);
                return BlowResult.Parried;
            }

            if (isRightSide)
            {
                // Kuru, sert ses; kollar içeri çöker
                arms.CameraReturn = 21f;
                arms.PushCamera(new Vector3(-0.7f, -1.1f * from, 0.8f * from) * (weight * settings.Camera));
                arms.Jolt(new Vector3(-0.035f * from, 0.01f, -0.075f) * weight);
                Play(settings.Thud, 0.9f, 1.25f);
                Play(settings.Flesh, 0.35f, 0.8f);
                int leaked = Mathf.RoundToInt(blow.Damage * settings.BlockedDamage);
                if (leaked > 0)
                    health.TakeDamage(leaked, blow.Point);
                shove += Flat(blow.Direction) * (0.9f * weight);
                if (fighter.LoseBalance(blow.Move.Balance * 0.75f))
                    BreakGuard();
                return BlowResult.Blocked;
            }

            // Yanlış yanı kapatan blok darbenin yarısını keser
            float share = isUp ? settings.WrongBlockDamage : 1f;
            health.TakeDamage(Mathf.Max(1, Mathf.RoundToInt(blow.Damage * share)), blow.Point);
            AddRage(4f);

            float power = weight * Mathf.Lerp(0.6f, 1f, share);
            arms.CameraReturn = Mathf.Lerp(20f, 12f, Mathf.InverseLerp(0.8f, 2f, weight));
            Vector3 push =
                blow.Kind == StrikeKind.Uppercut ? new Vector3(-6.5f, 0.8f, 1.5f)
                : blow.Kind == StrikeKind.Kick ? new Vector3(4.5f, -1.8f * from, 3.4f * from)
                : blow.Kind == StrikeKind.Hook ? new Vector3(-0.8f, -5f * from, 4.8f * from)
                : new Vector3(-4.2f, 0.6f, 0.9f);
            arms.PushCamera(push * (power * 0.75f * settings.Camera));
            arms.Jolt(new Vector3(-0.05f * from, -0.05f, -0.04f) * power);
            shove += Flat(blow.Direction) * (1.6f * power);

            Play(settings.Flesh, 1f, 0.82f);
            Play(settings.Thud, 1f, Mathf.Max(0.5f, 0.75f - 0.1f * weight));
            if (blow.IsGun || weight > 1.4f)
                Play(settings.Bone, 0.5f, blow.IsGun ? 1.35f : 0.8f);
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

        private void Parry(IncomingBlow blow, float from)
        {
            // Keskin ses, bloklayan kol darbeyi dışarı iter
            arms.CameraReturn = 26f;
            arms.PushCamera(new Vector3(-1.2f, 1.6f * from, -1.4f * from) * settings.Camera);
            arms.Jolt(new Vector3(0.09f * from, 0.03f, 0.13f));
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
            arms.CameraReturn = 9f;
            arms.PushCamera(new Vector3(5f, 0f, 4f) * settings.Camera);
            Play(settings.Thud, 1f, 0.5f);
            LoseHold(0f);
        }

        private void Stagger(float seconds)
        {
            if (fighter.State == FighterState.Grabbing || fighter.State == FighterState.Finishing)
                return;
            DropStrike();
            isBuffered = false;
            side = BlockSide.None;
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
                fighter.State == FighterState.Finishing ? 0f
                : isBroken ? 0.35f
                : held != null ? 0.5f
                : fighter.State == FighterState.Blocking ? 0.6f
                : 1f;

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
            else if (fighter.State == FighterState.Staggered || fighter.State == FighterState.Ready)
                arms.CameraLean = Vector3.zero;

            // Yerdekine vururken eğilir, başka her durumda doğrulur
            bool isStooping = isUnarmed && target != null && target.IsDown && move != null && !move.IsKick
                && (fighter.State == FighterState.Windup || fighter.State == FighterState.Strike || fighter.State == FighterState.Contact
                    || fighter.State == FighterState.Recovery || Time.time < chainUntil && fighter.State == FighterState.Ready);
            view.Stoop = Mathf.MoveTowards(view.Stoop, isStooping ? 1f : 0f, deltaTime / (isStooping ? 0.13f : 0.3f));

            TendRage(deltaTime);
            arms.Tremble = 0.0035f * Mathf.InverseLerp(40f, 100f, rage) + 0.004f * Mathf.InverseLerp(0.45f, 0.1f, fighter.Share);
        }

        private void PlaceStance(bool isBroken)
        {
            HandPose left = settings.LeftGuard;
            HandPose right = settings.RightGuard;
            float turn = 0f;
            Vector3 lean = Vector3.zero;
            float speed = 14f;
            if (isBroken)
            {
                left = right = settings.Broken;
                right.Wrist += new Vector3(0.03f, -0.03f, 0.02f);
                speed = 9f;
            }
            else if (fighter.State == FighterState.Blocking)
            {
                speed = 38f;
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
            }
            // Sol el yakadayken sağ yumruk vurmaya hazır, yüzün önünü kapatmadan yanda bekler
            else if (held != null)
                right.Wrist += new Vector3(0.055f, -0.015f, -0.05f);
            arms.Rest(left, right, turn, lean, speed);
        }

        #region Öfke

        // Öfke vurdukça, savuşturdukça ve öldürdükçe birikir. Çubuğu yok: eller titrer ve kanlanır, nefes sertleşir.
        private void AddRage(float amount)
        {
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
