using UnityEngine;

namespace DotGalacticos.Melee
{
    // Oyuncunun yediği darbeye verdiği tepki. Yüze gelen başı savurur, yandan gelen yana çevirir, karna gelen
    // iki büklüm eder; eller başla birlikte dönmez, geride kalır, sonra canı yanan yeri korur.
    public partial class PlayerMelee
    {
        private const float WinceTime = 0.55f;

        // Dengesi biten oyuncu bu kadar çöker (tam eğilme 1)
        private const float KneeDrop = 0.6f;

        // Bundan sık inlemez (saniye)
        private const float VoicePause = 0.35f;

        private Flinch flinch;
        private HurtScreen hurtScreen;
        private float winceFrom = float.NegativeInfinity;
        private float wincePower;
        private float winceSide;
        private bool isWinceLow;
        private float nextVoiceTime;

        // Şu an darbenin acısıyla mı duruyor? 0-1
        private float Wince
        {
            get
            {
                float age = (Time.time - winceFrom) / WinceTime;
                if (age <= 0f || age >= 1f)
                    return 0f;
                return wincePower * Mathf.SmoothStep(0f, 1f, age / 0.2f) * Mathf.SmoothStep(0f, 1f, (1f - age) / 0.6f);
            }
        }

        // Darbe bloğun arkasına geçti. from: darbenin geldiği yan (1 sağ, -1 sol, 0 karşıdan)
        private void FeelBlow(IncomingBlow blow, float from, float share)
        {
            float weight = blow.Move.Weight;
            float power = Mathf.Clamp(Mathf.Pow(weight, 0.75f) * Mathf.Lerp(0.55f, 1f, share), 0.5f, 1.7f);
            // Öfkeliyken yediğini daha az hisseder
            power *= Mathf.Lerp(1f, 0.6f, fury);
            // Direkt her seferinde aynı yere inmez
            float drift = from != 0f ? from : Random.value < 0.5f ? 1f : -1f;
            bool isLow = blow.Kind == StrikeKind.Kick;

            Vector3 turn;
            Vector3 shift;
            switch (blow.Kind)
            {
                case StrikeKind.Hook:
                    turn = new Vector3(-1.5f, -11f * from, 8.5f * from);
                    shift = new Vector3(-0.075f * from, -0.015f, -0.03f);
                    break;
                case StrikeKind.Uppercut:
                    turn = new Vector3(-13f, 1.5f * drift, 3f * drift);
                    shift = new Vector3(0f, 0.045f, -0.06f);
                    break;
                case StrikeKind.Kick:
                    // Karnına yer: nefesi kesilir, öne katlanır
                    turn = new Vector3(8.5f, -2.5f * from, 4.5f * from);
                    shift = new Vector3(-0.03f * from, -0.12f, -0.05f);
                    break;
                default:
                    turn = new Vector3(-8.5f, -2.5f * drift, 2.5f * drift);
                    shift = new Vector3(0f, 0.01f, -0.075f);
                    break;
            }
            Jerk(turn * power, shift * power, blow.Move.Freeze * settings.Freeze);
            // Kollar darbeyle savrulur
            arms.Jolt(isLow ? new Vector3(-0.03f, -0.06f, -0.07f) * power : new Vector3(0.035f, -0.045f, -0.03f) * power);

            winceFrom = Time.time;
            wincePower = Mathf.Clamp01(0.5f + 0.35f * power);
            winceSide = from;
            isWinceLow = isLow;

            if (!isLow)
                flinch.Daze(0.13f * weight * weight * share * (1f - 0.6f * fury));
            hurtScreen.Hit(from, power, isLow ? 0f : share * weight);

            Play(settings.Flesh, 1f, 0.82f);
            Play(settings.Thud, 1f, Mathf.Max(0.5f, 0.75f - 0.1f * weight));
            if (!isLow)
                Play(settings.HurtSkull, Mathf.Clamp01(0.45f + 0.35f * power), 1.1f - 0.1f * weight);
            if (blow.IsGun || weight > 1.4f)
                Play(settings.Bone, 0.5f, blow.IsGun ? 1.35f : 0.8f);
            Groan(power);
        }

        private void Jerk(Vector3 turn, Vector3 shift, float hold)
        {
            flinch.Hit(turn * settings.Camera, shift * settings.Camera, hold);
        }

        private void Groan(float power)
        {
            if (Time.time < nextVoiceTime || !IsAlive)
                return;
            nextVoiceTime = Time.time + VoicePause;
            Play(settings.HurtVoice, Mathf.Clamp01(0.4f + 0.3f * power), 0.94f - 0.05f * power);
        }

        // Canı yanan yeri koruyan eller. Yüze yiyince kollar yüze kapanır, karna yiyince dirsekler gövdeye çekilir.
        private void PlaceWince(ref HandPose left, ref HandPose right, ref float turn, ref Vector3 lean)
        {
            float amount = Wince;
            if (amount <= 0f)
                return;
            if (isWinceLow)
            {
                Vector3 fold = new Vector3(-0.055f, -0.12f, -0.075f) * amount;
                left.Wrist += fold;
                right.Wrist += fold + new Vector3(0.02f, -0.03f, 0.02f) * amount;
                lean += new Vector3(0f, -0.05f, 0.03f) * amount;
                return;
            }
            // Vurulan yandaki kol daha çok kalkar
            left = HandPose.Lerp(left, settings.BlockFront, amount * (winceSide > 0f ? 0.25f : 0.55f));
            right = HandPose.Lerp(right, settings.BlockFront, amount * (winceSide < 0f ? 0.25f : 0.55f));
            turn += -9f * winceSide * amount;
            lean += new Vector3(-0.02f * winceSide, -0.015f, -0.03f) * amount;
        }

        private void TendPain(float deltaTime)
        {
            flinch.Tick(deltaTime);
            hurtScreen.Tick(flinch.Dizzy, Mathf.SmoothStep(0f, 1f, fury), deltaTime);
        }

        // Ağır çekimde sesler boğuklaşır (0-1)
        public float Muffle
        {
            set
            {
                if (hurtScreen != null)
                    hurtScreen.Muffle = value;
            }
        }

        private void ClearPain()
        {
            flinch?.Clear();
            if (hurtScreen != null)
                Destroy(hurtScreen.gameObject);
        }
    }
}
