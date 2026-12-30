using System.Collections;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Judo atışı (nage waza): tutarken yeniden Q. Oyuncu düşmanı kendine çeker, dönüp altına girer, omzunun
    // üstünden aşırır ve önüne sırtüstü çakar (seoi nage). Dönecek yer yoksa ayağını biçip olduğu yere
    // sırtüstü yatırır (osoto gari).
    public partial class PlayerMelee
    {
        private const int ThrowDamage = 16;

        // Omuz atışında oyuncunun yana dönüşü (derece)
        private const float ThrowTurn = 68f;

        // Atış için açık olması gereken yer (metre)
        private const float ThrowRoom = 1.8f;

        // Atışta eğilme payı; TendBody görünümü buna göre indirir
        private float crouch;

        // Düşmanın yoldaki bir anı. Yer, atışın sonundaki bakışa göredir (x sağa, y yukarı, z ileri): kalçasının yeri.
        private struct Beat
        {
            public float Time;
            public Vector3 Hips;
            public float Turn; // Öne devrilme (derece); 90 yüzü yere bakar, 270 sırtüstü
            public float Lift; // Ayaklarının yerden kesilmesi

            public Beat(float time, Vector3 hips, float turn, float lift)
            {
                Time = time;
                Hips = hips;
                Turn = turn;
                Lift = lift;
            }
        }

        private IEnumerator JudoThrow()
        {
            DropStrike();
            isBuffered = false;
            fighter.State = FighterState.Grabbing;
            MeleeRing.Quiet(1.2f);
            EnemyReactions enemy = held;
            float startYaw = view.EyeAngles.y;
            pitchBefore = view.EyeAngles.x;

            // Yürünen yana, basılmıyorsa sola döner; orası doluysa öteki yana
            Vector3 walking = Quaternion.Euler(0f, -startYaw, 0f) * body.MoveDirection;
            float side = walking.x > 0.3f ? -1f : 1f;
            // Omuzdan atmak iki el ister; silah eldeyse ayağını biçer
            if (IsGunHeld)
                side = 0f;
            else if (!HasRoom(startYaw, side))
                side = HasRoom(startYaw, -side) ? -side : 0f;

            // Omuzdan giderken içe kıvrılır; biçilirken gövdesi geriye açılır
            FightPose reaped = FightPose.Held;
            reaped.Lean = -8f;
            reaped.HeadPitch = 12f;
            enemy.FightPose.MoveTo(side != 0f ? FightPose.Thrown : reaped, 0.2f);
            Play(settings.Whoosh, 0.7f, 0.75f);
            Play(settings.Flesh, 0.5f, 0.6f);
            if (side != 0f)
                yield return Carry(enemy, side, startYaw - ThrowTurn * side, ShoulderThrow(enemy, side, startYaw - ThrowTurn * side));
            else
                yield return Carry(enemy, 0f, startYaw, LegReap(enemy, startYaw));
            if (held == null)
            {
                // Arada öldü ya da elden kaydı
                yield return SettleThrow();
                yield break;
            }

            // Yere çarpma
            Vector3 way = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * new Vector3(-0.6f * side, 0f, 1f).normalized;
            held = null;
            enemy.Slam(way, Mathf.RoundToInt(ThrowDamage * RagePower));
            Tell(MeleeDeed.Thrown);
            AddRage(14f);
            arms.CameraReturn = 11f;
            arms.PushCamera(new Vector3(6.5f, 1.4f * side, -5f * side) * settings.Camera);
            // Yer sarsılır, oyuncu da onunla birlikte çöker
            Jerk(new Vector3(6f, 0f, -3f * side), new Vector3(0f, -0.09f, 0.03f), 0.09f);
            Play(settings.Thud, 1f, 0.42f);
            Play(settings.Thud, 1f, 0.7f);
            Play(settings.Flesh, 0.8f, 0.6f);
            Play(settings.Bone, 0.7f, 0.8f);

            // Bütün ağırlığıyla üstüne biner, bir an öyle kalır
            HandPose left = arms.PoseOf(false);
            HandPose right = arms.PoseOf(true);
            crouch = 0.5f;
            for (float time = 0f; time < 0.24f; time += Time.deltaTime)
            {
                float t = 1f - Mathf.Pow(1f - time / 0.24f, 3f);
                HandPose l = left, r = right;
                l.Wrist += new Vector3(0f, -0.07f, 0.02f) * t;
                r.Wrist += new Vector3(0f, -0.07f, 0.02f) * t;
                arms.Script(l, r, arms.ScriptYaw, new Vector3(0f, -0.05f * t, 0.08f));
                yield return null;
            }
            yield return SettleThrow();
        }

        private IEnumerator SettleThrow()
        {
            HandPose left = arms.PoseOf(false);
            HandPose right = arms.PoseOf(true);
            float yaw = arms.ScriptYaw;
            crouch = 0f;
            arms.CameraLean = Vector3.zero;
            arms.IsOpen = false;
            const float seconds = 0.42f;
            for (float time = 0f; time < seconds; time += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, time / seconds);
                EaseBack(8f);
                arms.Script(HandPose.Lerp(left, settings.LeftGuard, t), HandPose.Lerp(right, settings.RightGuard, t), yaw * (1f - t), Vector3.zero);
                yield return null;
            }
            arms.EndStrike();
            guardUntil = Time.time + settings.GuardTime;
            fighter.State = FighterState.Ready;
            routine = null;
        }

        private bool HasRoom(float startYaw, float side)
        {
            float yaw = startYaw - ThrowTurn * side;
            Vector3 chest = transform.position + Vector3.up * 0.9f;
            foreach (float angle in new[] { 0f, -32f * side })
                if (Physics.Raycast(chest, Quaternion.Euler(0f, yaw + angle, 0f) * Vector3.forward, ThrowRoom, body.GroundLayers, QueryTriggerInteraction.Ignore))
                    return false;
            return true;
        }

        // Omuzdan atış: çekiş, altına giriş, sırtında asılı kaldığı an, omzun üstünden aşağı
        private Beat[] ShoulderThrow(EnemyReactions enemy, float side, float yaw)
        {
            return new[]
            {
                new Beat(0f, FromFeet(enemy.HipsPoint, yaw), 0f, 0f),
                new Beat(0.20f, new Vector3(0.58f * side, 0.97f, 0.40f), 18f, 0.35f),
                new Beat(0.42f, new Vector3(0.38f * side, 1.22f, 0.54f), 70f, 1f),
                new Beat(0.56f, new Vector3(0.12f * side, 1.26f, 0.86f), 156f, 1f),
                new Beat(0.68f, new Vector3(-0.10f * side, 0.24f, 1.12f), 260f, 1f),
            };
        }

        // Ayağı biçilen düşman olduğu yerde sırtüstü iner
        private Beat[] LegReap(EnemyReactions enemy, float yaw)
        {
            Vector3 hips = FromFeet(enemy.HipsPoint, yaw);
            return new[]
            {
                new Beat(0f, hips, 0f, 0f),
                new Beat(0.19f, new Vector3(0.05f, hips.y + 0.03f, 0.74f), -5f, 0.1f),
                new Beat(0.37f, new Vector3(0.05f, hips.y + 0.07f, 0.82f), -34f, 1f),
                new Beat(0.51f, new Vector3(0.05f, 0.24f, 0.90f), -86f, 1f),
            };
        }

        private Vector3 FromFeet(Vector3 point, float yaw) => Quaternion.Euler(0f, -yaw, 0f) * (point - transform.position);

        private IEnumerator Carry(EnemyReactions enemy, float side, float endYaw, Beat[] beats)
        {
            float length = beats[beats.Length - 1].Time;
            Quaternion frame = Quaternion.Euler(0f, endYaw, 0f);
            // Omuz atışında gittiği yöne döner, biçmede yüzü oyuncuda kalır
            Vector3 travel = beats[beats.Length - 1].Hips - beats[1].Hips;
            travel.y = 0f;
            Quaternion facingStart = enemy.transform.rotation;
            Quaternion facingEnd = side != 0f ? Quaternion.LookRotation(frame * travel) : Quaternion.LookRotation(frame * Vector3.back);
            float yawLeft = Mathf.DeltaAngle(view.EyeAngles.y, endYaw);
            float turned = 0f;
            float pitched = 0f;
            float floor = transform.position.y;
            HandPose leftFrom = arms.Shown(false);
            HandPose rightFrom = arms.Shown(true);
            arms.GripWeight = 0f;
            bool hasSwung = false;

            for (float time = 0f; time < length; time += Time.deltaTime)
            {
                if (held == null || !enemy.IsHeld)
                {
                    held = null;
                    yield break;
                }
                float share = time / length;

                // Ayak önce döner, düşman arkadan gelir
                float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.8f, share)) * yawLeft;
                // Çekerken göğsünü kaldırır, atarken bütün gövdesiyle aşağı iner
                float pitch = -4f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0f, 0.6f, share))
                    + Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 1f, share)) * Mathf.DeltaAngle(pitchBefore, 38f);
                body.Turn(turn - turned, pitch - pitched);
                turned = turn;
                pitched = pitch;
                crouch = 0.32f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.5f, share));
                arms.CameraLean = new Vector3(0f, 0f, -7f * side) * (Mathf.Sin(Mathf.PI * share) * settings.Camera);
                body.Lunge = Vector3.zero;

                Beat now = At(beats, time);
                Quaternion facing = Quaternion.Slerp(facingStart, facingEnd, Mathf.SmoothStep(0f, 1f, share / 0.5f));
                Vector3 hips = transform.position + frame * now.Hips;
                enemy.MoveHeld(new Vector3(hips.x, floor, hips.z), facing);
                enemy.FightPose.Tumble(hips, Quaternion.AngleAxis(now.Turn, facing * Vector3.right), now.Lift);

                // İki el de kumaşta: sol yakada, sağ omuz başında
                float reach = Mathf.SmoothStep(0f, 1f, time / 0.14f);
                HandPose left = HandGrips.Cloth(settings.Grip, view.ToCamera(enemy.CollarPoint), false);
                HandPose right = IsGunHeld ? GunPress : HandGrips.Cloth(settings.Grip, view.ToCamera(enemy.ShoulderPoint), true);
                arms.Script(
                    HandPose.Lerp(leftFrom, left, reach),
                    HandPose.Lerp(rightFrom, right, reach),
                    22f * side * Mathf.Sin(Mathf.PI * share),
                    new Vector3(0f, -0.03f, 0.08f * reach)
                );
                if (!hasSwung && share > 0.5f)
                {
                    hasSwung = true;
                    Play(settings.Whoosh, 1f, 0.6f);
                }
                yield return null;
            }
            // Son kare tam yerinde bitsin
            Beat last = beats[beats.Length - 1];
            Vector3 end = transform.position + frame * last.Hips;
            enemy.MoveHeld(new Vector3(end.x, floor, end.z), facingEnd);
            enemy.FightPose.Tumble(end, Quaternion.AngleAxis(last.Turn, facingEnd * Vector3.right), 1f);
        }

        // Anların arasından yumuşak geçen yol: her anda hız, komşu anların arasındaki gidişten gelir
        private static Beat At(Beat[] beats, float time)
        {
            int i = 0;
            while (i < beats.Length - 2 && time > beats[i + 1].Time)
                i++;
            Beat a = beats[i];
            Beat b = beats[i + 1];
            float span = b.Time - a.Time;
            float t = Mathf.Clamp01((time - a.Time) / span);
            Beat from = Slope(beats, i);
            Beat to = Slope(beats, i + 1);
            float t2 = t * t;
            float t3 = t2 * t;
            float h0 = 2f * t3 - 3f * t2 + 1f;
            float h1 = (t3 - 2f * t2 + t) * span;
            float h2 = 3f * t2 - 2f * t3;
            float h3 = (t3 - t2) * span;
            return new Beat(
                time,
                a.Hips * h0 + from.Hips * h1 + b.Hips * h2 + to.Hips * h3,
                a.Turn * h0 + from.Turn * h1 + b.Turn * h2 + to.Turn * h3,
                Mathf.Lerp(a.Lift, b.Lift, t)
            );
        }

        private static Beat Slope(Beat[] beats, int i)
        {
            if (i == 0)
                return default;
            // Yere çarparken yavaşlamaz
            Beat a = beats[i - 1];
            Beat b = beats[Mathf.Min(i + 1, beats.Length - 1)];
            float span = b.Time - a.Time;
            return new Beat(0f, (b.Hips - a.Hips) / span, (b.Turn - a.Turn) / span, 0f);
        }
    }
}
