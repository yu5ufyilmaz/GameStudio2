using System.Collections;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Yerdekini yakasından çekip dikmek ve elde tabancayla tutmak.
    // Silahla tutarken: sol tık dibinden ateş eder, sağ tık kabzayla vurur, V diz atar, Q ayağını biçer, tekerlek iter.
    public partial class PlayerMelee
    {
        // Yakaya uzanma süresi (saniye); çömelmeye yetecek kadar
        private const float ReachDownTime = 0.3f;

        // Göz, tutulacak yakanın bu kadar üstüne iner (metre)
        private const float EyeAboveCollar = 0.6f;

        // Oyuncunun ayağı yakadan bu kadar uzakta durur (metre)
        private const float HaulStand = 0.66f;
        private const float HaulReach = 1.15f;

        private bool isHauling;
        private int haulsDone;
        private int shotsSeen;

        // Tek elle tutulan silah düşmanın karnına bakar, namlu ona değmez
        private static readonly HandPose GunPress = new HandPose
        {
            Wrist = new Vector3(0.17f, -0.25f, 0.2f),
            Fingers = new Vector3(-0.16f, 0.08f, 1f),
            Palm = new Vector3(-1f, -0.12f, -0.1f),
            Elbow = new Vector3(0.75f, -0.8f, -0.5f),
        };

        private bool IsHoldingOne => held != null || fighter.State == FighterState.Grabbing;

        // Bir elinde silah, ötekinde düşman
        private bool IsGunHeld => !guns.IsUnarmed && fighter.State != FighterState.Finishing && IsHoldingOne;

        private bool CanGrabArmed =>
            !guns.IsUnarmed && !guns.IsDual && !guns.IsThrowing && !shooting.isReloading && !view.Moves.IsDown
            && guns.ActiveGun != null && guns.ActiveGun.Place == GunPlace.SecondHand;

        // Bakışın gösterdiği: ayaktaki ya da yerden kaldırılabilecek olan
        private EnemyReactions GrabTarget()
        {
            EnemyReactions enemy = ChooseTarget(GrabReach + settings.Lunge);
            if (enemy == null || enemy.IsDown && !enemy.CanBeHauled)
                return null;
            return guns.IsUnarmed || enemy.IsDazed || enemy.CanBeHauled ? enemy : null;
        }

        // Çömelir, yakasına yapışır, bütün gövdesiyle çekip ayağa diker
        private IEnumerator Haul(EnemyReactions enemy)
        {
            isHauling = true;
            for (float time = 0f; time < ReachDownTime; time += Time.deltaTime)
            {
                if (enemy.IsLifeless)
                    break;
                float t = Mathf.Clamp01(time / ReachDownTime);
                Vector3 collar = enemy.CollarPoint;
                crouch = view.StoopTo(collar.y + EyeAboveCollar);
                arms.Grip = HandGrips.Cloth(settings.Grip, view.ToCamera(collar), false);
                arms.GripWeight = Mathf.Max(arms.GripWeight, Mathf.SmoothStep(0f, 1f, t));
                Vector3 way = FlatWay(collar);
                float gap = way.magnitude - HaulStand;
                body.Lunge = gap > 0f
                    ? way.normalized * Mathf.Min(gap / Mathf.Max(0.04f, ReachDownTime - time), MaxLungeSpeed)
                    : Vector3.zero;
                if (way.magnitude > 0.3f)
                    Look(collar, 9f, 0f);
                yield return null;
            }
            body.Lunge = Vector3.zero;

            if (enemy.IsLifeless || FlatWay(enemy.CollarPoint).magnitude > HaulReach || !enemy.TryHold())
            {
                yield return DropHaul();
                yield break;
            }

            TakeHold(enemy, false);
            haulsDone++;
            arms.CameraReturn = 13f;
            arms.PushCamera(new Vector3(3f, 0f, -1.6f) * settings.Camera);
            Jerk(new Vector3(2.5f, 0f, -1.5f), new Vector3(0f, -0.04f, 0.03f), 0.06f);
            Play(settings.Flesh, 0.8f, 0.6f);
            Play(settings.Whoosh, 0.7f, 0.65f);

            Transform him = enemy.transform;
            Vector3 from = him.position;
            Quaternion turned = him.rotation;
            float low = crouch;
            float length = EnemyReactions.HaulTime;
            for (float time = 0f; time < length; time += Time.deltaTime)
            {
                if (held == null || !enemy.IsHeld)
                {
                    held = null;
                    yield return DropHaul();
                    yield break;
                }
                float t = time / length;
                // Önce yüklenir, sonra hızla kalkar
                float lift = Mathf.SmoothStep(0f, 1f, t);
                crouch = low * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.85f, t)));
                Quaternion facing = Quaternion.Euler(0f, view.EyeAngles.y + 180f, 0f);
                enemy.MoveHeld(Vector3.Lerp(from, HoldSpot(HoldDistance), lift), Quaternion.Slerp(turned, facing, lift));
                arms.Grip = HandPose.Lerp(HandGrips.Cloth(settings.Grip, view.ToCamera(enemy.CollarPoint), false), ThroatGrip(enemy), lift);
                arms.GripWeight = 1f;
                yield return null;
            }
            isHauling = false;
            crouch = 0f;
            fighter.State = FighterState.Ready;
            routine = null;
            CatchHeld();
        }

        private IEnumerator DropHaul()
        {
            isHauling = false;
            crouch = 0f;
            fighter.State = FighterState.Ready;
            yield return OpenGrip();
        }

        private Vector3 FlatWay(Vector3 point)
        {
            Vector3 way = point - transform.position;
            way.y = 0f;
            return way;
        }

        #region Elde tabanca

        private void TendGunHand()
        {
            bool isHeld = IsGunHeld;
            if (fighter.State != FighterState.Finishing)
                view.GunInHand = isHeld;
            shooting.IsHandTaken = isHeld;
            // Uzanırken, vururken ve savururken tetik çekilmez
            IsTriggerOff = isHeld && fighter.State != FighterState.Ready;
        }

        private bool IsTriggerOff { get; set; }

        private void ReadGunKeys()
        {
            if (!IsGunHeld || held == null)
                return;
            bool isEmpty = guns.ActiveGun.AmmoConfig.CurrentClipAmmo <= 0;
            if (rightAction.WasPressedThisFrame() || isEmpty && leftAction.WasPressedThisFrame())
                Buffer(StrikeKind.Hook, true);
        }

        private void ReadShots()
        {
            shotsSeen = guns.IsUnarmed || guns.ActiveGun == null ? 0 : guns.ActiveGun.ShotCount;
        }

        // Dibinden ateş: düşman geriye savrulur, yakası elde olduğu için geri gelir
        private void FeelShots()
        {
            if (guns.IsUnarmed || guns.ActiveGun == null || guns.ActiveGun.ShotCount == shotsSeen)
                return;
            ReadShots();
            swingSpeed += new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-70f, 70f), 1.5f);
            nextStruggle = Mathf.Max(nextStruggle, Time.time + 0.45f);
            arms.PushCamera(new Vector3(-1.6f, Random.Range(-0.5f, 0.5f), 0f) * settings.Camera);
            Play(settings.Flesh, 0.6f, 0.8f);
        }

        private EnemyReactions armedTarget;
        private float nextArmedScan;

        private string ArmedHint()
        {
            if (fighter.State == FighterState.Finishing)
                return null;
            if (held != null)
                return IsReadyToFinish && FinishTarget() == held ? $"[F] {FinishName(held)}"
                    : holdsDone <= 5 ? "[LMB] Shoot    [RMB] Pistol-whip    [Q] Throw" : null;
            if (IsReadyToFinish && gunVictim != null && gunVictim.IsOpenToFinish)
                return $"[F] {FinishName(gunVictim)}";
            if (Time.time >= nextArmedScan)
            {
                nextArmedScan = Time.time + 0.15f;
                armedTarget = fighter.State == FighterState.Ready && CanGrabArmed ? GrabTarget() : null;
            }
            return armedTarget == null ? null : armedTarget.IsDazed ? "[Q] Grab" : haulsDone < 2 ? "[Q] Haul him up" : null;
        }

        #endregion
    }
}
