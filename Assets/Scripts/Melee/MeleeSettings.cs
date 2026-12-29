using UnityEngine;

namespace DotGalacticos.Melee
{
    // Yakın dövüşün ortak ayarları. Resources/Melee/MeleeSettings.asset dosyasından okunur; test sahnesindeki
    // ayar paneli de oyun sırasında bu dosyayı değiştirir.
    [CreateAssetMenu(fileName = "MeleeSettings", menuName = "Dövüş/Ayarlar")]
    public class MeleeSettings : ScriptableObject
    {
        [Header("Hamleler")]
        public MeleeMove LeftStraight;
        public MeleeMove RightStraight;

        [Header("Gard (kamera uzayı, sağ ele göre)")]
        public HandPose LeftGuard;
        public HandPose RightGuard;

        [Tooltip("Vurmayan elin gard duruşuna göre kaydığı yer")]
        public Vector3 CoverOffset = new Vector3(-0.02f, 0.03f, -0.05f);

        [Tooltip("Sıkılmış sağ yumruk: başparmak, işaret, orta, yüzük, serçe; her biri üç boğum "
            + "(derece, el T-pozda ve avuç aşağı bakarken). Sol el aynasıdır.")]
        public Vector3[] Fist;

        [Header("Canlı ayarlar (1 = hamlenin kendi değeri)")]
        [Range(0.5f, 2f)]
        public float Speed = 1f;

        [Range(0f, 3f)]
        public float Freeze = 1f;

        [Range(0f, 3f)]
        public float Camera = 1f;

        [Tooltip("Yumruğun ve bakışın hedefe çekilmesi")]
        [Range(0f, 1f)]
        public float Pull = 0.6f;

        [Tooltip("Düşmanın darbeyle savrulması")]
        [Range(0f, 3f)]
        public float Reaction = 1f;

        [Tooltip("Vuruşta düşmana doğru en uzun atılma (metre)")]
        [Range(0f, 2f)]
        public float Lunge = 0.9f;

        [Range(0f, 1f)]
        public float Volume = 0.9f;

        [Header("Akış")]
        [Tooltip("Erken basılan tuşun beklediği süre (saniye)")]
        public float InputBuffer = 0.2f;

        [Tooltip("Aynı elle üst üste vuruşun yavaşlaması")]
        public float SameHandSlowdown = 1.3f;

        [Tooltip("Boşa giden vuruşun toparlanma katı")]
        public float MissRecovery = 1.35f;

        [Tooltip("Düşman bu kadar yakınken gard kalkar (metre)")]
        public float GuardRange = 3.2f;

        [Tooltip("Son vuruştan sonra gardın açık kaldığı süre (saniye)")]
        public float GuardTime = 3f;

        [Header("Vurulan yerin hasar katı")]
        public float HeadMultiplier = 1.3f;
        public float BodyMultiplier = 1f;
        public float LimbMultiplier = 0.6f;

        [Header("Sesler")]
        public AudioClip[] Flesh;
        public AudioClip[] Thud;

        [Tooltip("Kafaya gelen ağır vuruşta üstüne biner")]
        public AudioClip[] Bone;
        public AudioClip[] Whoosh;

        private static MeleeSettings current;

        public static MeleeSettings Current
        {
            get
            {
                if (current == null)
                    current = Resources.Load<MeleeSettings>("Melee/MeleeSettings");
                return current;
            }
        }
    }
}
