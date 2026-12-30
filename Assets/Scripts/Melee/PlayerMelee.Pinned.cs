using UnityEngine;

namespace DotGalacticos.Melee
{
    // Düşman sıçrayıp oyuncuyu sırtüstü yere devirdi (EnemyPounce). Üstünde yumruk atar; Q'ya art arda basmak onu
    // üstünden atar. Tam zamanında blok sıçrayanı yana savurur, erken blok yalnızca darbeyi keser.
    public partial class PlayerMelee
    {
        private const float FallTime = 0.17f;
        private const float RiseTime = 0.6f;

        private EnemyPounce pinner;
        private int pinPresses;

        public bool IsPinnedBy(EnemyPounce enemy) => pinner == enemy && fighter.State == FighterState.Grabbed;

        // Elleri doluyken ya da yerden kalkarken üstüne atlanmaz
        public bool CanBePounced => IsAlive && fighter != null && !HasBusyHands && view.Floored <= 0f && !view.Moves.IsDown;

        public BlowResult ReceivePounce(EnemyPounce enemy, int damage, Vector3 direction)
        {
            if (!IsAlive || IsUntouchable || IsLeaping || view.Moves.IsDown || fighter.State == FighterState.Grabbed)
                return BlowResult.Missed;
            if (fighter.State == FighterState.Blocking)
            {
                if (CanParry(false))
                {
                    Parry(0f);
                    return BlowResult.Parried;
                }
                health.TakeDamage(Mathf.RoundToInt(damage * 0.4f), CollarPoint);
                ThrowBack(direction, 4.5f, 0.45f);
                return BlowResult.Blocked;
            }

            StopRoutine();
            DropStrike();
            isBuffered = false;
            side = picked = BlockSide.None;
            flung = shove = Vector3.zero;
            grabber = null;
            pinner = enemy;
            pinPresses = 0;
            fighter.State = FighterState.Grabbed;

            // Sırtı yere çarpar: önce geriye düşen baş, sonra bütün gövdeyi sarsan darbe
            arms.CameraReturn = 9f;
            Jerk(new Vector3(-13f, 2f, -7f), new Vector3(0f, -0.04f, -0.08f), 0.06f);
            flinch.Daze(0.3f);
            hurtScreen.Hit(0f, 1.3f, 0f);
            Groan(1.4f);
            arms.Jolt(new Vector3(0.04f, 0.08f, -0.06f));
            Play(settings.Thud, 1f, 0.45f);
            Play(settings.Flesh, 0.8f, 0.6f);
            health.TakeDamage(damage, CollarPoint);
            return BlowResult.Body;
        }

        private void TendPinned()
        {
            guardUntil = Time.time + settings.GuardTime;
            // Düşman bir sebeple gittiyse (vuruldu, yok oldu) oyuncu kalkar
            if (!pinner.IsPinning)
            {
                GetUp(0.3f);
                return;
            }
            // Üstündeyken ötekiler sıraya girmez
            MeleeRing.Quiet(0.6f);
            MeleeRing.Touch();
            Look(pinner.FacePoint, 11f);
            float time = Time.time;
            arms.CameraLean = new Vector3(Mathf.Sin(time * 17f) * 0.9f, Mathf.Sin(time * 13f + 1f) * 1.2f, Mathf.Sin(time * 9f) * 2.2f) * settings.Camera;

            if (!Input.GetKeyDown(KeyCode.Q))
                return;
            pinPresses++;
            arms.CameraReturn = 18f;
            arms.PushCamera(new Vector3(-1f, 1.4f * (pinPresses % 2 == 0 ? 1f : -1f), 0f) * settings.Camera);
            arms.Jolt(new Vector3(0.05f, 0.03f, 0.06f) * (pinPresses % 2 == 0 ? 1f : -1f));
            Play(settings.Flesh, 0.5f, 0.9f + 0.05f * pinPresses);
            if (pinPresses < pinner.Strength)
                return;

            EnemyPounce thrown = pinner;
            GetUp(0.5f);
            thrown.ThrowOff();
            arms.Brace(new Vector3(0.05f, 0.05f, 0.12f), 0.08f);
            Play(settings.Thud, 1f, 0.8f);
            Play(settings.Whoosh, 0.9f, 0.8f);
            AddRage(18f);
        }

        // Üstünden inen yumruk
        public void TakePinHit(int damage, Vector3 point)
        {
            if (pinner == null)
                return;
            float turn = Random.value < 0.5f ? -1f : 1f;
            arms.CameraReturn = 13f;
            Jerk(new Vector3(-4f, 8f * turn, 6f * turn), new Vector3(0.04f * turn, -0.02f, 0f), 0.05f);
            hurtScreen.Hit(-turn, 1.1f, 0.8f);
            arms.Jolt(new Vector3(0.03f * turn, -0.04f, -0.05f));
            Play(settings.Flesh, 1f, 0.8f);
            Play(settings.Thud, 0.9f, 0.62f);
            AddRage(5f);
            health.TakeDamage(damage, point);
            Groan(1f);
        }

        // Düşman kendi kalktı
        public void EndPin()
        {
            if (pinner != null)
                GetUp(0.45f);
        }

        private void GetUp(float seconds)
        {
            pinner = null;
            arms.CameraLean = Vector3.zero;
            fighter.State = FighterState.Ready;
            staggeredUntil = 0f;
            Stagger(seconds);
        }

        private void TendFloor()
        {
            bool isDown = pinner != null || isToppled;
            view.Floored = Mathf.MoveTowards(view.Floored, isDown ? 1f : 0f, Time.deltaTime / (isDown ? FallTime : RiseTime));
            shooting.IsBlocked = isDown || IsTriggerOff;
        }
    }
}
