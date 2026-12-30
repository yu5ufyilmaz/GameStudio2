using System.Collections;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Sessiz infaz (F): farkında olmayan düşmana arkadan yaklaşılır. Sol el ağzını kapatır, sağ kol boğazına dolanır,
    // geri çekilir, boynu kırılır ve gövdesi yere bırakılır; kimse duymaz. Elde silah varsa kaldırılır, sonra geri çekilir.
    public partial class PlayerMelee
    {
        private const float SilentReach = 1.65f;

        // Düşmanın arkasında sayılan alan (derece, tam arkasından iki yana)
        private const float SilentBehind = 68f;
        private const float SilentAngle = 48f;

        // Bundan hızlı yaklaşan duyulur (m/sn)
        private const float SilentSpeed = 2.6f;

        private EnemyReactions silentTarget;
        private float nextSilentScan;
        private bool hasGunAway;

        private EnemyReactions SilentTarget()
        {
            if (Time.time >= nextSilentScan)
            {
                nextSilentScan = Time.time + 0.1f;
                silentTarget = FindSilentTarget();
            }
            return silentTarget != null && CanKillSilently(silentTarget) ? silentTarget : null;
        }

        private EnemyReactions FindSilentTarget()
        {
            if (!IsReadyForSilence)
                return null;
            EnemyReactions enemy = FindTarget(SilentReach + 0.2f, SilentAngle);
            return enemy != null && CanKillSilently(enemy) ? enemy : null;
        }

        private bool IsReadyForSilence =>
            fighter != null && held == null && !isBound && fighter.State == FighterState.Ready
            && !guns.IsThrowing && !shooting.isReloading && !shooting.isAiming
            && body.Grounded && !body.IsLeaping && !body.isRunning && view.Moves.Prone < 0.01f;

        private bool CanKillSilently(EnemyReactions enemy)
        {
            if (!IsReadyForSilence || !enemy.IsUnaware)
                return false;
            Vector3 way = enemy.transform.position - transform.position;
            if (Mathf.Abs(way.y) > 0.5f)
                return false;
            way.y = 0f;
            return way.magnitude < SilentReach && Vector3.Angle(enemy.Forward, way) < SilentBehind;
        }

        private bool TrySilentKill()
        {
            EnemyReactions enemy = SilentTarget();
            if (enemy == null)
                return false;
            // Silah inince Update vuruşu iptal etmesin diye eller boş sayılır
            StowGun();
            DropStrike();
            isBuffered = false;
            side = picked = BlockSide.None;
            silentTarget = null;
            fighter.State = FighterState.Finishing;
            health.DamageFactor = 0.3f;
            pitchBefore = view.EyeAngles.x;
            target = held = enemy;
            enemy.BeginHold();
            if (!enemy.IsHeld)
            {
                held = null;
                EndFinish();
                return false;
            }
            routine = StartCoroutine(KillSilently(enemy));
            return true;
        }

        private void StowGun()
        {
            hasGunAway = guns.PutDown();
            wasUnarmed = guns.IsUnarmed;
        }

        private void TakeUpGun()
        {
            if (!hasGunAway)
                return;
            hasGunAway = false;
            // Öldüyse ya da bu arada silah değiştiyse dokunmaz
            if (!IsAlive || !guns.IsUnarmed)
                return;
            guns.TakeUp();
            wasUnarmed = guns.IsUnarmed;
        }

        private IEnumerator KillSilently(EnemyReactions enemy)
        {
            Transform him = enemy.transform;
            HandPose leftFrom = arms.Shown(false);
            HandPose rightFrom = arms.Shown(true);
            grasp = 0.55f;
            arms.IsOpen = false;
            float floor = him.position.y;
            Vector3 skullFrom = enemy.FightPose.SkullPoint;
            Vector3 rootFrom = him.position;
            float facing = him.eulerAngles.y;
            float facingEnd = view.EyeAngles.y;

            // Arkasına sokulur; eller başının iki yanından öne uzanır
            const float reach = 0.26f;
            for (float time = 0f; time < reach; time += Time.deltaTime)
            {
                float t = Glide(time / reach);
                stand = rootFrom - Quaternion.Euler(0f, facingEnd, 0f) * Vector3.forward * 0.25f;
                WalkTo();
                Look(skullFrom, 13f);
                enemy.MoveHeld(rootFrom, Quaternion.Euler(0f, Mathf.LerpAngle(facing, facingEnd, t), 0f));
                PlaceChoke(skullFrom, Quaternion.Euler(0f, him.eulerAngles.y, 0f), 0f, 0f, out HandPose left, out HandPose right);
                // Eller dümdüz değil, dışarıdan dolanarak kapanır
                float swing = Mathf.Sin(Mathf.PI * t);
                HandPose l = HandPose.Lerp(leftFrom, left, t);
                // Sol el önce başın yanından öne geçer, ağza sonra kapanır
                l.Wrist.x = Mathf.Lerp(leftFrom.Wrist.x, left.Wrist.x, t * t) + 0.13f * swing;
                l.Wrist.z = Mathf.Lerp(leftFrom.Wrist.z, left.Wrist.z, Glide(t * 1.4f));
                HandPose r = HandPose.Lerp(rightFrom, right, t);
                l.Wrist.y = Mathf.Lerp(leftFrom.Wrist.y, left.Wrist.y, Glide(t * 1.8f)) + 0.05f * swing;
                r.Wrist += new Vector3(0.08f, 0.02f, 0f) * swing;
                arms.Script(l, r, 0f, new Vector3(0f, -0.02f, 0.08f * t));
                yield return null;
            }
            FinishSounds.Muffle(skullFrom);
            enemy.FightPose.MoveTo(FightPose.Choked, 0.18f);
            arms.CameraReturn = 13f;
            arms.PushCamera(new Vector3(-1.6f, 0.6f, 1.2f) * settings.Camera);

            // Geri çeker: dengesi oyuncunun göğsüne biner, dizleri çözülür
            float struggle = IsEnraged ? 0.55f : 0.95f;
            float yaw = view.EyeAngles.y;
            Quaternion frame = Quaternion.Euler(0f, yaw, 0f);
            Vector3 here = transform.position;
            // Kafa bakışın biraz sağında kalır: yanağı ve ağzındaki el görünür
            Vector3 skullOffset = frame * new Vector3(0.09f, 0f, 0.46f);
            float eyes = view.EyePosition.y - here.y;
            Vector3 rootNow = him.position;
            Vector3 behind = here - frame * Vector3.forward * 0.08f;
            for (float time = 0f; time < struggle; time += Time.deltaTime)
            {
                float pullBack = Glide(time / 0.3f);
                // Önce sert, sonra gittikçe zayıflayan çırpınış
                float wild = Mathf.InverseLerp(struggle, struggle * 0.35f, time) * pullBack;
                Vector3 shake = new Vector3(Mathf.Sin(time * 21f) * 0.016f, Mathf.Sin(time * 27f) * 0.007f, 0f) * wild;
                enemy.FightPose.Unsteady = 0.55f * wild;
                stand = Vector3.Lerp(here, behind, pullBack);
                WalkTo();
                Vector3 goal = transform.position + skullOffset + Vector3.up * (eyes - 0.17f) + frame * shake;
                Vector3 skull = Vector3.Lerp(skullFrom, goal, pullBack);
                Quaternion face = frame * Quaternion.Euler(-14f * pullBack, -38f * pullBack + 6f * shake.x / 0.016f, 0f);
                Vector3 root = Vector3.Lerp(rootNow, transform.position + frame * new Vector3(0.09f, 0f, 0.70f), pullBack);
                root.y = floor;
                HoldFromBehind(enemy, root, yaw, skull, face, 0.012f * pullBack, -5f * pullBack + 14f * shake.x, Glide(time / 0.24f));
                Look(skull + frame * new Vector3(-0.06f, -0.02f, 0.08f), 7f);
                arms.CameraLean = new Vector3(-1.5f * pullBack, 0f, 90f * shake.x) * settings.Camera;
                yield return null;
            }
            enemy.FightPose.Unsteady = 0f;
            Drag last = drag;

            // Çeneyi çevirir: tek, kısa bir hareket
            Quaternion twisted = last.Face * Quaternion.Euler(6f, 0f, 0f) * Quaternion.AngleAxis(-52f, Vector3.up);
            const float snap = 0.09f;
            for (float time = 0f; time < snap; time += Time.deltaTime)
            {
                float t = Mathf.Pow(time / snap, 1.5f);
                HoldFromBehind(enemy, last.Root, yaw, last.Skull, Quaternion.Slerp(last.Face, twisted, t), 0.014f, Mathf.Lerp(-5f, 13f, t));
                yield return null;
            }
            FinishSounds.NeckQuiet(last.Skull);
            arms.CameraLean = Vector3.zero;
            arms.PushCamera(new Vector3(1f, 2.4f, 1.6f) * settings.Camera);
            enemy.FightPose.MoveTo(FightPose.Slumped, 0.9f);

            // Gövdeyi yavaşça yere bırakır
            Quaternion loose = last.Face * Quaternion.Euler(22f, -30f, 8f);
            const float lower = 0.85f;
            Vector3 low = new Vector3(0.09f, eyes - 0.62f - 0.46f, 0.3f + 0.46f);
            Vector3 high = Quaternion.Inverse(frame) * (last.Skull - transform.position);
            for (float time = 0f; time < lower; time += Time.deltaTime)
            {
                float t = Glide(time / lower);
                WalkTo();
                // Gövde ile oyuncu birlikte alçalır; kafa, eğilen bakışın hep biraz önünde kalır
                crouch = 0.97f * t;
                float bent = Mathf.SmoothStep(0f, 1f, view.Stoop);
                Vector3 skull = transform.position + frame * Vector3.Lerp(high, low, bent);
                Vector3 root = Vector3.Lerp(last.Root, transform.position + frame * new Vector3(0.09f, 0f, 1.12f), bent);
                root.y = floor;
                HoldFromBehind(enemy, root, yaw, skull, Quaternion.Slerp(twisted, loose, Glide(time / 0.4f)), Mathf.Lerp(0.014f, 0f, t), Mathf.Lerp(13f, 0f, t));
                Look(skull + frame * new Vector3(-0.04f, 0f, 0.06f), 7f);
                yield return null;
            }
            held = null;
            enemy.Finish(Vector3.down, 0f, false);
            FinishSounds.LayDown(drag.Skull);
            Reward();

            // Eller altından çekilir, oyuncu doğrulur
            crouch = 0f;
            grasp = 1f;
            arms.LeftOpen = 0f;
            yield return Settle(0.5f);
        }

        private void HoldFromBehind(EnemyReactions enemy, Vector3 root, float yaw, Vector3 skull, Quaternion face, float squeeze, float bodyYaw, float wrap = 1f)
        {
            drag = new Drag { Skull = skull, Face = face, Root = root, Yaw = yaw };
            CarryHead(enemy, 1f);
            PlaceChoke(skull, face, squeeze, wrap, out HandPose left, out HandPose right);
            // Boğulan, boynundaki kola asılır
            enemy.FightPose.StrikePoint = skull + face * new Vector3(0f, -0.15f, 0.2f);
            OpenHands(0.7f, 0f);
            arms.Script(left, right, bodyYaw, new Vector3(0f, -0.02f, 0.08f));
        }

        // Sol avuç ağızda, sağ ön kol boğazda
        private void PlaceChoke(Vector3 skull, Quaternion face, float squeeze, float wrap, out HandPose left, out HandPose right)
        {
            Vector3 mouth = skull + face * new Vector3(-0.015f, -0.095f, 0.124f - squeeze);
            left = PalmAt(false, mouth, face * new Vector3(0.97f, 0.04f, 0.02f).normalized, face * Vector3.back);
            left.Elbow = new Vector3(1f, -0.7f, -0.1f);
            // wrap: sağ el boynun sağından önüne dolanır, içinden geçmez
            Vector3 beside = new Vector3(0.135f, -0.15f, 0.03f);
            Vector3 front = new Vector3(0.06f, -0.15f, 0.2f);
            Vector3 throat = new Vector3(-0.075f, -0.155f, 0.082f - squeeze);
            Vector3 path = Vector3.Lerp(Vector3.Lerp(beside, front, wrap), Vector3.Lerp(front, throat, wrap), wrap);
            Vector3 along = Vector3.Slerp(new Vector3(-0.1f, 0.05f, 1f), new Vector3(-0.95f, 0.05f, -0.28f), wrap).normalized;
            Vector3 way = Vector3.Slerp(new Vector3(-1f, 0f, -0.1f), new Vector3(-0.25f, 0f, -1f), wrap);
            right = PalmAt(true, skull + face * path, face * along, face * way);
            right.Elbow = new Vector3(1f, -0.55f, 0.15f);
        }
    }
}
