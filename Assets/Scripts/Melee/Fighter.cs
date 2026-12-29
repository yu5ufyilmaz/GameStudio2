using UnityEngine;

namespace DotGalacticos.Melee
{
    public enum FighterState
    {
        Ready,
        Strike,
        Contact,
        Recovery,
        Staggered,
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

        private void Update()
        {
            if (Time.time >= recoverAt)
                Balance = Mathf.MoveTowards(Balance, MaxBalance, BalanceRecovery * Time.deltaTime);
        }
    }

    // Bir darbenin düşmana taşıdığı her şey
    public struct Blow
    {
        public int Damage;
        public float Balance;
        public float Weight;
        public float Impulse;
        public float Knockback;
        public float Freeze;

        // Tekme: düşmanı geriye iter, dengesi biterse yere serer
        public bool IsShove;
        public Vector3 Point;
        public Vector3 Direction;
        public Collider Collider;
    }
}
