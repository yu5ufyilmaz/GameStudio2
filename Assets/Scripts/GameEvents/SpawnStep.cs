using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos.Events
{
    // Altındaki EnemySpawnPoint'lerin her birinde bir düşman çıkarır. EnemyStep'ten farkı: silah, savaş biçimi, can ve
    // ad noktanın kendisinden gelir. Bölüm başında değil, bu adım oynayınca çıkarlar; oyuncunun görmediği yere koy.
    [StepName("Bölüm düşmanları (EnemySpawnPoint'lerden)")]
    [AddComponentMenu("Sins/Event Steps/Spawn Points")]
    public class SpawnStep : EventStep
    {
        public enum Until
        {
            [InspectorName("Bekleme")]
            Nothing,

            [InspectorName("Bu olaydaki herkes ölene kadar")]
            AllDead,

            [InspectorName("Bu olaydaki adı olan düşman ölene kadar")]
            NamedDead,
        }

        [Tooltip("Bu olayda çıkmış düşmanlardan bu kadarı kalınca çıkarlar; -1 ise beklemezler")]
        [SerializeField]
        private int whenLeft = -1;

        [Tooltip("İşaretliyse çıkar çıkmaz oyuncunun üstüne gelirler, değilse yerlerinde beklerler")]
        [SerializeField]
        private bool isAlerted;

        [Tooltip("İşaretliyse bir ders uyandırana ya da vurulana kadar oyuncuya dokunmazlar")]
        [SerializeField]
        private bool isPassive;

        [SerializeField]
        private Until endsWhen = Until.Nothing;

        public override IEnumerator Play(GameEvent owner)
        {
            if (whenLeft >= 0)
                yield return new WaitUntil(() => CountAlive(owner) <= whenLeft);

            LevelRunner level = FindAnyObjectByType<LevelRunner>();
            if (level == null)
            {
                Debug.LogWarning($"{name}: sahnede LevelRunner yok, düşman çıkarılamadı.", this);
                yield break;
            }
            var spawned = new List<EnemyController>();
            foreach (EnemySpawnPoint point in GetComponentsInChildren<EnemySpawnPoint>())
            {
                EnemyController enemy = level.Spawn(point);
                spawned.Add(enemy);
                owner.Register(enemy);
                if (isPassive)
                {
                    enemy.SetPassive(true);
                    // Dersi başlamadan arkasından infaz edilmesin; LessonStep kaldırır
                    if (enemy.TryGetComponent(out EnemyReactions body))
                        body.IsSpared = true;
                }
            }

            if (isAlerted)
            {
                // Yeni doğanın Start'ı çalışmadan hedefi belli olmaz
                yield return null;
                yield return null;
                foreach (EnemyController enemy in spawned)
                    if (!IsDead(enemy))
                        enemy.Alert();
            }

            if (endsWhen == Until.AllDead)
                yield return new WaitUntil(() => owner.AreEnemiesDead);
            else if (endsWhen == Until.NamedDead)
                yield return new WaitUntil(() => !IsNamedAlive(owner));
        }

        private static int CountAlive(GameEvent owner)
        {
            int alive = 0;
            foreach (EnemyController enemy in owner.Enemies)
                if (!IsDead(enemy))
                    alive++;
            return alive;
        }

        // Adı olan düşman kurşunla ölmez (EnemySpawnPoint.Title)
        private static bool IsNamedAlive(GameEvent owner)
        {
            foreach (EnemyController enemy in owner.Enemies)
                if (!IsDead(enemy) && enemy.TryGetComponent(out EnemyReactions body) && body.RefusesBullets)
                    return true;
            return false;
        }
    }
}
