using UnityEngine;

namespace DotGalacticos.Melee
{
    // Düşmanın bir kolu. Yer, iki omzun ortasından ölçülür (kol boyuna göre; x düşmanın sağı, y yukarı, z ileri).
    public struct FightArm
    {
        public Vector3 Fist;
        public Vector3 Palm; // Avucun baktığı yön
        public Vector3 Elbow; // Dirseğin kaçtığı yön

        public FightArm(Vector3 fist, Vector3 palm, Vector3 elbow)
        {
            Fist = fist;
            Palm = palm;
            Elbow = elbow;
        }

        public FightArm Mirror()
        {
            return new FightArm(Flip(Fist), Flip(Palm), Flip(Elbow));
        }

        private static Vector3 Flip(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        public static FightArm Lerp(FightArm a, FightArm b, float t)
        {
            return new FightArm(
                Vector3.Lerp(a.Fist, b.Fist, t),
                Vector3.Slerp(a.Palm.normalized, b.Palm.normalized, t),
                Vector3.Slerp(a.Elbow.normalized, b.Elbow.normalized, t)
            );
        }
    }

    // Düşmanın dışarıdan görünen dövüş duruşu. Vuruşlar sağ kola göre yazılır, sol için aynalanır.
    // Hazır klip kullanılmaz; EnemyFightPose bunları kemiklere uygular.
    public struct FightPose
    {
        public FightArm Left;
        public FightArm Right;

        // Gövde (derece): sağa dönme, öne eğilme, sağa yatma
        public float Yaw;
        public float Lean;
        public float Tilt;

        // Kafanın gövdeye ek dönmesi (derece)
        public float HeadYaw;
        public float HeadPitch;

        // Kalçanın kayması (metre)
        public Vector3 Hips;

        // Yumruğun gerçek hedefe gitme payı: 0 yazılan yer, 1 oyuncunun vurulacağı nokta
        public float Reach;

        // İki elin birden oyuncunun yakasına ya da göğsüne gitme payı
        public float Clinch;

        // Sağ bacak tekmede mi, ayak bileği nerede (metre, düşmanın ayaklarının ortasından)
        public float Kick;
        public Vector3 Ankle;
        public Vector3 Toes;
        public Vector3 Knee;

        public FightPose Mirror()
        {
            FightPose pose = this;
            pose.Left = Right.Mirror();
            pose.Right = Left.Mirror();
            pose.Yaw = -Yaw;
            pose.Tilt = -Tilt;
            pose.HeadYaw = -HeadYaw;
            pose.Hips.x = -Hips.x;
            return pose;
        }

        public static FightPose Lerp(FightPose a, FightPose b, float t)
        {
            return new FightPose
            {
                Left = FightArm.Lerp(a.Left, b.Left, t),
                Right = FightArm.Lerp(a.Right, b.Right, t),
                Yaw = Mathf.Lerp(a.Yaw, b.Yaw, t),
                Lean = Mathf.Lerp(a.Lean, b.Lean, t),
                Tilt = Mathf.Lerp(a.Tilt, b.Tilt, t),
                HeadYaw = Mathf.Lerp(a.HeadYaw, b.HeadYaw, t),
                HeadPitch = Mathf.Lerp(a.HeadPitch, b.HeadPitch, t),
                Hips = Vector3.Lerp(a.Hips, b.Hips, t),
                Reach = Mathf.Lerp(a.Reach, b.Reach, t),
                Clinch = Mathf.Lerp(a.Clinch, b.Clinch, t),
                Kick = Mathf.Lerp(a.Kick, b.Kick, t),
                // Tekme duruşu olmayan taraf bacağın yolunu bozmasın
                Ankle = a.Kick <= 0f ? b.Ankle : b.Kick <= 0f ? a.Ankle : Vector3.Lerp(a.Ankle, b.Ankle, t),
                Toes = a.Kick <= 0f ? b.Toes : b.Kick <= 0f ? a.Toes : Vector3.Slerp(a.Toes, b.Toes, t),
                Knee = a.Kick <= 0f ? b.Knee : b.Kick <= 0f ? a.Knee : Vector3.Slerp(a.Knee, b.Knee, t),
            };
        }

        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        private static readonly FightArm LeftUp = new FightArm(V(-0.10f, 0.02f, 0.33f), V(0.8f, -0.1f, -0.5f), V(-0.55f, -1f, 0f));
        private static readonly FightArm RightUp = new FightArm(V(0.10f, 0f, 0.25f), V(-0.8f, -0.1f, -0.5f), V(0.6f, -1f, 0f));

        // Judo atışında omzun üstünden giden gövde: içe kıvrılır, bir kolu çekilir, öteki boşta savrulur
        public static readonly FightPose Thrown = new FightPose
        {
            Left = new FightArm(V(-0.30f, 0.10f, 0.28f), V(0.3f, -1f, 0f), V(-0.8f, -0.4f, 0f)),
            Right = new FightArm(V(0.12f, 0.02f, 0.44f), V(-0.4f, -1f, 0f), V(0.7f, -0.7f, 0f)),
            Yaw = -10f, Lean = 26f, Tilt = 6f, HeadYaw = 8f, HeadPitch = 18f, Hips = V(0f, 0f, 0f),
        };

        public static readonly FightPose Guard = new FightPose
        {
            Left = LeftUp, Right = RightUp, Yaw = 18f, Lean = 10f, HeadYaw = -18f, HeadPitch = 6f, Hips = V(0f, -0.055f, 0f),
        };

        // Üstüne atlamadan önce: çöker, kollar geride kurulur
        public static readonly FightPose LeapCrouch = new FightPose
        {
            Left = new FightArm(V(-0.34f, -0.30f, 0.02f), V(0.8f, -0.2f, 0.4f), V(-0.8f, 0.1f, -1f)),
            Right = new FightArm(V(0.36f, -0.28f, -0.02f), V(-0.8f, -0.2f, 0.4f), V(0.8f, 0.1f, -1f)),
            Yaw = 8f, Lean = 34f, HeadYaw = -8f, HeadPitch = -22f, Hips = V(0f, -0.24f, -0.06f),
        };

        // Havada: kollar açık, eller oyuncuya uzanır
        public static readonly FightPose LeapFly = new FightPose
        {
            Left = new FightArm(V(-0.27f, 0.20f, 0.40f), V(0.4f, -0.8f, 0.4f), V(-1f, -0.2f, 0f)),
            Right = new FightArm(V(0.25f, 0.24f, 0.43f), V(-0.4f, -0.8f, 0.4f), V(1f, -0.2f, 0f)),
            Yaw = -6f, Lean = -4f, HeadYaw = 5f, HeadPitch = -8f,
        };

        // Yerdeki oyuncunun üstünde: iki el yakada
        public static readonly FightPose PinGrip = new FightPose
        {
            Left = new FightArm(V(-0.09f, -0.04f, 0.42f), V(0.5f, -0.4f, 0.7f), V(-1f, -0.3f, 0f)),
            Right = new FightArm(V(0.09f, -0.04f, 0.42f), V(-0.5f, -0.4f, 0.7f), V(1f, -0.3f, 0f)),
            Lean = 8f, HeadPitch = 4f, Clinch = 1f,
        };

        // Sol el bastırır, sağ yumruk geride kalkar
        public static readonly FightPose PinRaise = new FightPose
        {
            Left = new FightArm(V(-0.05f, -0.10f, 0.42f), V(0.2f, -0.4f, 0.9f), V(-1f, -0.3f, 0f)),
            Right = new FightArm(V(0.34f, 0.20f, -0.02f), V(-0.4f, -0.2f, 0.9f), V(1f, 0.2f, -0.6f)),
            Yaw = 34f, Lean = -10f, Tilt = 6f, HeadYaw = -30f, HeadPitch = 6f,
        };
        public static readonly FightPose PinHit = new FightPose
        {
            Left = new FightArm(V(-0.08f, -0.10f, 0.38f), V(0.2f, -0.4f, 0.9f), V(-1f, -0.3f, 0f)),
            Right = new FightArm(V(0.02f, 0.04f, 0.50f), V(-0.2f, -1f, 0f), V(0.9f, 0.1f, -0.2f)),
            Yaw = -28f, Lean = 18f, Tilt = -4f, HeadYaw = 24f, HeadPitch = 2f, Reach = 1f,
        };

        // İki kol yüzün önünde kapalı
        public static readonly FightPose BlockFront = new FightPose
        {
            Left = new FightArm(V(-0.07f, 0.13f, 0.24f), V(0.25f, 0f, -1f), V(-0.35f, -1f, 0.15f)),
            Right = new FightArm(V(0.07f, 0.12f, 0.23f), V(-0.25f, 0f, -1f), V(0.35f, -1f, 0.15f)),
            Yaw = 4f, Lean = 16f, HeadPitch = 16f, Hips = V(0f, -0.09f, -0.03f),
        };

        // Sağ kol başın sağını kapatır
        public static readonly FightPose BlockRight = new FightPose
        {
            Left = LeftUp,
            Right = new FightArm(V(0.19f, 0.17f, 0.10f), V(-1f, 0f, -0.2f), V(0.75f, -1f, 0.75f)),
            Yaw = -6f, Lean = 11f, Tilt = 7f, HeadYaw = 4f, HeadPitch = 10f, Hips = V(0.02f, -0.08f, -0.01f),
        };

        public static readonly FightPose StraightWindup = new FightPose
        {
            Left = LeftUp,
            Right = new FightArm(V(0.22f, -0.03f, 0.02f), V(-0.6f, -0.8f, 0f), V(0.6f, -0.35f, -1f)),
            Yaw = 38f, Lean = 5f, HeadYaw = -34f, HeadPitch = 4f, Hips = V(0.03f, -0.07f, -0.07f),
        };
        public static readonly FightPose StraightHit = new FightPose
        {
            Left = new FightArm(V(-0.12f, 0.02f, 0.2f), V(0.8f, -0.1f, -0.5f), V(-0.6f, -1f, 0f)),
            Right = new FightArm(V(0.0f, 0.06f, 0.52f), V(-0.1f, -1f, 0f), V(0.7f, -0.7f, 0f)),
            Yaw = -34f, Lean = 14f, HeadYaw = 28f, HeadPitch = 0f, Hips = V(-0.02f, -0.08f, 0.12f), Reach = 1f,
        };

        public static readonly FightPose HookWindup = new FightPose
        {
            Left = LeftUp,
            Right = new FightArm(V(0.42f, -0.02f, 0.04f), V(-0.3f, -0.4f, 0.9f), V(0.5f, -0.2f, -1f)),
            Yaw = 50f, Lean = 7f, Tilt = 7f, HeadYaw = -42f, HeadPitch = 5f, Hips = V(0.07f, -0.10f, -0.04f),
        };
        public static readonly FightPose HookHit = new FightPose
        {
            Left = new FightArm(V(-0.13f, 0.02f, 0.18f), V(0.8f, -0.1f, -0.5f), V(-0.6f, -1f, 0f)),
            Right = new FightArm(V(0.06f, 0.08f, 0.40f), V(-0.2f, -0.7f, -0.7f), V(1f, 0.05f, 0f)),
            Yaw = -32f, Lean = 12f, Tilt = -5f, HeadYaw = 24f, HeadPitch = 2f, Hips = V(-0.05f, -0.07f, 0.10f), Reach = 1f,
        };
        public static readonly FightPose HookThrough = new FightPose
        {
            Left = new FightArm(V(-0.15f, 0f, 0.16f), V(0.8f, -0.1f, -0.5f), V(-0.6f, -1f, 0f)),
            Right = new FightArm(V(-0.20f, 0.06f, 0.30f), V(-0.1f, -0.6f, -0.8f), V(1f, 0f, 0.3f)),
            Yaw = -56f, Lean = 14f, Tilt = -8f, HeadYaw = 42f, HeadPitch = 4f, Hips = V(-0.06f, -0.08f, 0.10f),
        };

        public static readonly FightPose UppercutWindup = new FightPose
        {
            Left = LeftUp,
            Right = new FightArm(V(0.20f, -0.40f, 0.10f), V(-0.3f, 0.6f, 0.7f), V(0.4f, -0.2f, -1f)),
            Yaw = 34f, Lean = 20f, Tilt = 12f, HeadYaw = -30f, HeadPitch = -8f, Hips = V(0.04f, -0.17f, 0f),
        };
        public static readonly FightPose UppercutHit = new FightPose
        {
            Left = new FightArm(V(-0.13f, 0f, 0.2f), V(0.8f, -0.1f, -0.5f), V(-0.6f, -1f, 0f)),
            Right = new FightArm(V(0.02f, 0.02f, 0.38f), V(-0.1f, 0.1f, -1f), V(0.4f, -1f, 0.1f)),
            Yaw = -26f, Lean = -2f, Tilt = -4f, HeadYaw = 22f, HeadPitch = 2f, Hips = V(-0.02f, -0.02f, 0.13f), Reach = 1f,
        };
        public static readonly FightPose UppercutThrough = new FightPose
        {
            Left = new FightArm(V(-0.14f, -0.02f, 0.2f), V(0.8f, -0.1f, -0.5f), V(-0.6f, -1f, 0f)),
            Right = new FightArm(V(0f, 0.28f, 0.30f), V(-0.1f, 0.2f, -1f), V(0.5f, -1f, 0.2f)),
            Yaw = -34f, Lean = -8f, Tilt = -5f, HeadYaw = 28f, HeadPitch = -4f, Hips = V(-0.02f, 0f, 0.12f),
        };

        // Yandan savrulan tekme: diz kalkar, kalça döner, ayak yandan gelir
        public static readonly FightPose KickWindup = new FightPose
        {
            Left = LeftUp,
            Right = new FightArm(V(0.16f, -0.02f, 0.2f), V(-0.8f, -0.1f, -0.5f), V(0.7f, -1f, -0.2f)),
            Yaw = 30f, Lean = 2f, Tilt = -4f, HeadYaw = -26f, HeadPitch = 5f, Hips = V(-0.05f, -0.05f, 0.02f),
            Kick = 1f, Ankle = V(0.34f, 0.50f, -0.22f), Toes = V(0.3f, -0.7f, 0.5f), Knee = V(0.7f, 0.35f, 0.9f),
        };
        public static readonly FightPose KickHit = new FightPose
        {
            Left = new FightArm(V(-0.15f, 0.01f, 0.24f), V(0.8f, -0.1f, -0.5f), V(-0.7f, -1f, 0f)),
            Right = new FightArm(V(0.30f, -0.22f, -0.02f), V(-0.8f, -0.3f, 0f), V(0.7f, -0.6f, -0.6f)),
            Yaw = -34f, Lean = -12f, Tilt = -20f, HeadYaw = 28f, HeadPitch = 6f, Hips = V(-0.05f, 0f, 0.10f), Reach = 1f,
            Kick = 1f, Ankle = V(0.16f, 0.98f, 0.72f), Toes = V(-0.75f, 0.05f, 0.65f), Knee = V(0.9f, 0.5f, 0.1f),
        };

        // Yakalamadan önce: kollar iki yana açılır, gövde çöker; uzaktan okunsun diye abartılıdır
        public static readonly FightPose GrabWindup = new FightPose
        {
            Left = new FightArm(V(-0.43f, 0.09f, 0.25f), V(0.6f, 0.25f, 0.75f), V(-1f, -0.55f, -0.3f)),
            Right = new FightArm(V(0.45f, 0.12f, 0.22f), V(-0.6f, 0.25f, 0.75f), V(1f, -0.55f, -0.3f)),
            Yaw = 6f, Lean = 20f, HeadYaw = -6f, HeadPitch = -4f, Hips = V(0f, -0.13f, -0.10f),
        };
        public static readonly FightPose GrabHit = new FightPose
        {
            Left = new FightArm(V(-0.09f, 0f, 0.46f), V(0.7f, -0.5f, 0.3f), V(-0.8f, -0.7f, 0f)),
            Right = new FightArm(V(0.09f, 0f, 0.46f), V(-0.7f, -0.5f, 0.3f), V(0.8f, -0.7f, 0f)),
            Yaw = 0f, Lean = 18f, HeadPitch = 2f, Hips = V(0f, -0.08f, 0.14f), Clinch = 1f,
        };

        // Boşa kapanan kollar, öne düşen gövde
        public static readonly FightPose GrabMiss = new FightPose
        {
            Left = new FightArm(V(0.06f, -0.08f, 0.30f), V(0.7f, -0.3f, -0.4f), V(-0.9f, -0.5f, 0f)),
            Right = new FightArm(V(-0.04f, -0.02f, 0.33f), V(-0.7f, -0.3f, -0.4f), V(0.9f, -0.5f, 0f)),
            Yaw = -8f, Lean = 30f, HeadPitch = 8f, Hips = V(0f, -0.12f, 0.12f),
        };

        // Yakayı kavramış, yüz yüze
        public static readonly FightPose Gripping = new FightPose
        {
            Left = new FightArm(V(-0.08f, -0.04f, 0.34f), V(0.7f, -0.5f, 0.3f), V(-1f, -0.7f, 0f)),
            Right = new FightArm(V(0.08f, -0.04f, 0.34f), V(-0.7f, -0.5f, 0.3f), V(1f, -0.7f, 0f)),
            Yaw = 0f, Lean = 12f, HeadPitch = 4f, Hips = V(0f, -0.07f, 0.02f), Clinch = 1f,
        };
        public static readonly FightPose GripKnee = new FightPose
        {
            Left = Gripping.Left, Right = Gripping.Right,
            Yaw = 14f, Lean = -6f, HeadYaw = -12f, HeadPitch = 12f, Hips = V(-0.04f, 0f, 0.10f), Clinch = 1f,
            Kick = 1f, Ankle = V(0.09f, 0.62f, 0.10f), Toes = V(0f, -0.95f, 0.3f), Knee = V(0.05f, 0.6f, 1f),
        };
        public static readonly FightPose GripPull = new FightPose
        {
            Left = new FightArm(V(-0.09f, -0.06f, 0.26f), V(0.6f, -0.4f, 0.5f), V(-1f, -0.6f, -0.3f)),
            Right = new FightArm(V(0.09f, -0.06f, 0.26f), V(-0.6f, -0.4f, 0.5f), V(1f, -0.6f, -0.3f)),
            Yaw = 0f, Lean = 2f, HeadPitch = 6f, Hips = V(0f, -0.12f, -0.10f), Clinch = 1f,
        };

        // İki elle itme
        public static readonly FightPose ShoveWindup = new FightPose
        {
            Left = new FightArm(V(-0.13f, -0.08f, 0.13f), V(0.15f, 0.1f, 1f), V(-0.8f, -0.8f, -0.6f)),
            Right = new FightArm(V(0.13f, -0.08f, 0.13f), V(-0.15f, 0.1f, 1f), V(0.8f, -0.8f, -0.6f)),
            Yaw = 0f, Lean = 6f, HeadPitch = 4f, Hips = V(0f, -0.13f, -0.12f),
        };
        public static readonly FightPose ShoveHit = new FightPose
        {
            Left = new FightArm(V(-0.10f, 0.0f, 0.50f), V(0.1f, 0.1f, 1f), V(-0.8f, -0.8f, 0f)),
            Right = new FightArm(V(0.10f, 0.0f, 0.50f), V(-0.1f, 0.1f, 1f), V(0.8f, -0.8f, 0f)),
            Yaw = 0f, Lean = 24f, HeadPitch = 0f, Hips = V(0f, -0.07f, 0.16f), Clinch = 0.7f,
        };

        // Yumruğu savuşturulmuş: vuran kol yana savrulur, göğüs açık kalır
        public static readonly FightPose Deflected = new FightPose
        {
            Left = new FightArm(V(-0.30f, -0.16f, 0.14f), V(0.5f, -0.6f, 0.3f), V(-0.8f, -0.8f, -0.4f)),
            Right = new FightArm(V(0.52f, 0.10f, 0.02f), V(-0.2f, -0.6f, 0.6f), V(0.3f, -1f, -0.5f)),
            Yaw = 36f, Lean = -11f, Tilt = 9f, HeadYaw = -10f, HeadPitch = -12f, Hips = V(0.03f, -0.05f, -0.12f),
        };

        // Dengesi bitti: kollar sarkık, baş önde, dizler tutmuyor
        public static readonly FightPose Dazed = new FightPose
        {
            Left = new FightArm(V(-0.24f, -0.44f, 0.12f), V(0.9f, 0f, -0.2f), V(-0.6f, 0f, -1f)),
            Right = new FightArm(V(0.23f, -0.42f, 0.16f), V(-0.9f, 0f, -0.2f), V(0.6f, 0f, -1f)),
            Yaw = 6f, Lean = 24f, Tilt = 5f, HeadYaw = 8f, HeadPitch = 24f, Hips = V(0.03f, -0.14f, -0.02f),
        };

        // Yakasından tutulmuş: iki eliyle oyuncunun bileğine asılır, geri kaçmaya çalışır
        public static readonly FightPose Held = new FightPose
        {
            Left = new FightArm(V(0.02f, -0.10f, 0.26f), V(0.6f, 0.2f, -0.6f), V(-0.8f, -0.8f, 0f)),
            Right = new FightArm(V(0.13f, -0.07f, 0.30f), V(-0.7f, 0.2f, -0.5f), V(0.9f, -0.7f, 0f)),
            Yaw = 0f, Lean = -7f, HeadPitch = -9f, Hips = V(0f, -0.08f, 0.02f),
        };

        // Kafası dize çekilmiş
        public static readonly FightPose Folded = new FightPose
        {
            Left = new FightArm(V(-0.10f, -0.22f, 0.26f), V(0.6f, 0.3f, -0.6f), V(-0.8f, -0.4f, -0.4f)),
            Right = new FightArm(V(0.12f, -0.22f, 0.26f), V(-0.6f, 0.3f, -0.6f), V(0.8f, -0.4f, -0.4f)),
            Yaw = 0f, Lean = 62f, HeadPitch = 18f, Hips = V(0f, -0.13f, -0.16f),
        };

        // Kafası geriye, duvara bastırılmış
        public static readonly FightPose Pinned = new FightPose
        {
            Left = new FightArm(V(-0.16f, -0.02f, 0.34f), V(0.7f, 0f, 0.4f), V(-0.8f, -0.7f, 0f)),
            Right = new FightArm(V(0.18f, 0.0f, 0.32f), V(-0.7f, 0f, 0.4f), V(0.8f, -0.7f, 0f)),
            Yaw = 0f, Lean = -14f, HeadPitch = -30f, Hips = V(0f, -0.06f, 0.05f),
        };

        // Kafasından sürüklenen: kollar önünde tutunacak bir şey arar
        public static readonly FightPose Dragged = new FightPose
        {
            Left = new FightArm(V(-0.24f, -0.20f, 0.36f), V(0.3f, -0.9f, 0.4f), V(-0.9f, -0.4f, -0.3f)),
            Right = new FightArm(V(0.26f, -0.14f, 0.30f), V(-0.3f, -0.9f, 0.4f), V(0.9f, -0.4f, -0.3f)),
            Lean = 20f, Hips = V(0f, -0.10f, -0.04f),
        };

        // İki eliyle önündeki kenara dayanıp kendini geri itmeye çalışır
        public static readonly FightPose Braced = new FightPose
        {
            Left = new FightArm(V(-0.26f, -0.34f, 0.20f), V(0f, -1f, 0.3f), V(-1f, 0.3f, -0.6f)),
            Right = new FightArm(V(0.26f, -0.34f, 0.20f), V(0f, -1f, 0.3f), V(1f, 0.3f, -0.6f)),
            Lean = 30f, Hips = V(0f, -0.10f, 0f), Clinch = 1f,
        };

        // Gücü bitti: kollar yere sarkar
        public static readonly FightPose Limp = new FightPose
        {
            Left = new FightArm(V(-0.22f, -0.46f, 0.02f), V(0.9f, 0f, -0.3f), V(-0.5f, 0f, -1f)),
            Right = new FightArm(V(0.21f, -0.45f, 0.05f), V(-0.9f, 0f, -0.3f), V(0.5f, 0f, -1f)),
            Lean = 26f, HeadPitch = 26f, Hips = V(0f, -0.16f, 0f),
        };

        // Yere bırakılan: dizler çözülür, oturur gibi iner
        public static readonly FightPose Slumped = new FightPose
        {
            Left = new FightArm(V(-0.26f, -0.44f, 0.08f), V(0.9f, 0f, -0.3f), V(-0.8f, 0f, -0.6f)),
            Right = new FightArm(V(0.27f, -0.42f, 0.12f), V(-0.9f, 0f, -0.3f), V(0.8f, 0f, -0.6f)),
            HeadPitch = 20f, Hips = V(0f, -0.66f, 0f),
        };

        // Arkadan boğulan: iki eliyle boynundaki kola asılır
        public static readonly FightPose Choked = new FightPose
        {
            Left = new FightArm(V(-0.08f, 0.04f, 0.20f), V(0.3f, 0.1f, -1f), V(-1f, -0.6f, 0.1f)),
            Right = new FightArm(V(0.10f, 0.00f, 0.21f), V(-0.3f, 0.1f, -1f), V(1f, -0.6f, 0.1f)),
            Lean = -8f, Hips = V(0f, -0.08f, 0f),
        };

        // Boğazından kaldırılmış: iki eliyle oyuncunun bileğine asılır
        public static readonly FightPose Lifted = new FightPose
        {
            Left = new FightArm(V(-0.05f, -0.08f, 0.21f), V(0.6f, 0.2f, -0.6f), V(-0.9f, -0.6f, 0f)),
            Right = new FightArm(V(0.10f, -0.10f, 0.22f), V(-0.7f, 0.2f, -0.5f), V(0.9f, -0.6f, 0f)),
            Lean = -4f, HeadPitch = -20f,
        };

        // Sırtından kancaya geçmiş
        public static readonly FightPose Hooked = new FightPose
        {
            Left = new FightArm(V(-0.36f, -0.06f, 0.26f), V(0.3f, -0.6f, 0.6f), V(-0.8f, -0.5f, -0.4f)),
            Right = new FightArm(V(0.38f, -0.14f, 0.20f), V(-0.3f, -0.6f, 0.6f), V(0.8f, -0.5f, -0.4f)),
            Lean = -16f, HeadPitch = -34f, HeadYaw = 10f,
        };
    }
}
