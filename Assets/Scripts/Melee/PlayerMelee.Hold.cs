using UnityEngine;

namespace DotGalacticos.Melee
{
    // Yakasından tutulan düşmanın ağırlığı. Düşman oyuncunun koluna bir yayla bağlıdır: çekilince üstüne gelir,
    // yumruk yiyince savrulup geri döner, bakış çevrilince arkada kalır, çırpınınca kolu ve bakışı da sürükler.
    public partial class PlayerMelee
    {
        private const float HoldSpring = 12.5f; // 1/sn
        private const float HoldDamping = 0.4f;

        // Yumruk inerken sol el onu yumruğa doğru çeker (metre)
        private const float PullIn = 0.13f;
        private const float KneePull = 0.22f;

        // Tutarken görüntü yakadaki ele doğru iner (derece); yoksa kavrayan kol ekranın altında kalır
        private const float HoldLook = 12f;

        // x: yana (metre), y: kendi çevresinde (derece), z: uzağa (metre)
        private Vector3 swing;
        private Vector3 swingSpeed;
        private float swingYaw;
        private float nextStruggle;
        private float struggleSide = 1f;

        // Yedikçe dizleri çözülür, başı düşer
        private static readonly FightPose Worn = new FightPose
        {
            Left = new FightArm(new Vector3(-0.08f, -0.24f, 0.22f), new Vector3(0.6f, 0.2f, -0.6f), new Vector3(-0.8f, -0.8f, -0.2f)),
            Right = new FightArm(new Vector3(0.12f, -0.16f, 0.27f), new Vector3(-0.7f, 0.2f, -0.5f), new Vector3(0.9f, -0.7f, 0f)),
            Lean = 9f, Tilt = 9f, HeadYaw = 10f, HeadPitch = 16f, Hips = new Vector3(0.03f, -0.19f, 0f),
        };

        private float HoldWear => Mathf.Clamp01((float)holdHits / (isSure ? SureStrikes : HoldStrikes));
        private FightPose HeldPose => FightPose.Lerp(FightPose.Held, Worn, HoldWear);

        // Yakaladığı an: kendine doğru sert bir çekiş, düşmanın başı geride kalır
        private void CatchHeld()
        {
            Vector3 way = held.transform.position - transform.position;
            way.y = 0f;
            swing = new Vector3(0f, 0f, Mathf.Clamp(way.magnitude - HoldDistance, 0f, 0.3f));
            swingSpeed = new Vector3(0.35f, 60f, -3.4f);
            swingYaw = view.EyeAngles.y;
            nextStruggle = Time.time + 0.65f;
            held.Whip(way.normalized, 1.1f);
            arms.PushCamera(new Vector3(-2.2f, -2f, -1.8f) * settings.Camera);
            Jerk(new Vector3(3.5f, 0f, -1.5f), new Vector3(0f, -0.03f, 0.05f), 0.05f);
            Play(settings.Thud, 1f, 0.7f);
            Play(settings.Flesh, 0.7f, 0.65f);
            Play(settings.Whoosh, 0.5f, 0.8f);
        }

        // Tutan el yakayı boğazın hemen altından toplar; ekranda görünecek kadar yukarıda
        private HandPose ThroatGrip(EnemyReactions enemy)
        {
            if (enemy == null)
                return settings.Grip;
            Vector3 throat = view.ToCamera(enemy.CollarPoint + Vector3.up * 0.115f) + new Vector3(-0.035f, 0f, -0.01f);
            HandPose grip = settings.Grip;
            // Kol soldan çaprazlar, bilek dik durur
            grip.Fingers = new Vector3(-0.3f, 0.3f, 0.95f);
            grip.Elbow = new Vector3(0.95f, -0.85f, -0.1f);
            return HandGrips.Collar(grip, throat);
        }

        // Tutarken inen yumruk: savrulur ama yakası elde olduğu için geri gelir
        private void JoltHeld(float weight)
        {
            float side = isRight ? -1f : 1f;
            swingSpeed += (move.IsKnee ? new Vector3(0f, 0f, 1.1f) : new Vector3(0.75f * side, 130f * side, 1.5f)) * Mathf.Min(weight, 1.8f);
            nextStruggle = Mathf.Max(nextStruggle, Time.time + 0.45f);
        }

        // Kurtulmaya çalışır: ani bir silkiniş. Vakti doldukça sıklaşır.
        private void Struggle()
        {
            float escape = 1f - Mathf.Clamp01((holdUntil - Time.time) / settings.HoldTime);
            float power = Mathf.Lerp(0.6f, 1.1f, escape) * (isSure ? 0.5f : 1f) * Mathf.Lerp(1f, 0.45f, HoldWear);
            nextStruggle = Time.time + Mathf.Lerp(0.8f, 0.4f, escape) * Random.Range(0.8f, 1.2f);
            struggleSide = -struggleSide;
            swingSpeed += new Vector3(1.45f * struggleSide, 230f * struggleSide, 1.1f) * power;
            arms.PushCamera(new Vector3(-0.4f, 0.9f * struggleSide, -1.1f * struggleSide) * (power * settings.Camera));
            Play(settings.Flesh, 0.22f * power, 1.25f);
        }

        private bool isHeldUnsteady;

        // Elden çıkınca ya da başka bir hareket devralınca çırpınma durur
        private void SteadyHeld(EnemyReactions enemy)
        {
            if (!isHeldUnsteady)
                return;
            isHeldUnsteady = false;
            enemy.FightPose.Unsteady = 0f;
        }

        private void SwingHeld(float deltaTime)
        {
            isHeldUnsteady = true;
            held.FightPose.Unsteady = Mathf.Lerp(0.3f, 0.7f, 1f - Mathf.Clamp01((holdUntil - Time.time) / settings.HoldTime));
            float yaw = view.EyeAngles.y;
            float turned = Mathf.DeltaAngle(swingYaw, yaw);
            swingYaw = yaw;
            // Bakış dönünce ağırlığı arkada kalır
            swing.x -= Mathf.Clamp(turned, -12f, 12f) * Mathf.Deg2Rad * HoldDistance * 0.4f;

            if (Time.time >= nextStruggle && fighter.State == FighterState.Ready)
                Struggle();

            Vector3 goal = Vector3.zero;
            if (move != null && !move.IsTwoHanded)
            {
                if (fighter.State == FighterState.Windup)
                    goal.z = 0.03f;
                else if (fighter.State == FighterState.Strike)
                    goal.z = -(move.IsKnee ? KneePull : PullIn) * Mathf.SmoothStep(0f, 1f, clock);
            }

            // Vuruş anında donarken yay da bekler
            if (fighter.State != FighterState.Contact)
            {
                float left = Mathf.Min(deltaTime, 0.1f);
                while (left > 0f)
                {
                    float step = Mathf.Min(left, 0.01f);
                    left -= step;
                    swingSpeed += ((goal - swing) * (HoldSpring * HoldSpring) - swingSpeed * (2f * HoldDamping * HoldSpring)) * step;
                    swing += swingSpeed * step;
                }
            }
            swing.x = Mathf.Clamp(swing.x, -0.17f, 0.17f);
            swing.y = Mathf.Clamp(swing.y, -28f, 28f);
            swing.z = Mathf.Clamp(swing.z, -0.24f, 0.3f);

            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            float ease = 1f - Mathf.Exp(-26f * deltaTime);
            Transform enemy = held.transform;
            held.MoveHeld(
                Vector3.Lerp(enemy.position, HoldSpot(HoldDistance + swing.z) + facing * Vector3.right * swing.x, ease),
                Quaternion.Slerp(enemy.rotation, facing * Quaternion.Euler(0f, 180f + swing.y, 0f), ease)
            );
            // Kol onun ağırlığını taşır: bakış, savrulduğu yana hafifçe yatar
            arms.Drag = new Vector3(0f, swing.x * 7f, -swing.x * 16f) * settings.Camera;
        }
    }
}
