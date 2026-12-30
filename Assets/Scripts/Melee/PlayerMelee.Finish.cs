using System.Collections;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // İnfazlar (F): ayakta sersemleyene boyun kırma, duvar dibindekine kafasını duvara çakma, yerdekine ezme,
    // tutulana diz ve yere çakma. Kamera oyuncunun gözünde kalır; başka düşman araya girmez.
    public partial class PlayerMelee
    {
        private const float FinishReach = 1.9f;

        // Düşmanın arkasındaki ya da yanındaki duvar bu kadar yakınsa kafası duvara gider (metre)
        private const float WallReach = 1.35f;

        // Önünde bitirilebilecek biri var mı? Varsa F yerdeki silahı almaz
        public bool CanFinish => IsReadyToFinish && FinishTarget() != null || SilentTarget() != null;

        // Ellerin üstünde durduğu beden: tutulan ya da infaz edilen düşman
        public BodyShape TouchedBody =>
            held != null ? held.Shape
            : fighter != null && fighter.State == FighterState.Finishing && target != null ? target.Shape
            : null;

        private bool IsReadyToFinish =>
            fighter != null && (guns.IsUnarmed || IsGunReady)
            && (fighter.State == FighterState.Ready || fighter.State == FighterState.Recovery || fighter.State == FighterState.Blocking);

        private EnemyReactions FinishTarget()
        {
            if (held != null)
                return isSure || held.IsWeak || holdHits >= 2 || IsEnraged ? held : null;
            EnemyReactions standing = FindTarget(FinishReach, 50f);
            if (standing != null && standing.IsDazed && standing.IsOpenToFinish)
                return standing;
            EnemyReactions fallen = FindFallen(FinishReach, 55f);
            return fallen != null && fallen.IsOpenToFinish ? fallen : null;
        }

        private bool TryFinish()
        {
            if (!IsReadyToFinish)
                return false;
            EnemyReactions enemy = FinishTarget();
            if (enemy == null)
                return false;
            if (routine != null)
                StopCoroutine(routine);
            bool wasHeld = held != null;
            DropStrike();
            isBuffered = false;
            side = picked = BlockSide.None;
            fighter.State = FighterState.Finishing;
            shooting.IsFinishing = true;
            health.DamageFactor = 0.15f;
            pitchBefore = view.EyeAngles.x;
            MeleeRing.Quiet(2.4f);
            target = enemy;

            if (enemy.IsDown)
                routine = StartCoroutine(IsArmed && (IsLongGun || HasAnyRound) ? ExecuteFallen(enemy) : Crush(enemy));
            else
            {
                if (!wasHeld)
                    enemy.BeginHold();
                held = enemy;
                // Yakında lavabo, tezgâh, ocak, ayna, kanca ya da korkuluk varsa infaz onunla yapılır
                FinishSpot place = FindPlace(enemy);
                if (place != null)
                    routine = StartCoroutine(FinishAt(enemy, place));
                else if (IsArmed)
                    routine = StartCoroutine(IsLongGun ? JabAndBlast(enemy) : guns.IsDual ? DualBlank(enemy) : PointBlank(enemy));
                else if (wasHeld)
                    routine = StartCoroutine(KneeAndSlam(enemy));
                else if (FindWall(enemy, out Vector3 wall))
                    routine = StartCoroutine(SmashIntoWall(enemy, wall));
                else
                    routine = StartCoroutine(SnapNeck(enemy));
            }
            return true;
        }

        // İnfazda kafaya çevrilen bakış, bitince oyuncunun kendi eğimine döner
        private float pitchBefore;

        private void EaseBack(float speed)
        {
            float ease = 1f - Mathf.Exp(-speed * Time.deltaTime);
            body.Turn(0f, Mathf.DeltaAngle(view.EyeAngles.x, pitchBefore) * ease);
        }

        private void EndFinish()
        {
            if (held != null && held.IsHeld)
                held.LetGo(0.5f);
            held = null;
            health.DamageFactor = 1f;
            body.Lunge = Vector3.zero;
            crouch = 0f;
            grasp = 1f;
            arms.LeftOpen = arms.RightOpen = 0f;
            arms.CameraLean = Vector3.zero;
            arms.IsOpen = false;
            arms.GripWeight = 0f;
            arms.EndStrike();
            view.GunInHand = false;
            view.LeftOnGun = 0f;
            shooting.IsFinishing = false;
            leg.Clear();
            guardUntil = Time.time + settings.GuardTime;
            fighter.State = FighterState.Ready;
            routine = null;
            TakeUpGun();
        }

        private void Reward()
        {
            AddRage(30f);
            Tell(MeleeDeed.Executed);
            handBlood = Mathf.Min(1f, handBlood + 0.3f);
        }

        // Kafanın iki yanındaki eller. turn: kafayla birlikte dönme (derece), squeeze: sıkma (metre)
        private void HoldHead(Vector3 headPoint, float turn, float squeeze, float bodyYaw)
        {
            HandGrips.Head(view.ToCamera(headPoint), turn, squeeze, out HandPose left, out HandPose right);
            arms.Script(left, right, bodyYaw, new Vector3(0f, -0.03f, 0.1f));
        }

        // Elleri o anki yerinden kafanın iki yanına götürür
        private IEnumerator ReachHead(EnemyReactions enemy, float seconds, float distance)
        {
            HandPose left = arms.Shown(false);
            HandPose right = arms.Shown(true);
            arms.IsOpen = true;
            for (float time = 0f; time < seconds; time += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, time / seconds);
                KeepHeld(distance, 13f);
                Approach(enemy, distance);
                Look(enemy.HeadPoint - Vector3.up * 0.06f, 11f);
                HoldHead(enemy.HeadPoint, 0f, 0f, 0f);
                arms.Script(HandPose.Lerp(left, Scripted(false), t), HandPose.Lerp(right, Scripted(true), t), 0f, new Vector3(0f, -0.03f, 0.1f * t));
                yield return null;
            }
            body.Lunge = Vector3.zero;
        }

        private HandPose Scripted(bool right) => arms.PoseOf(right);

        // Uzaktaki düşmana doğru oyuncu da yürür
        private void Approach(EnemyReactions enemy, float distance)
        {
            Vector3 way = enemy.transform.position - transform.position;
            way.y = 0f;
            float gap = way.magnitude - distance;
            body.Lunge = gap > 0.05f ? way.normalized * Mathf.Min(gap * 8f, 4f) : Vector3.zero;
        }

        #region Boyun kırma

        private IEnumerator SnapNeck(EnemyReactions enemy)
        {
            const float distance = 0.62f;
            enemy.FightPose.MoveTo(FightPose.Held, 0.2f);
            yield return ReachHead(enemy, 0.24f, distance);
            Play(settings.Flesh, 0.7f, 0.75f);

            // Eller kilitlenir, kafa önce ters yöne gerilir
            FightPose strained = FightPose.Held;
            strained.HeadYaw = -22f;
            strained.HeadPitch = -14f;
            enemy.FightPose.MoveTo(strained, 0.3f, 0.7f);
            float strain = IsEnraged ? 0.22f : 0.4f;
            for (float time = 0f; time < strain; time += Time.deltaTime)
            {
                float t = time / strain;
                KeepHeld(distance, 16f);
                Look(enemy.HeadPoint - Vector3.up * 0.06f, 11f);
                float shake = Mathf.Sin(Time.time * 60f) * 1.8f * t;
                HoldHead(enemy.HeadPoint, 20f * Mathf.SmoothStep(0f, 1f, t) + shake, 0.008f, -8f * t);
                arms.CameraLean = new Vector3(0.6f, -1.5f, 2.5f) * t;
                yield return null;
            }

            // Tek hamlede döner
            FightPose broken = FightPose.Held;
            broken.HeadYaw = 96f;
            broken.HeadPitch = 10f;
            broken.Tilt = 10f;
            broken.Yaw = 14f;
            enemy.FightPose.MoveTo(broken, 0.07f, 0.7f);
            arms.CameraLean = Vector3.zero;
            arms.CameraReturn = 13f;
            arms.PushCamera(new Vector3(1.5f, -4.5f, -4f) * settings.Camera);
            Play(settings.Whoosh, 0.8f, 1.1f);
            const float snap = 0.075f;
            for (float time = 0f; time < snap; time += Time.deltaTime)
            {
                KeepHeld(distance, 16f);
                HoldHead(enemy.HeadPoint, Mathf.Lerp(20f, -78f, time / snap), 0.008f, Mathf.Lerp(-8f, 26f, time / snap));
                yield return null;
            }
            Play(settings.Bone, 1f, 0.72f);
            Play(settings.Bone, 1f, 1.05f);
            Play(settings.Thud, 0.7f, 0.6f);
            CombatEffects.BloodSpit(enemy.HeadPoint, enemy.Forward, 0.7f);

            // Bir an öyle kalır, sonra elden kayıp yığılır
            for (float time = 0f; time < 0.22f; time += Time.deltaTime)
            {
                KeepHeld(distance, 16f);
                HoldHead(enemy.HeadPoint, -78f, 0.004f, 26f);
                yield return null;
            }
            held = null;
            enemy.Finish(Vector3.down + enemy.Forward * 0.2f, 12f, false);
            Reward();
            yield return Settle(0.4f);
        }

        #endregion

        #region Duvara çakma

        private bool FindWall(EnemyReactions enemy, out Vector3 way)
        {
            Vector3 forward = Flat(enemy.transform.position - transform.position);
            way = forward;
            float best = WallReach;
            for (int angle = -90; angle <= 90; angle += 30)
            {
                Vector3 direction = Quaternion.Euler(0f, angle, 0f) * forward;
                if (
                    !Physics.Raycast(enemy.HeadPoint - Vector3.up * 0.1f, direction, out RaycastHit wall, WallReach, body.GroundLayers, QueryTriggerInteraction.Ignore)
                    || Mathf.Abs(wall.normal.y) > 0.3f
                )
                    continue;
                float distance = wall.distance + Mathf.Abs(angle) * 0.004f;
                if (distance >= best)
                    continue;
                best = distance;
                way = -Flat(wall.normal);
            }
            return best < WallReach;
        }

        private IEnumerator SmashIntoWall(EnemyReactions enemy, Vector3 wall)
        {
            const float distance = 0.66f;
            enemy.FightPose.MoveTo(FightPose.Held, 0.15f);
            float turn = Quaternion.LookRotation(wall).eulerAngles.y;
            HandPose left = arms.Shown(false);
            HandPose right = arms.Shown(true);
            arms.IsOpen = true;

            // Sol el yakada, sağ el yüzde; duvara döner
            for (float time = 0f; time < 0.26f; time += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, time / 0.26f);
                body.Turn(Mathf.DeltaAngle(view.EyeAngles.y, turn) * (1f - Mathf.Exp(-14f * Time.deltaTime)), 0f);
                KeepHeld(distance, 14f);
                Approach(enemy, distance);
                HandPose grip = GripAt(enemy);
                arms.Script(HandPose.Lerp(left, grip, t), HandPose.Lerp(right, FacePalm(enemy, 0f), t), -10f * t, Vector3.zero);
                yield return null;
            }

            int slams = IsEnraged ? 3 : 2;
            for (int slam = 0; slam < slams; slam++)
            {
                bool isLast = slam == slams - 1;
                enemy.FightPose.MoveTo(FightPose.Pinned, 0.12f, 1.6f);
                Play(settings.Whoosh, 0.7f, 0.85f);
                Vector3 from = enemy.transform.position;
                Vector3 to = WallSpot(enemy, wall);
                if (slam == 0)
                    enemy.FightPose.KeepOut(to + wall * WallGap, -wall);
                const float drive = 0.13f;
                for (float time = 0f; time < drive; time += Time.deltaTime)
                {
                    float t = Mathf.Pow(time / drive, 1.5f);
                    enemy.MoveHeld(Vector3.Lerp(from, to, t), Quaternion.LookRotation(-wall));
                    Approach(enemy, distance);
                    arms.Script(GripAt(enemy), FacePalm(enemy, t), 20f * t, new Vector3(0f, -0.03f, 0.14f * t));
                    yield return null;
                }
                enemy.MoveHeld(to, Quaternion.LookRotation(-wall));
                body.Lunge = Vector3.zero;

                // Kafa duvara çarptı
                float force = isLast ? 1.6f : 1.1f;
                arms.CameraReturn = 14f;
                arms.PushCamera(new Vector3(-3.2f, 1.2f, 2f) * (force * settings.Camera));
                Play(settings.Thud, 1f, isLast ? 0.5f : 0.65f);
                Play(settings.Bone, 1f, isLast ? 0.7f : 0.95f);
                CombatEffects.BloodHit(enemy.HeadPoint, wall, force);
                for (float time = 0f; time < 0.09f; time += Time.deltaTime)
                {
                    arms.Script(GripAt(enemy), FacePalm(enemy, 1f), 20f, new Vector3(0f, -0.03f, 0.14f));
                    yield return null;
                }
                if (isLast)
                    break;
                // Geri çeker
                FightPose limp = FightPose.Held;
                limp.HeadPitch = 14f;
                enemy.FightPose.MoveTo(limp, 0.16f);
                for (float time = 0f; time < 0.2f; time += Time.deltaTime)
                {
                    float t = Mathf.SmoothStep(0f, 1f, time / 0.2f);
                    enemy.MoveHeld(Vector3.Lerp(to, to - wall * 0.3f, t), Quaternion.LookRotation(-wall));
                    Approach(enemy, distance);
                    arms.Script(GripAt(enemy), FacePalm(enemy, 1f - t), 20f - 30f * t, new Vector3(0f, -0.03f, 0.14f * (1f - t)));
                    yield return null;
                }
            }
            held = null;
            enemy.Finish(Vector3.down, 10f, IsEnraged);
            Reward();
            yield return Settle(0.45f);
        }

        private const float WallGap = 0.24f;

        private Vector3 WallSpot(EnemyReactions enemy, Vector3 wall)
        {
            Vector3 spot = enemy.transform.position;
            if (Physics.Raycast(enemy.HeadPoint - Vector3.up * 0.1f, wall, out RaycastHit hit, 2f, body.GroundLayers, QueryTriggerInteraction.Ignore))
            {
                // Kafa gövdeden biraz geriye yatar; gövde duvara bu kadar yaklaşınca ense değer
                Vector3 touch = hit.point - wall * WallGap;
                spot.x = touch.x;
                spot.z = touch.z;
            }
            return spot;
        }

        private HandPose FacePalm(EnemyReactions enemy, float push) => HandGrips.Face(view.ToCamera(enemy.HeadPoint), push);

        #endregion

        #region Yerde ezme

        private IEnumerator Crush(EnemyReactions enemy)
        {
            move = settings.Stomp;
            // Kafanın yanına gelir
            for (float time = 0f; time < 0.22f; time += Time.deltaTime)
            {
                StepOver(enemy);
                yield return null;
            }

            int stomps = IsEnraged ? 2 : 1;
            for (int stomp = 0; stomp < stomps; stomp++)
            {
                bool isLast = stomp == stomps - 1;
                leg.Begin(move);
                Play(settings.Whoosh, 0.7f, 0.75f);
                float duration = move.ContactTime * (stomp > 0 ? 0.85f : 1.15f);
                for (float time = 0f; time < duration; time += Time.deltaTime)
                {
                    StepOver(enemy);
                    clock = time / duration;
                    Chase(duration - time);
                    body.Lunge = Vector3.zero;
                    leg.Drive(clock);
                    yield return null;
                }
                leg.Drive(1f);
                Vector3 head = enemy.HeadPoint;
                arms.CameraReturn = 13f;
                arms.PushCamera(new Vector3(4.5f, 0.8f, 1.6f) * settings.Camera);
                Play(settings.Thud, 1f, 0.5f);
                Play(settings.Bone, 1f, 0.7f);
                Play(settings.Flesh, 1f, 0.6f);
                CombatEffects.BloodHit(head, Vector3.down, 1.2f);
                CombatEffects.BloodSpurt(head, Vector3.up * 0.6f + transform.forward * 0.4f, 1.1f);
                if (isLast)
                    enemy.Finish(Vector3.down, 0f, IsEnraged || Random.value < 0.35f);
                yield return new WaitForSeconds(0.13f);
                leg.BeginRecovery();
                float back = isLast ? move.RecoveryTime : 0.16f;
                for (float time = 0f; time < back; time += Time.deltaTime)
                {
                    leg.Recover(isLast ? time / back : 0.4f * time / back);
                    if (isLast)
                        EaseBack(9f);
                    yield return null;
                }
            }
            Reward();
            EndFinish();
        }

        private void StepOver(EnemyReactions enemy)
        {
            Vector3 way = enemy.HeadPoint - transform.position;
            way.y = 0f;
            float gap = way.magnitude - 0.4f;
            body.Lunge = way.normalized * Mathf.Clamp(gap * 9f, -3f, 4f);
            Look(enemy.HeadPoint + Vector3.up * 0.25f, 9f);
        }

        #endregion

        #region Diz ve yere çakma

        private IEnumerator KneeAndSlam(EnemyReactions enemy)
        {
            const float distance = 0.62f;
            arms.GripWeight = 0f;
            enemy.FightPose.MoveTo(FightPose.Held, 0.1f);
            yield return ReachHead(enemy, 0.14f, distance);

            // Kafayı aşağı çeker, dizini kaldırır
            enemy.FightPose.MoveTo(FightPose.Folded, 0.2f, 1.4f);
            move = settings.Knee;
            leg.Begin(move);
            Play(settings.Whoosh, 0.8f, 0.8f);
            for (float time = 0f; time < move.ContactTime; time += Time.deltaTime)
            {
                float t = time / move.ContactTime;
                KeepHeld(distance, 16f);
                Look(enemy.HeadPoint + Vector3.up * 0.15f, 9f);
                HoldHead(enemy.HeadPoint, 0f, 0.004f, 0f);
                leg.Drive(t);
                yield return null;
            }
            leg.Drive(1f);
            arms.CameraReturn = 13f;
            arms.PushCamera(new Vector3(-3.5f, 0.5f, 1.5f) * settings.Camera);
            Play(settings.Bone, 1f, 0.75f);
            Play(settings.Flesh, 1f, 0.8f);
            Play(settings.Thud, 1f, 0.6f);
            CombatEffects.BloodHit(enemy.HeadPoint, Vector3.up * 0.5f + enemy.Forward * -0.5f, 0.9f);
            FightPose thrown = FightPose.Pinned;
            thrown.Lean = -4f;
            enemy.FightPose.MoveTo(thrown, 0.14f, 0.6f);
            leg.BeginRecovery();
            for (float time = 0f; time < 0.26f; time += Time.deltaTime)
            {
                KeepHeld(distance, 16f);
                Look(enemy.HeadPoint - Vector3.up * 0.05f, 9f);
                HoldHead(enemy.HeadPoint, 0f, 0f, 0f);
                leg.Recover(time / 0.26f);
                yield return null;
            }
            leg.Clear();

            // Kafasından tutup yere çakar
            Play(settings.Whoosh, 1f, 0.7f);
            HandPose left = Scripted(false);
            HandPose right = Scripted(true);
            Vector3 way = Quaternion.Euler(0f, view.EyeAngles.y + 35f, 0f) * Vector3.forward;
            held = null;
            enemy.Finish(Vector3.down * 0.9f + way * 0.55f, 150f, false);
            arms.PushCamera(new Vector3(5f, 2.5f, -2f) * settings.Camera);
            for (float time = 0f; time < 0.16f; time += Time.deltaTime)
            {
                float t = 1f - Mathf.Pow(1f - time / 0.16f, 2f);
                HandPose l = left, r = right;
                l.Wrist += new Vector3(-0.12f, -0.3f, 0.02f) * t;
                r.Wrist += new Vector3(0.12f, -0.3f, 0.02f) * t;
                arms.Script(l, r, 18f * t, new Vector3(0f, -0.06f * t, 0.1f));
                yield return null;
            }
            MeleeSettings.PlayAt(settings.Thud, enemy.HeadPoint, 1f, 0.5f);
            MeleeSettings.PlayAt(settings.Bone, enemy.HeadPoint, 0.9f, 0.7f);
            CombatEffects.BloodHit(enemy.HeadPoint, Vector3.down, 1f);
            Reward();
            yield return Settle(0.35f);
        }

        #endregion

        // Eller bıraktığı yerden garda döner
        private IEnumerator Settle(float seconds)
        {
            HandPose left = Scripted(false);
            HandPose right = Scripted(true);
            arms.IsOpen = false;
            // Silah eldeyse eller garda değil, kendi tutuşuna döner
            bool isArmed = view.GunInHand;
            // Silahtaki sol el orada kalır; bayrağı EndFinish indirir
            view.GunInHand = false;
            for (float time = 0f; time < seconds; time += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, time / seconds);
                EaseBack(9f);
                if (!isArmed)
                    arms.Script(HandPose.Lerp(left, settings.LeftGuard, t), HandPose.Lerp(right, settings.RightGuard, t), arms.ScriptYaw * (1f - t), Vector3.zero);
                yield return null;
            }
            EndFinish();
        }
    }
}
