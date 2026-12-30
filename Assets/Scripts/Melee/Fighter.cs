using UnityEngine;

namespace DotGalacticos.Melee
{
    public enum FighterState
    {
        Ready,
        Windup,
        Strike,
        Contact,
        Recovery,
        Staggered,
        Blocking,
        Grabbing,
        Finishing,

        // Düşman yakasından tuttu
        Grabbed,

        // Sandalyeye bağlı
        Bound,
    }

    // Kendi sağına ya da soluna göre; Front direktleri ve aparkatı, yanlar kroşe ile tekmeyi durdurur
    public enum BlockSide
    {
        None,
        Left,
        Right,
        Front,
    }

    // Bir darbenin karşı tarafta ne yaptığı
    public enum BlowResult
    {
        Missed,
        Body,
        Head,
        Blocked,
        Parried,
    }

    // Düşmanın oyuncuya attığı darbe
    public struct IncomingBlow
    {
        public MeleeMove Move;
        public StrikeKind Kind;

        // Oyuncunun hangi yanına geliyor
        public bool IsOnRight;
        public float Damage;
        public Vector3 Direction;
        public Vector3 Point;
        public bool IsGun;
        public EnemyMelee Attacker;
    }

    // Dövüşen herkesin ortak çekirdeği: ne yaptığı ve dengesi. Oyuncuda ve düşmanda aynısı durur.
    [DisallowMultipleComponent]
    public class Fighter : MonoBehaviour
    {
        public float MaxBalance = 100f;

        [Tooltip("Son darbeden sonra dengenin toplanmaya başlaması için geçen süre (saniye)")]
        public float BalanceDelay = 1.5f;
        public float BalanceRecovery = 14f;

        public FighterState State { get; set; }
        public float Balance { get; private set; }

        public float Share => Balance / MaxBalance;

        private float recoverAt;

        private void Awake()
        {
            Balance = MaxBalance;
        }

        // Denge bu darbeyle bittiyse true döner ve denge yeniden dolar
        public bool LoseBalance(float amount)
        {
            recoverAt = Time.time + BalanceDelay;
            Balance -= amount;
            if (Balance > 0f)
                return false;
            Balance = MaxBalance;
            return true;
        }

        // Dengesi hemen tamamlanır
        public void Refill()
        {
            Balance = MaxBalance;
        }

        public void SetMaxBalance(float amount)
        {
            MaxBalance = amount;
            Balance = amount;
        }

        // Bir darbeyi karşılamak için hangi blok gerekir? isOnRight: darbe savunanın sağına geliyor
        public static BlockSide Needed(StrikeKind kind, bool isOnRight)
        {
            if (kind == StrikeKind.Straight || kind == StrikeKind.Uppercut)
                return BlockSide.Front;
            return isOnRight ? BlockSide.Right : BlockSide.Left;
        }

        private void Update()
        {
            if (Time.time >= recoverAt)
                Balance = Mathf.MoveTowards(Balance, MaxBalance, BalanceRecovery * Time.deltaTime);
        }
    }

    // Bir darbenin düşmana taşıdığı her şey
    public struct Blow
    {
        public StrikeKind Kind;
        public bool IsRight;

        // Sonuna kadar dolan kroşe bloğu ezer
        public bool BreaksGuard;

        // Sersemleyeni yere serer: dolu kroşe, tekme, sıçrayarak vuruş. Ötekiler ayakta sallar
        public bool Drops;

        // Dengesi yeni bitmiş olanı da yere serer
        public bool Topples;
        public int Damage;
        public float Balance;
        public float Weight;
        public float Impulse;
        public float Knockback;
        public float Freeze;
        public float Stumble;
        public float Throw;
        public Vector3 Point;
        public Vector3 Direction;
        public Collider Collider;
    }
}
