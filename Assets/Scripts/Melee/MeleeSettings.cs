using UnityEngine;

namespace DotGalacticos.Melee
{
    public enum StrikeKind
    {
        Straight,
        Hook,
        Uppercut,
        Kick,

        // İki elle göğüsten itme
        Shove,

        // Yakadan yakalama; sadece düşman kullanır, oyuncununki PlayerMelee.Grab
        Grab,
    }

    // Yakın dövüşün ortak ayarları. Resources/Melee/MeleeSettings.asset dosyasından okunur; test sahnesindeki
    // ayar paneli de oyun sırasında bu dosyayı değiştirir.
    [CreateAssetMenu(fileName = "MeleeSettings", menuName = "Dövüş/Ayarlar")]
    public class MeleeSettings : ScriptableObject
    {
        [Header("Hamleler")]
        public MeleeMove LeftStraight;
        public MeleeMove RightStraight;
        public MeleeMove Hook;
        public MeleeMove Uppercut;
        public MeleeMove Kick;

        [Tooltip("Yakalanan düşmana diz")]
        public MeleeMove Knee;

        [Tooltip("Yerdekini ezme")]
        public MeleeMove Stomp;

        [Tooltip("İki elle itme; yukarı tekerlek")]
        public MeleeMove Shove;

        [Tooltip("Koşarken sıçrayıp inen yumruk")]
        public MeleeMove LeapPunch;

        [Tooltip("Koşarken uçan tekme")]
        public MeleeMove LeapKick;

        [Header("Gard (kamera uzayı, sağ ele göre)")]
        public HandPose LeftGuard;
        public HandPose RightGuard;

        [Tooltip("Karşıdan blok: iki kol yüzün önünde")]
        public HandPose BlockFront;

        [Tooltip("Yandan blok: o yanın kolu başı kapatır")]
        public HandPose BlockSide;

        [Tooltip("Yandan blokta öteki elin duruşu")]
        public HandPose BlockOther;

        [Tooltip("Denge bitince düşen eller")]
        public HandPose Broken;

        [Tooltip("Düşman yakaladığında onun bileklerine yapışan eller")]
        public HandPose Clutch;

        [Tooltip("Yaka tutan el; yeri her karede yakaya göre bulunur")]
        public HandPose Grip;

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

        [Tooltip("Tuş bundan uzun basılı kalırsa direkt yerine kroşe kurulur (saniye)")]
        public float HookHold = 0.15f;

        [Tooltip("Kroşenin sonuna kadar dolması için geçen süre (saniye)")]
        public float ChargeTime = 0.45f;

        [Tooltip("Aynı elle üst üste vuruşun yavaşlaması")]
        public float SameHandSlowdown = 1.3f;

        [Tooltip("Aynı elle ama başka bir vuruşa geçerken yavaşlama (sol direkt, sol kroşe)")]
        public float SameHandOtherMove = 1.12f;

        [Tooltip("Seride kol değiştikçe her vuruşun hızlanması; en çok üç vuruş birikir")]
        public float ChainSpeedup = 0.07f;

        [Tooltip("Vuruş bittikten sonra serinin açık kaldığı süre (saniye)")]
        public float ChainTime = 0.3f;

        [Tooltip("Boşa giden vuruşun toparlanma katı")]
        public float MissRecovery = 1.35f;

        [Tooltip("Düşman bu kadar yakınken gard kalkar (metre)")]
        public float GuardRange = 3.2f;

        [Tooltip("Son vuruştan sonra gardın açık kaldığı süre (saniye)")]
        public float GuardTime = 3f;

        [Header("Savunma")]
        [Tooltip("Blok, darbeden en çok bu kadar önce açıldıysa savuşturur (saniye)")]
        public float ParryWindow = 0.18f;

        [Tooltip("Savuşturulan düşmanın kaybettiği denge")]
        public float ParryBalance = 40f;

        [Tooltip("Savuşturulan düşmanın açık kaldığı süre (saniye)")]
        public float ParryStagger = 1f;

        [Tooltip("Sadece Boşluk basılıyken bloktan geçen hasar payı. Doğru yanı fareyle seçince hiç geçmez")]
        [Range(0f, 1f)]
        public float BlockedDamage = 0.12f;

        [Tooltip("Yanlış yöne tutulan bloktan geçen hasar payı")]
        [Range(0f, 1f)]
        public float WrongBlockDamage = 0.5f;

        [Tooltip("Vuruşun geleceği yan ekranın kenarında belirsin")]
        public bool ShowThreat = true;

        [Header("Düşman")]
        [Tooltip("Düşman vuruşlarının hasar katı")]
        public float EnemyDamage = 0.9f;

        [Tooltip("Düşmanın vuruşu kurma süresinin katı; büyüdükçe yönü okumak kolaylaşır")]
        public float EnemyWindup = 1f;

        [Tooltip("Düşmanın saldırılar arasında bekleme katı")]
        public float EnemyRest = 1f;

        [Tooltip("Düşmanın bloklama olasılığının katı")]
        public float EnemyBlock = 1f;

        [Header("Yakalama ve infaz")]
        [Tooltip("Yakalanan düşman bu sürede kurtulur (saniye)")]
        public float HoldTime = 2.5f;

        [Tooltip("Dengesi biten düşmanın sersem kaldığı, infaza açık olduğu süre (saniye)")]
        public float DazeTime = 2.6f;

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

        [Tooltip("Öfkelenince duyulan nefes")]
        public AudioClip Breath;

        [Header("Oyuncu darbe yiyince")]
        public AudioClip[] HurtVoice;

        [Tooltip("Yüze yiyince kafanın içinde duyulan ses")]
        public AudioClip[] HurtSkull;

        [Tooltip("Sersemken kulak çınlaması; döngüyle çalar")]
        public AudioClip HurtRing;

        [Tooltip("Ekranın kenarına sıçrayan kan")]
        public Texture2D[] HurtBlood;

        private static MeleeSettings current;

        public MeleeMove Get(StrikeKind kind, bool right)
        {
            switch (kind)
            {
                case StrikeKind.Hook:
                    return Hook;
                case StrikeKind.Uppercut:
                    return Uppercut;
                case StrikeKind.Kick:
                    return Kick;
                case StrikeKind.Shove:
                case StrikeKind.Grab:
                    return Shove;
                default:
                    return right ? RightStraight : LeftStraight;
            }
        }

        // Dünyada bir noktada ses çalar
        public static void PlayAt(AudioClip[] clips, Vector3 point, float volume, float pitch)
        {
            if (clips == null || clips.Length == 0)
                return;
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            AudioSource voice = new GameObject("Melee Sound").AddComponent<AudioSource>();
            voice.transform.position = point;
            voice.clip = clip;
            voice.volume = volume * Current.Volume * PlayerPrefs.GetFloat("SFXVolume", 1f);
            voice.pitch = pitch * Random.Range(0.94f, 1.06f);
            voice.spatialBlend = 1f;
            voice.minDistance = 2f;
            voice.Play();
            Destroy(voice.gameObject, clip.length / voice.pitch + 0.1f);
        }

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
