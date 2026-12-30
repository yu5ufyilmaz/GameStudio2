using System.Collections;
using System.Collections.Generic;
using DotGalacticos.Melee;
using UnityEngine;
using UnityEngine.AI;

namespace DotGalacticos.Events
{
    // Düşman çıkarır ya da sahnede bekleyen düşmanı uyandırır.
    // Altına boş nesneler konursa her birinde bir düşman çıkar, yoksa adımın kendi yerinde tek düşman çıkar.
    [StepName("Düşman (çıkar / uyandır / üstüne atlat)")]
    [AddComponentMenu("Sins/Event Steps/Enemy")]
    public class EnemyStep : EventStep
    {
        public enum Behaviour
        {
            [InspectorName("Oyuncunun üstüne atlar")]
            Pounce,

            [InspectorName("Oyuncuyu fark eder, saldırır")]
            Attack,

            [InspectorName("Kendi haline bırakılır (devriye)")]
            Nothing,
        }

        public enum Until
        {
            [InspectorName("Bekleme")]
            Nothing,

            [InspectorName("Üstüne atlama bitene kadar")]
            PounceOver,

            [InspectorName("Hepsi ölene kadar")]
            Dead,
        }

        [Header("Kim")]
        [Tooltip("Sahnede duran düşmanlar. Olay başlayana kadar oyuncuyu fark etmezler (vurulurlarsa uyanırlar). Boşsa yenisi çıkar.")]
        [SerializeField]
        private EnemyController[] waitingEnemies = new EnemyController[0];

        [Tooltip("Yeni çıkacak düşman. Oyuncunun görmediği bir yere koy: köşe arkası, dolap, kapı arkası.")]
        [SerializeField]
        private GameObject enemyPrefab;

        [Tooltip("İşaretli değilse yeni çıkan düşman silahsızdır")]
        [SerializeField]
        private bool hasGun;

        [SerializeField]
        private MeleeStyle style = MeleeStyle.Random;

        [Header("Ne yapar")]
        [SerializeField]
        private Behaviour behaviour = Behaviour.Pounce;

        [SerializeField]
        private PounceSettings pounce = new PounceSettings();

        [Tooltip("Adımın bitmiş sayılması için ne beklenir?")]
        [SerializeField]
        private Until endsWhen = Until.PounceOver;

        private bool isAwake;

        public override void Prepare(GameEvent owner)
        {
            isAwake = false;
            foreach (EnemyController enemy in waitingEnemies)
            {
                if (IsDead(enemy))
                    continue;
                enemy.SetPassive(true);
                if (!enemy.TryGetComponent(out EnemyHealth health))
                    continue;
                EnemyController hurt = enemy;
                health.OnTakeDamage += _ =>
                {
                    if (!isAwake && hurt.IsPassive)
                        hurt.SetPassive(false);
                };
            }
        }

        public override IEnumerator Play(GameEvent owner)
        {
            isAwake = true;
            var enemies = new List<EnemyController>();
            foreach (EnemyController enemy in waitingEnemies)
                if (!IsDead(enemy))
                    enemies.Add(enemy);
            if (waitingEnemies.Length == 0)
                Spawn(enemies);

            var pounces = new List<EnemyPounce>();
            foreach (EnemyController enemy in enemies)
            {
                owner.Register(enemy);
                if (behaviour != Behaviour.Nothing)
                    enemy.SetPassive(false);
                if (behaviour == Behaviour.Pounce)
                    pounces.Add(EnemyPounce.Begin(enemy, pounce));
            }
            if (behaviour == Behaviour.Attack)
            {
                // Yeni doğanın Start'ı çalışmadan hedefi belli olmaz
                yield return null;
                yield return null;
                foreach (EnemyController enemy in enemies)
                    if (!IsDead(enemy))
                        enemy.Alert();
            }

            if (endsWhen == Until.PounceOver)
                yield return new WaitUntil(() => pounces.TrueForAll(p => p == null || !p.IsRunning));
            else if (endsWhen == Until.Dead)
                yield return new WaitUntil(() => enemies.TrueForAll(IsDead));
        }

        private void Spawn(List<EnemyController> enemies)
        {
            if (enemyPrefab == null)
            {
                Debug.LogWarning($"{name}: düşman prefabı seçilmemiş.", this);
                return;
            }
            foreach (Transform point in Points())
            {
                Vector3 position = point.position;
                // Yürünebilir zemine oturmazsa düşman hareket edemez
                if (NavMesh.SamplePosition(position, out NavMeshHit ground, 1.5f, NavMesh.AllAreas))
                    position = ground.position;
                else
                    Debug.LogWarning($"{point.name}: burada yürünebilir zemin (NavMesh) yok, düşman yürüyemez.", point);
                GameObject spawned = Instantiate(enemyPrefab, position, Quaternion.Euler(0f, point.eulerAngles.y, 0f));
                if (!spawned.TryGetComponent(out EnemyController enemy))
                    continue;
                enemy.Style = style;
                if (!hasGun)
                    Disarm(enemy);
                enemies.Add(enemy);
            }
        }

        private static void Disarm(EnemyController enemy)
        {
            if (enemy.Aim == null || enemy.Aim.Gun == null)
                return;
            GameObject gun = enemy.Aim.Gun.gameObject;
            enemy.Aim.Drop();
            Destroy(gun);
        }

        private List<Transform> Points()
        {
            var points = new List<Transform>();
            foreach (Transform child in transform)
                if (child.gameObject.activeSelf)
                    points.Add(child);
            if (points.Count == 0)
                points.Add(transform);
            return points;
        }

        protected override void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.15f, 0.1f, 0.9f);
            if (waitingEnemies != null && waitingEnemies.Length > 0)
            {
                DrawLines(waitingEnemies);
                Gizmos.DrawWireSphere(transform.position, 0.12f);
                return;
            }
            // Çıkacak düşmanın boyu, eni ve baktığı yön
            foreach (Transform point in Points())
            {
                Vector3 up = Vector3.up;
                Gizmos.DrawWireSphere(point.position + up * 0.3f, 0.3f);
                Gizmos.DrawWireSphere(point.position + up * 1.5f, 0.3f);
                Gizmos.DrawLine(point.position + up * 0.3f, point.position + up * 1.5f);
                Gizmos.DrawRay(point.position + up * 1.5f, Quaternion.Euler(0f, point.eulerAngles.y, 0f) * Vector3.forward * 0.8f);
            }
        }
    }
}
