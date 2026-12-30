using UnityEngine;

namespace DotGalacticos.Melee
{
    // Birinci şahıs kollarının dövüş hareketi: gard, vuruşun yolu, temas ve toparlanma, kamera itmesi.
    // Sadece hesap yapar; elleri yerine FirstPersonView koyar, zamanı PlayerMelee ilerletir.
    public class MeleeArms
    {
        // Vuruşun sona doğru hızlanması; büyüdükçe yumruk geç ve sert çıkar
        private const float Acceleration = 2f;

        // Vuruştan önce gövdenin ters yana kurulma payı; güç omuzdan değil belden gelir
        private const float WindupTurn = 0.3f;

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

        // Gardda yaylanma payı; blokta kollar kaskatıdır
        public float Loose { get; set; } = 1f;

        // Sol elin tuttuğu yaka (kamera uzayı, sağ ele göre yazılır)
        public HandPose Grip { get; set; }
        public float GripWeight { get; set; }

        // Kafa kavrarken parmaklar yumruk olmaz
        public bool IsOpen { get; set; }

        // Tek elin parmaklarının açılma payı: 0 öteki elle aynı, 1 gevşek ve açık. Bir el kafayı kavrarken öteki kumaşı sıkar.
        public float LeftOpen { get; set; }
        public float RightOpen { get; set; }

        // Dövüşte parmakların ne kadar kapanacağı: 1 yumruk, 0.5 bir şey kavrıyor
        public float Curl { get; set; } = 1f;

        // Parmakların dümdüz açılma oranı: iki elle iterken avuç vurur
        public float Palm { get; private set; }

        // Vuran yumruğun hedefe doğru kayması (sağ ele göre, metre)
        public Vector3 AimOffset { get; set; }

        public float BodyYaw { get; private set; }
        public Vector3 BodyPush { get; private set; }

        // Omuzlar da eller gibi yeni harekete hızını koruyarak geçer; yoksa kol gövdeden kopar gibi sıçrar
        private bool isBodyJoining;
        private float yawGap;
        private float yawGapSpeed;
        private float yawSpeed;
        private Vector3 pushGap;
        private Vector3 pushGapSpeed;
        private Vector3 pushSpeed;
        private float settledAt = -1f;
        public Vector3 CameraAngles => shake + lean + drag;

        // Kameranın itilmeden sonra toplanma hızı
        public float CameraReturn { get; set; } = 21f;

        // Vuruş dolarken bakışın yaslandığı açı (derece)
        public Vector3 CameraLean { get; set; }

        // Tutulan düşmanın ağırlığıyla bakışın yatması (derece); her karede yeniden verilir, verilmezse söner
        public Vector3 Drag { get; set; }
        private Vector3 drag;
        public bool IsStriking { get; private set; }

        // Öfkenin gövdeye yerleşme oranı (0-1): duruş öne ve yana açılır, eller titrer
        public float Fury { get; set; }

        // Titremenin o anki isteği: vuruşta 0, yumruk sıkılı beklerken 1
        public float TremorGoal { get; set; }
        private float tremor;

        // Öfkeli gard: öndeki el ileri uzanır, arkadaki kurulu bekler, dirsekler açılır
        private static readonly Vector3 FuryLeft = new Vector3(0.03f, -0.035f, 0.045f);
        private static readonly Vector3 FuryRight = new Vector3(0.045f, 0.01f, -0.045f);
        private static readonly Vector3 FuryElbow = new Vector3(1f, -0.6f, -0.15f);

        public HandPose Guard(int hand)
        {
            MeleeSettings settings = MeleeSettings.Current;
            HandPose guard = hand == 1 ? settings.RightGuard : settings.LeftGuard;
            if (Fury <= 0f)
                return guard;
            guard.Wrist += (hand == 1 ? FuryRight : FuryLeft) * Fury;
            guard.Elbow = Vector3.Slerp(guard.Elbow.normalized, FuryElbow.normalized, 0.7f * Fury);
            return guard;
        }

        // Öfkenin titremesi (yaklaşık -1..1). Hızlı ama akıcıdır; dalga dalga gelir, hiç durmayan bir vızıltı değildir.
        private Vector3 Tremble(float phase)
        {
            float time = Time.time;
            float wave = 0.45f + 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(time * 2.3f + phase), 2f);
            return new Vector3(
                Mathf.Sin(time * 53f + phase * 3f) + 0.6f * Mathf.Sin(time * 71f + phase),
                Mathf.Sin(time * 61f + phase * 2f) + 0.6f * Mathf.Sin(time * 47f + phase * 5f),
                Mathf.Sin(time * 43f + phase * 4f)) * (0.62f * wave * tremor * Fury);
        }

        // Derin nefesle inip kalkan, dişini sıkmış baş (derece)
        public Vector3 FurySway
        {
            get
            {
                if (Fury <= 0f)
                    return Vector3.zero;
                float time = Time.time;
                return Tremble(0.7f) * 0.13f
                    + new Vector3(Mathf.Sin(time * 5.2f) * 0.55f, Mathf.Sin(time * 1.9f) * 0.5f, Mathf.Sin(time * 2.6f) * 0.8f) * Fury;
            }
        }

        // Eldeki silahın titremesi (metre)
        public Vector3 GunTremor => Fury > 0f ? Tremble(2.1f) * 0.0016f : Vector3.zero;

        private static float Side(int hand) => hand == 1 ? 1f : -1f;

        // Eller yerleştirilmeden önce her karede bir kez: omuzların gösterilecek yeri
        public void SettleBody(float deltaTime)
        {
            if (settledAt == Time.time || deltaTime <= 0f)
                return;
            settledAt = Time.time;
            float yawNow = yaw * Weight;
            Vector3 pushNow = push * Weight;
            if (isBodyJoining)
            {
                isBodyJoining = false;
                yawGap = BodyYaw + yawSpeed * deltaTime - yawNow;
                yawGapSpeed = yawSpeed;
                pushGap = BodyPush + pushSpeed * deltaTime - pushNow;
                pushGapSpeed = pushSpeed;
            }
            else
            {
                const float rate = 22f;
                float decay = Mathf.Exp(-rate * deltaTime);
                float yawPull = yawGapSpeed + yawGap * rate;
                yawGap = (yawGap + yawPull * deltaTime) * decay;
                yawGapSpeed = (yawGapSpeed - yawPull * rate * deltaTime) * decay;
                Vector3 pull = pushGapSpeed + pushGap * rate;
                pushGap = (pushGap + pull * deltaTime) * decay;
                pushGapSpeed = (pushGapSpeed - pull * (rate * deltaTime)) * decay;
            }
            yawSpeed = (yawNow + yawGap - BodyYaw) / deltaTime;
            pushSpeed = (pushNow + pushGap - BodyPush) / deltaTime;
            BodyYaw = yawNow + yawGap;
            BodyPush = pushNow + pushGap;
        }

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
            shown.Wrist += new Vector3(jolt.x * Side(i), jolt.y, jolt.z);
            if (Fury > 0f)
            {
                Vector3 shiver = Tremble(i * 1.9f) * Mathf.SmoothStep(0f, 1f, Weight);
                shown.Wrist += shiver * 0.0032f;
                // Yumruk bilekten de oynar
                shown.Fingers = shown.Fingers.normalized + new Vector3(shiver.z, shiver.x, shiver.y) * 0.022f;
            }
            return shown;
        }

        // Eller silahtayken yerlerini bildirir; dövüş hareketi oradan başlar
        public void Follow(bool right, HandPose pose)
        {
            int i = right ? 1 : 0;
            hands[i].Shown = hands[i].LastShown = hands[i].Pose = pose;
            hands[i].ShownSpeed = hands[i].Speed = hands[i].Gap = hands[i].GapSpeed = default;
        }

        // Bundan sonra gösterilecek duruş nereden başlarsa başlasın el sıçramaz, bulunduğu yerden akar.
        // speed: farkın kapanma hızı (1/sn)
        private void Join(float speed)
        {
            gapReturn = speed;
            strikerGap = 1f;
            hands[0].IsJoining = hands[1].IsJoining = true;
            isBodyJoining = true;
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
            // Hazırlığı atlayan vuruş, bir önceki vuruşun kurulduğu yerden değil buradan savrulur
            if (striker >= 0)
                launch = hands[striker].From;
            launchYaw = yawFrom;
            launchPush = pushFrom;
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
                yaw = Mathf.Lerp(yawFrom, -WindupTurn * fullYaw, s);
                push = Vector3.Lerp(pushFrom, move.BodyPush * -WindupTurn, s);
                launch = move.Windup;
                launchYaw = -WindupTurn * fullYaw;
                launchPush = move.BodyPush * -WindupTurn;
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
            launchYaw = Mathf.Lerp(yawFrom, -(WindupTurn + 0.3f * back) * fullYaw, s);
            launchPush = Vector3.Lerp(pushFrom, move.BodyPush * -(WindupTurn + 0.3f * back), s);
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
            // Kol hedeften hemen kopmaz: ağırlığıyla biraz asılı kalır, sonra hızla çekilir ve yavaşça oturur
            float s = 1f - Mathf.Pow(1f - Mathf.Pow(Mathf.Clamp01((t - share) / (1f - share)), 1.45f), 2.7f);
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
            tremor = Mathf.MoveTowards(tremor, TremorGoal, 9f * deltaTime);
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
                    float breath = Time.time * 1.9f + i * 0.5f;
                    guard.Wrist += new Vector3(Mathf.Sin(breath * 0.5f) * 0.003f, Mathf.Sin(breath) * 0.006f, 0f);
                    // Öfkeli nefes omuzları ve elleri birlikte kaldırıp indirir
                    guard.Wrist += new Vector3(0f, Mathf.Sin(Time.time * 5.2f - i * 0.25f) * 0.009f, 0f) * Fury;
                    // Boksör gibi yaylanır: eller sırayla küçük birer daire çizer
                    float sway = Time.time * 4.1f + i * 1.5f;
                    guard.Wrist += new Vector3(Mathf.Sin(sway * 0.5f) * 0.005f, Mathf.Cos(sway) * 0.006f, Mathf.Sin(sway * 0.5f) * 0.006f) * Loose;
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
                // Ağırlık bir ayaktan ötekine geçer, omuzlar ellerle birlikte inip kalkar
                float weight = Time.time * 4.1f;
                Vector3 bounce = new Vector3(Mathf.Sin(weight * 0.5f) * 0.007f, Mathf.Cos(weight) * 0.0045f, 0f) * Loose;
                bounce *= 1f - 0.6f * Fury;
                Vector3 heave = new Vector3(0f, -0.015f + Mathf.Sin(Time.time * 5.2f) * 0.011f, 0.045f) * Fury;
                push = Vector3.Lerp(push, restPush + bounce + heave, follow);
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
            drag = Vector3.Lerp(drag, Drag, 1f - Mathf.Exp(-14f * deltaTime));
            Drag = Vector3.zero;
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
            yaw = yawGap = yawGapSpeed = 0f;
            push = pushGap = pushGapSpeed = Vector3.zero;
        }
    }
}
