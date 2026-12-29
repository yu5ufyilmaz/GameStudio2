using UnityEngine;

namespace DotGalacticos.Melee
{
    // Oyuncunun etrafındaki dövüşçülerin sırası: aynı anda tek düşman vurur, ötekiler çevresinde bekler.
    public static class MeleeRing
    {
        // Bir düşmanın sırası bittikten sonra ötekinin başlaması için geçen süre (saniye)
        private const float Gap = 0.35f;

        // Takılıp kalan düşman sırayı sonsuza kadar tutmasın (saniye)
        private const float LongestTurn = 5f;

        private static EnemyMelee holder;
        private static float takenAt;
        private static float freeAt;
        private static float quietUntil;
        private static float lastFight = float.NegativeInfinity;

        // Yakında dövüş sürüyor mu? Uzaktakiler bu sırada daha seyrek ateş eder
        public static bool IsBusy => Time.time - lastFight < 1.5f;

        // Vurma sırası kimde
        public static EnemyMelee Attacker => holder;

        public static bool HasTurn(EnemyMelee enemy) => holder == enemy && Time.time >= quietUntil;

        public static void Touch()
        {
            lastFight = Time.time;
        }

        public static bool TryTake(EnemyMelee enemy)
        {
            if (Time.time < freeAt || Time.time < quietUntil)
                return false;
            if (holder != null && holder != enemy && holder.isActiveAndEnabled && Time.time - takenAt < LongestTurn)
                return false;
            holder = enemy;
            takenAt = Time.time;
            return true;
        }

        public static void Release(EnemyMelee enemy)
        {
            if (holder != enemy)
                return;
            holder = null;
            freeAt = Time.time + Gap;
        }

        // İnfaz sürerken kimse araya girmez
        public static void Quiet(float seconds)
        {
            quietUntil = Mathf.Max(quietUntil, Time.time + seconds);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            holder = null;
            takenAt = freeAt = quietUntil = 0f;
            lastFight = float.NegativeInfinity;
        }
    }
}
