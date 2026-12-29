using UnityEngine;

namespace DotGalacticos.Melee
{
    // Birinci şahıs kollarının dövüş hareketi: gard, vuruşun yolu, temas ve toparlanma, kamera itmesi.
    // Sadece hesap yapar; elleri yerine FirstPersonView koyar, zamanı PlayerMelee ilerletir.
    public class MeleeArms
    {
        // Vuruşun sona doğru hızlanması; büyüdükçe yumruk geç ve sert çıkar
        private const float Acceleration = 1.7f;

        // Toparlanmanın bu kadarı savurup geçmeye gider
        private const float FollowShare = 0.3f;

        // Tekmede iki el de gardda kalır, dengelenmek için biraz açılır ve iner
        private static readonly Vector3 KickCover = new Vector3(0.085f, -0.055f, -0.04f);

        private struct Hand
        {
            public HandPose Pose; // dövüş duruşu
            public HandPose Shown; // ekranda en son görünen duruş
            public HandPose From;

            // Pose'un hızı; vuruş bitince el durup yeniden kalkmaz, aynı hızla yoluna devam eder
            public HandPose Last;
            public HandPose Speed;

            // Yeni harekete geçerken eski yerle yeni yol arasındaki fark. Hızıyla birlikte devralınır ve sönerek kapanır.
            public HandPose Gap;
            public HandPose GapSpeed;
            public HandPose LastShown;
            public HandPose ShownSpeed;
            public bool IsJoining;
        }

        // Farkın kapanma hızı (1/sn)
        private float gapReturn = 24f;

        // Vuran elde fark temasa kadar tamamen kapanmalı; 1 fark duruyor, 0 kapandı
        private float strikerGap = 1f;

        private readonly Hand[] hands = new Hand[2]; // 0 sol, 1 sağ
        private MeleeMove move;
        private int striker;
        private float yaw;
        private Vector3 push;
        private float yawFrom;
        private Vector3 pushFrom;
        private Vector3 cameraVelocity;
        private Vector3 shake;
        private Vector3 lean;

        // Savurmanın başladığı duruş: normalde hazırlık duruşu, doldurulan vuruşta elin o anki yeri
        private HandPose launch;
        private float launchYaw;
        private Vector3 launchPush;
        private float carry;

        // 0 gevşek eller, 1 gard
        public float Weight { get; private set; }

        // Parmakların yumruk olma oranı
        public float Fist { get; private set; }

        // Vurmuyorken ellerin durduğu yer: gard, blok ya da sersemlik. PlayerMelee her karede verir.
        private readonly HandPose[] rest = new HandPose[2];
        private float restYaw;
        private Vector3 restPush;
        private float restSpeed;
        private bool hasRest;

        // Blokta yenen darbenin ellere verdiği sarsıntı
        private Vector3 jolt;
        private Vector3 joltVelocity;

        // Darbe kollarda bu kadar asılı kalır, sonra kollar geri iter (saniye)
        private float braceLeft;

        // Ellerin titremesi (metre): öfke, biten denge
        public float Tremble { get; set; }

        // Gardda yaylanma payı; blokta kollar kaskatıdır
        public float Loose { get; set; } = 1f;

        // Sol elin tuttuğu yaka (kamera uzayı, sağ ele göre yazılır)
        public HandPose Grip { get; set; }
        public float GripWeight { get; set; }

        // Kafa kavrarken parmaklar yumruk olmaz
        public bool IsOpen { get; set; }

        // Dövüşte parmakların ne kadar kapanacağı: 1 yumruk, 0.5 bir şey kavrıyor
        public float Curl { get; set; } = 1f;

        // Parmakların dümdüz açılma oranı: iki elle iterken avuç vurur
        public float Palm { get; private set; }

        // Vuran yumruğun hedefe doğru kayması (sağ ele göre, metre)
        public Vector3 AimOffset { get; set; }

        public float BodyYaw => yaw * Weight;
        public Vector3 BodyPush => push * Weight;
        public Vector3 CameraAngles => shake + lean;

        // Kameranın itilmeden sonra toplanma hızı
        public float CameraReturn { get; set; } = 21f;

        // Vuruş dolarken bakışın yaslandığı açı (derece)
        public Vector3 CameraLean { get; set; }
        public bool IsStriking { get; private set; }

        private static HandPose Guard(int hand)
        {
            MeleeSettings settings = MeleeSettings.Current;
            return hand == 1 ? settings.RightGuard : settings.LeftGuard;
        }

        private static float Side(int hand) => hand == 1 ? 1f : -1f;

        // FirstPersonView her karede gevşek duruşu verir, gösterilecek duruşu alır
        public HandPose Show(bool right, HandPose relaxed)
        {
            int i = right ? 1 : 0;
            HandPose pose = hands[i].Pose;
            if (!right && GripWeight > 0f)
                pose = HandPose.Lerp(pose, Grip, Mathf.SmoothStep(0f, 1f, GripWeight));
            HandPose shown = HandPose.Lerp(relaxed, pose, Mathf.SmoothStep(0f, 1f, Weight));
            if (hands[i].IsJoining)
            {
                hands[i].IsJoining = false;
                hands[i].Gap = HandPose.Add(HandPose.Add(hands[i].Shown, hands[i].ShownSpeed, Time.deltaTime), shown, -1f);
                hands[i].GapSpeed = hands[i].ShownSpeed;
            }
            shown = HandPose.Add(shown, hands[i].Gap, i == striker ? strikerGap : 1f);
            hands[i].Shown = shown;
            float time = Time.time * 47f + i * 11f;
            shown.Wrist += new Vector3(jolt.x * Side(i), jolt.y, jolt.z)
                + new Vector3(Mathf.Sin(time), Mathf.Sin(time * 1.31f), Mathf.Sin(time * 0.83f)) * Tremble;
            return shown;
        }

        // Bundan sonra gösterilecek duruş nereden başlarsa başlasın el sıçramaz, bulunduğu yerden akar.
        // speed: farkın kapanma hızı (1/sn)
        private void Join(float speed)
        {
            gapReturn = speed;
            strikerGap = 1f;
            hands[0].IsJoining = hands[1].IsJoining = true;
        }

        // Elin durduğu yer değişince oraya yumuşak kalkıp yumuşak oturur; yaklaşık 4 / speed saniyede varır
        public void Rest(HandPose left, HandPose right, float bodyYaw, Vector3 bodyPush, float speed)
        {
            rest[0] = left;
            rest[1] = right;
            restYaw = bodyYaw;
            restPush = bodyPush;
            restSpeed = speed;
            hasRest = true;
        }

        // peak: ellerin savrulacağı en uzak nokta (kamera uzayı, metre)
        public void Jolt(Vector3 peak)
        {
            joltVelocity += peak * (JoltReturn * 2.718f);
        }

        private const float JoltReturn = 17f;

        // Kolların darbeyle çökme hızı (1/sn); birkaç kare sürer, tek karede sıçramaz
        private const float BraceSpeed = 85f;
        private Vector3 bracePeak;

        // Blok darbeyi karşıladı: kollar çöker, kısa süre öyle kalır, sonra geri iter
        public void Brace(Vector3 peak, float seconds)
        {
            bracePeak = peak;
            braceLeft = seconds + 0.045f;
        }

        // Yakalama ve infazda elleri PlayerMelee doğrudan koyar
        public void Script(HandPose left, HandPose right, float bodyYaw, Vector3 bodyPush)
        {
            if (!isScripted)
                Join(20f);
            isScripted = true;
            striker = -1;
            move = null;
            IsStriking = true;
            Weight = 1f;
            hands[0].Pose = left;
            hands[1].Pose = right;
            // Omuzlar bir hareketten ötekine geçerken yerinden atlamasın; atlarsa kollar da onunla kayar
            yaw = Mathf.Lerp(yaw, bodyYaw, 1f - Mathf.Exp(-40f * Time.deltaTime));
            push = Vector3.Lerp(push, bodyPush, 1f - Mathf.Exp(-22f * Time.deltaTime));
        }

        // Elin ekrandaki son duruşu; yeni harekete buradan geçilir
        public HandPose PoseOf(bool right) => hands[right ? 1 : 0].Pose;
        private bool isScripted;
        public float ScriptYaw => yaw;
        public HandPose Shown(bool right) => hands[right ? 1 : 0].Shown;

        public void Begin(MeleeMove newMove, bool right)
        {
            move = newMove;
            striker = move.IsKick ? -1 : right || move.IsTwoHanded ? 1 : 0;
            IsStriking = true;
            isScripted = false;
            AimOffset = Vector3.zero;
            // Hareket hep aynı yerden, garddan yazılır; elin o anki yeriyle arasındaki farkı Join kapatır.
            // Önceden el hazırlık süresinde, yani iki karede bütün yolu almak zorundaydı ve yerinden sıçrıyordu.
            for (int i = 0; i < 2; i++)
                hands[i].From = hands[i].Pose = hasRest ? rest[i] : Guard(i);
            Join(Mathf.Clamp(5f / Mathf.Max(0.05f, move.ContactTime), 24f, 40f));
            yawFrom = BodyYaw;
            pushFrom = BodyPush;
            Weight = 1f;
        }

        // t: 0 tuşa basıldı, 1 temas
        public void Drive(float t)
        {
            if (striker < 0)
            {
                float s = Mathf.SmoothStep(0f, 1f, t);
                for (int i = 0; i < 2; i++)
                {
                    HandPose open = Guard(i);
                    open.Wrist += KickCover;
                    hands[i].Pose = HandPose.Lerp(hands[i].From, open, s);
                }
                yaw = Mathf.Lerp(yawFrom, move.BodyYaw, s);
                push = Vector3.Lerp(pushFrom, move.BodyPush, s);
                return;
            }

            strikerGap = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.95f, t));
            float windup = Mathf.Max(0.01f, move.WindupShare);
            float fullYaw = -Side(striker) * move.BodyYaw;
            HandPose pose;
            bool isBoth = move.IsTwoHanded;
            HandPose second = hands[1 - striker].From;
            if (t < windup)
            {
                float s = Mathf.SmoothStep(0f, 1f, t / windup);
                pose = HandPose.Lerp(hands[striker].From, move.Windup, s);
                second = HandPose.Lerp(second, move.Windup, s);
                yaw = Mathf.Lerp(yawFrom, -0.2f * fullYaw, s);
                push = Vector3.Lerp(pushFrom, move.BodyPush * -0.15f, s);
                launch = move.Windup;
                launchYaw = -0.2f * fullYaw;
                launchPush = move.BodyPush * -0.15f;
            }
            else
            {
                float s = Mathf.Pow((t - windup) / (1f - windup), Acceleration);
                HandPose contact = move.Contact;
                contact.Wrist += AimOffset;
                pose = HandPose.Snap(launch, contact, s);
                pose.Wrist += move.Arc * Mathf.Sin(Mathf.PI * s);
                second = pose;
                yaw = Mathf.Lerp(launchYaw, fullYaw, s);
                push = Vector3.Lerp(launchPush, move.BodyPush, s);
            }
            hands[striker].Pose = pose;
            if (isBoth)
                hands[1 - striker].Pose = second;
            else
                Cover(t);
        }

        // Tuş basılı tutulurken kol geriye kurulur. t: hazırlık duruşuna varış, charge: doluluk (0-1)
        public void Coil(float t, float charge)
        {
            float fullYaw = -Side(striker) * move.BodyYaw;
            float s = Mathf.SmoothStep(0f, 1f, t);
            float back = 1f - (1f - charge) * (1f - charge);
            launch = HandPose.Lerp(hands[striker].From, move.Windup, s);
            launch.Wrist += move.CoilBack * back;
            // Gerilen kol titrer
            launch.Wrist += new Vector3(Mathf.Sin(Time.time * 71f), Mathf.Sin(Time.time * 57f), 0f) * (0.0016f * charge);
            launchYaw = Mathf.Lerp(yawFrom, -(0.2f + 0.35f * back) * fullYaw, s);
            launchPush = Vector3.Lerp(pushFrom, move.BodyPush * -(0.15f + 0.4f * back), s);
            hands[striker].Pose = launch;
            yaw = launchYaw;
            push = launchPush;
            Cover(t);
        }

        private void Cover(float t)
        {
            int other = 1 - striker;
            HandPose cover = Guard(other);
            cover.Wrist += MeleeSettings.Current.CoverOffset;
            hands[other].Pose = HandPose.Lerp(hands[other].From, cover, Mathf.SmoothStep(0f, 1f, t));
        }

        // Yumruk yüzeyde durur. wrist: sağ ele göre kamera uzayı
        public void Hold(Vector3 wrist)
        {
            hands[striker].Gap = hands[striker].GapSpeed = default;
            hands[striker].Pose.Wrist = wrist;
        }

        // through: yumruğun savurup geçme payı; duvarda 0
        public void BeginRecovery(float through)
        {
            carry = striker >= 0 ? through : 0f;
            if (striker >= 0)
                hands[striker].Gap = hands[striker].GapSpeed = default;
            strikerGap = 1f;
            for (int i = 0; i < 2; i++)
                hands[i].From = hands[i].Pose;
            yawFrom = yaw;
            pushFrom = push;
        }

        // t: 0 temas, 1 gard. Yumruk önce savurup geçer, sonra hızla geri çekilir ve yerine oturur.
        public void Recover(float t)
        {
            float share = carry > 0f && move.Follow.sqrMagnitude > 0f ? FollowShare : 0f;
            float passed = share > 0f ? Mathf.Clamp01(t / share) : 0f;
            passed = (1f - (1f - passed) * (1f - passed)) * carry;
            float turn = striker >= 0 ? -Side(striker) * move.FollowYaw * passed : 0f;
            float s = 1f - Mathf.Pow(1f - Mathf.Clamp01((t - share) / (1f - share)), 2.4f);
            for (int i = 0; i < 2; i++)
            {
                HandPose start = hands[i].From;
                if (i == striker || move.IsTwoHanded)
                    start.Wrist += move.Follow * passed;
                hands[i].Pose = HandPose.Lerp(start, Guard(i), s);
                // Kol gardı biraz geçer, sonra yerine oturur; birden durursa makine gibi görünür
                hands[i].Pose.Wrist += new Vector3(0.004f, -0.012f, -0.022f) * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0.5f, 1f, t));
            }
            if (striker >= 0)
                hands[striker].Pose.Wrist += new Vector3(0.015f, -0.035f, 0f) * Mathf.Sin(Mathf.PI * s);
            yaw = Mathf.Lerp(yawFrom + turn, 0f, s);
            push = Vector3.Lerp(pushFrom, Vector3.zero, s);
        }

        public void EndStrike()
        {
            IsStriking = false;
            isScripted = false;
            strikerGap = 1f;
        }

        // peak: itmenin ulaşacağı en büyük açı (derece)
        public void PushCamera(Vector3 peak)
        {
            cameraVelocity += peak * (CameraReturn * 2.718f);
        }

        public void Tick(float deltaTime, bool isGuardUp)
        {
            Weight = Mathf.MoveTowards(Weight, isGuardUp || IsStriking ? 1f : 0f, deltaTime / (isGuardUp ? 0.22f : 0.45f));
            Fist = Mathf.MoveTowards(Fist, Weight > 0.3f ? Curl : 0f, deltaTime / (IsStriking ? 0.05f : 0.18f));
            bool isPushing = IsStriking && move != null && move.IsTwoHanded;
            Palm = Mathf.MoveTowards(Palm, isPushing ? 1f : 0f, deltaTime / (isPushing ? 0.06f : 0.2f));
            if (IsOpen || isPushing)
                Fist = Mathf.MoveTowards(Fist, 0.12f, 2f * deltaTime / 0.05f);

            for (int i = 0; i < 2; i++)
            {
                HandPose.Spring(ref hands[i].Gap, ref hands[i].GapSpeed, default, gapReturn, deltaTime);
                if (deltaTime > 0f)
                    hands[i].ShownSpeed = HandPose.Scale(HandPose.Add(hands[i].Shown, hands[i].LastShown, -1f), 1f / deltaTime);
                hands[i].LastShown = hands[i].Shown;
            }

            if (IsStriking)
            {
                for (int i = 0; i < 2; i++)
                {
                    if (deltaTime > 0f)
                        hands[i].Speed = HandPose.Scale(HandPose.Add(hands[i].Pose, hands[i].Last, -1f), 1f / deltaTime);
                    hands[i].Last = hands[i].Pose;
                }
            }
            else
            {
                // Gardda nefes: eller tamamen kıpırtısız durursa kopya gibi görünür
                bool isSettled = !hasRest || Weight <= 0f;
                for (int i = 0; i < 2; i++)
                {
                    HandPose guard = hasRest ? rest[i] : Guard(i);
                    float breath = Time.time * 2.1f + i * 0.9f;
                    guard.Wrist += new Vector3(Mathf.Sin(breath * 0.5f) * 0.003f, Mathf.Sin(breath) * 0.005f, 0f);
                    // Boksör gibi yaylanır: eller sırayla küçük birer daire çizer
                    float sway = Time.time * 5.2f + i * 2.2f;
                    guard.Wrist += new Vector3(Mathf.Sin(sway) * 0.0035f, Mathf.Cos(sway) * 0.0055f, Mathf.Sin(sway * 0.5f) * 0.004f) * Loose;
                    if (isSettled)
                    {
                        hands[i].Pose = guard;
                        hands[i].Speed = default;
                    }
                    else
                        // İki kol aynı anda oynarsa makine gibi görünür; sol biraz geriden gelir
                        HandPose.Spring(ref hands[i].Pose, ref hands[i].Speed, guard, restSpeed * (i == 0 ? 0.88f : 1f), deltaTime);
                    hands[i].Last = hands[i].Pose;
                }
                float follow = isSettled ? 1f : 1f - Mathf.Exp(-0.55f * restSpeed * deltaTime);
                yaw = Mathf.Lerp(yaw, restYaw, follow);
                push = Vector3.Lerp(push, restPush, follow);
            }

            // Kritik sönümlü yay: iter ve salınmadan geri gelir
            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime / 0.004f));
            float step = deltaTime / steps;
            for (int i = 0; i < steps; i++)
            {
                cameraVelocity +=
                    (shake * (-CameraReturn * CameraReturn) - cameraVelocity * (2f * CameraReturn)) * step;
                shake += cameraVelocity * step;
                braceLeft -= step;
                if (braceLeft > 0f)
                {
                    joltVelocity += ((bracePeak - jolt) * (BraceSpeed * BraceSpeed) - joltVelocity * (2f * BraceSpeed)) * step;
                    jolt += joltVelocity * step;
                    continue;
                }
                joltVelocity += (jolt * (-JoltReturn * JoltReturn) - joltVelocity * (2f * JoltReturn)) * step;
                jolt += joltVelocity * step;
            }
            // Yavaş yaslanır, vuruş çıkınca birden boşalır
            float ease = CameraLean.sqrMagnitude < 0.0001f ? 26f : 9f;
            lean = Vector3.Lerp(lean, CameraLean, 1f - Mathf.Exp(-ease * deltaTime));
        }

        // Silah çekildi ya da vuruş yarıda kaldı
        public void Clear()
        {
            IsStriking = false;
            Weight = 0f;
            Fist = 0f;
            Palm = 0f;
            CameraLean = Vector3.zero;
            GripWeight = 0f;
            IsOpen = false;
            isScripted = false;
            for (int i = 0; i < 2; i++)
                hands[i].Gap = hands[i].GapSpeed = hands[i].Speed = default;
            yaw = 0f;
            push = Vector3.zero;
        }
    }
}
