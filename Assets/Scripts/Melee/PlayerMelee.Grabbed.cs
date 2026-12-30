using UnityEngine;

namespace DotGalacticos.Melee
{
    // Düşman oyuncuyu yakaladı: yakasından sarsar, diz atar, sonra fırlatır gibi iter. Q'ya art arda basmak kurtarır.
    // Ayrıca oyuncunun itilip savrulması ve dövüş ipuçları.
    public partial class PlayerMelee
    {
        // Savrulma bu hızla söner (1/sn)
        private const float FlungDrag = 3.4f;

        // Düşman bir sebeple bırakmazsa oyuncu en geç bu kadar sonra kurtulur (saniye)
        private const float LongestGrab = 2.2f;

        private EnemyMelee grabber;
        private float grabbedAt;
        private int escapePresses;
        private Vector3 flung;

        // İpuçları birkaç kez başarana kadar gösterilir
        private int blocksDone;
        private int parriesDone;
        private int holdsDone;

        public bool IsGrabbedBy(EnemyMelee enemy) => grabber == enemy && fighter.State == FighterState.Grabbed;

        // Düşmanın iki elinin gideceği yer: köprücük kemiklerinin arası
        public Vector3 CollarPoint =>
            view.EyePosition + Vector3.down * Mathf.Lerp(0.27f, 0.16f, view.Floored)
            + Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.forward * Mathf.Lerp(0.1f, 0.2f, view.Floored);

        // Düşmanın elleri yetişti. Blok yakalamayı durdurmaz, ama tam anında basılan blok elleri savurur.
        public BlowResult ReceiveGrab(EnemyMelee enemy)
        {
            if (!IsAlive || IsUntouchable || IsLeaping || view.Moves.IsDown || fighter.State == FighterState.Grabbing || fighter.State == FighterState.Grabbed)
                return BlowResult.Missed;
            if (fighter.State == FighterState.Blocking && CanParry(false))
            {
                Parry(0f);
                return BlowResult.Parried;
            }

            LoseHold(0.2f);
            DropStrike();
            isBuffered = false;
            side = picked = BlockSide.None;
            flung = shove = Vector3.zero;
            grabber = enemy;
            grabbedAt = Time.time;
            escapePresses = 0;
            fighter.State = FighterState.Grabbed;
            guardUntil = Time.time + settings.GuardTime;

            // Öne çekilir: bakış aşağı düşer, eller refleksle düşmanın bileklerine gider
            arms.CameraReturn = 12f;
            arms.PushCamera(new Vector3(5.5f, 0f, 2f) * settings.Camera);
            arms.Jolt(new Vector3(0f, -0.05f, -0.08f));
            Play(settings.Thud, 1f, 0.7f);
            Play(settings.Flesh, 0.7f, 0.75f);
            return BlowResult.Body;
        }

        private void TendGrabbed()
        {
            if (pinner != null)
            {
                TendPinned();
                return;
            }
            guardUntil = Time.time + settings.GuardTime;
            if (grabber == null || !grabber.IsGripping || Time.time - grabbedAt > LongestGrab)
            {
                grabber = null;
                fighter.State = FighterState.Ready;
                return;
            }

            float time = Time.time - grabbedAt;
            Look(grabber.FacePoint, 9f);
            // Sarsılma
            arms.CameraLean = new Vector3(
                Mathf.Sin(time * 21f) * 1.1f, Mathf.Sin(time * 16f + 1f) * 1.3f, Mathf.Sin(time * 13f) * 2.4f) * settings.Camera;

            if (!Input.GetKeyDown(KeyCode.Q))
                return;
            escapePresses++;
            arms.Jolt(new Vector3(0.05f, 0.02f, 0.05f) * (escapePresses % 2 == 0 ? 1f : -1f));
            Play(settings.Flesh, 0.5f, 1f + 0.08f * escapePresses);
            if (escapePresses < grabber.GripStrength)
                return;

            // İki kolu birden içeriden açar; düşman açıkta kalır
            EnemyMelee thrown = grabber;
            grabber = null;
            fighter.State = FighterState.Ready;
            thrown.LoseGrip();
            arms.CameraReturn = 20f;
            arms.PushCamera(new Vector3(-2.6f, 1.2f, -1.5f) * settings.Camera);
            arms.Brace(new Vector3(0.12f, 0.03f, 0.07f), 0.05f);
            Play(settings.Thud, 1f, 0.9f);
            Play(settings.Whoosh, 0.8f, 1.1f);
            AddRage(10f);
            hasLanded = true;
            chain = 2;
            chainUntil = Time.time + 0.9f;
        }

        // Yakasından tutarken atılan diz
        public void TakeGripKnee(int damage, Vector3 point)
        {
            health.TakeDamage(damage, point);
            AddRage(5f);
            Jerk(new Vector3(14f, 0f, 3f), new Vector3(0f, -0.15f, -0.05f), 0.11f);
            arms.Jolt(new Vector3(0f, -0.07f, -0.05f));
            hurtScreen.Hit(0f, 1.4f, 0f);
            Groan(1.6f);
            Play(settings.Flesh, 1f, 0.7f);
            Play(settings.Thud, 1f, 0.5f);
        }

        // Geriye savrulur. speed: ilk hız (m/sn), stagger: savunmasız kaldığı süre (saniye)
        public void ThrowBack(Vector3 direction, float speed, float stagger)
        {
            grabber = null;
            if (!IsAlive || fighter.State == FighterState.Finishing)
                return;
            // Yarıda kalan fırlatma, savrulurken kolları yönetmeyi sürdürmesin
            if (fighter.State == FighterState.Grabbing)
            {
                StopRoutine();
                arms.EndStrike();
            }
            fighter.State = FighterState.Staggered;
            staggeredUntil = 0f;
            Stagger(stagger);
            flung = Flat(direction) * speed;
            // Baş geriye gider, kollar öne savrulur
            Jerk(new Vector3(-2.2f, 0f, 0.8f) * speed, new Vector3(0f, -0.012f, -0.025f) * speed, 0.07f);
            hurtScreen.Hit(0f, 0.16f * speed, 0f);
            Groan(0.25f * speed);
            arms.Jolt(new Vector3(0.03f, 0.05f, 0.02f) * speed * 0.3f);
            Play(settings.Thud, 1f, 0.6f);
            Play(settings.Whoosh, 0.8f, 0.7f);
        }

        private void TendFlung(float deltaTime)
        {
            if (flung == Vector3.zero)
                return;
            Vector3 chest = transform.position + Vector3.up;
            if (
                flung.magnitude > 2.5f
                && Physics.Raycast(chest, flung.normalized, out RaycastHit wall, 0.5f, body.GroundLayers, QueryTriggerInteraction.Ignore)
            )
            {
                // Sırtı duvara çarptı
                health.TakeDamage(5, wall.point);
                Jerk(new Vector3(12f, 0f, -5f), new Vector3(0f, -0.07f, 0.09f), 0.09f);
                flinch.Daze(0.3f);
                hurtScreen.Hit(0f, 1.3f, 0f);
                hurtScreen.Blackout(0.55f);
                nextVoiceTime = 0f;
                Groan(1.5f);
                Play(settings.Thud, 1f, 0.48f);
                staggeredUntil = Mathf.Max(staggeredUntil, Time.time + 0.35f);
                flung = Vector3.zero;
            }
            flung *= Mathf.Exp(-FlungDrag * deltaTime);
            if (flung.sqrMagnitude < 0.3f || fighter.State == FighterState.Strike || fighter.State == FighterState.Finishing)
                flung = Vector3.zero;
            if (fighter.State != FighterState.Strike && fighter.State != FighterState.Finishing)
                body.Lunge = flung;
        }

        #region İpuçları

        private MeleeHud hud;

        // Oyunun öteki yazıları gibi İngilizce
        private void TendHud(bool isUnarmed)
        {
            if (hud == null)
                hud = MeleeHud.Create();
            StrikeKind kind = StrikeKind.Straight;
            bool isOnRight = false;
            float timeLeft = 0f;
            EnemyMelee attacker = MeleeRing.Attacker;
            bool isThreatened = isUnarmed && fighter.State != FighterState.Finishing && fighter.State != FighterState.Grabbed
                && attacker != null && attacker.IsStriking(out kind, out isOnRight, out timeLeft);
            float threat = isThreatened && settings.ShowThreat ? Mathf.InverseLerp(0.55f, 0.12f, timeLeft) : 0f;
            BlockSide from = Fighter.Needed(kind, isOnRight);
            hud.ShowThreat(from != BlockSide.Right ? threat : 0f, from != BlockSide.Left ? threat : 0f);
            hud.ShowHint(pinner != null ? "[Q] [Q] [Q] Throw him off" : isBound || HidesHints ? null
                : SilentTarget() != null ? "[F] Silent kill" : isUnarmed ? Hint(isThreatened, kind) : ArmedHint());
        }

        private string Hint(bool isThreatened, StrikeKind kind)
        {
            if (fighter.State == FighterState.Grabbed)
                return "[Q] [Q] [Q] Break free";
            if (fighter.State == FighterState.Finishing)
                return null;
            if (held != null)
                return FinishTarget() != null ? $"[F] {FinishName(held)}    [Q] Throw"
                    : holdsDone <= 3 ? "[LMB] Punch    [V] Knee    [Q] Throw" : null;
            if (isThreatened && kind == StrikeKind.Grab && holdsDone + parriesDone < 6)
                return "[Q] Grab first    [Wheel Up] Shove";
            if (isThreatened && parriesDone < 2)
                return blocksDone < 3 ? "Hold [Space] to block" : "Tap [Space] just before the hit to parry";
            if (haulsDone < 2 && target != null && target.CanBeHauled && Vector3.Distance(target.transform.position, transform.position) < 2f)
                return "[Q] Haul him up";
            if (target != null && target.IsDazed && Vector3.Distance(target.transform.position, transform.position) < 2.6f)
                return $"[Q] Grab    [F] {FinishName(target)}";
            return null;
        }

        #endregion
    }
}
