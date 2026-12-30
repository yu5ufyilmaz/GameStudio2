using DotGalacticos.Sound;
using UnityEngine;

namespace DotGalacticos.Enemy
{
    // Düşman mermisi. Yolunu her karede ışınla tarar, bu yüzden hızlı da olsa duvardan geçmez.
    // Görüntüsü oyuncunun mermisiyle aynı ince izdir.
    public class EnemyProjectile : MonoBehaviour
    {
        public float LifeTime = 3f;

        [SerializeField]
        private float TracerWidth = 0.012f;

        [SerializeField]
        private float TracerLength = 3f;

        // Mermiyi durdurmayan katmanlar: Ignore Raycast, Water, UI, Enemy, Bones, Pickups, Streaming
        // Volumes, Music Area, MiniMap, Icons
        private const int HitMask = ~(
            (1 << 2)
            | (1 << 4)
            | (1 << 5)
            | (1 << 9)
            | (1 << 10)
            | (1 << 11)
            | (1 << 12)
            | (1 << 13)
            | (1 << 14)
            | (1 << 15)
        );

        private Vector3 start;
        private Vector3 direction;
        private float speed;
        private float damage;
        private float travelled;
        private EnemyController owner;
        private LineRenderer tracer;
        private bool hasPassed;

        public void Launch(Vector3 origin, Vector3 aimDirection, float bulletSpeed, float bulletDamage, EnemyController shooter)
        {
            start = origin;
            direction = aimDirection.normalized;
            speed = bulletSpeed;
            damage = bulletDamage;
            owner = shooter;
            transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction));

            tracer = CombatEffects.CreateTracer("Enemy Tracer");
            tracer.widthMultiplier = TracerWidth;
            Destroy(gameObject, LifeTime);
        }

        private void Update()
        {
            if (tracer == null)
                return;

            float step = speed * Time.deltaTime;
            if (
                Physics.Raycast(
                    start + direction * travelled,
                    direction,
                    out RaycastHit hit,
                    step,
                    HitMask,
                    QueryTriggerInteraction.Ignore
                )
            )
            {
                PlayerHealth player = hit.collider.GetComponentInParent<PlayerHealth>();
                if (player != null)
                {
                    int before = player.CurrentHealth;
                    player.TakeDamage(Mathf.RoundToInt(damage), hit.point);
                    GameAudio.PlayOwn("Impact.Flesh");
                    if (owner != null)
                        owner.ReportHurt(before);
                }
                else
                    CombatEffects.SurfaceHit(hit, direction);
                Destroy(gameObject);
                return;
            }

            if (!hasPassed)
                hasPassed = CombatSounds.BulletPass(start + direction * travelled, start + direction * (travelled + step));
            travelled += step;
            tracer.enabled = true;
            tracer.SetPosition(0, start + direction * Mathf.Max(0f, travelled - TracerLength));
            tracer.SetPosition(1, start + direction * travelled);
        }

        private void OnDestroy()
        {
            if (tracer != null)
                Destroy(tracer.gameObject);
        }
    }
}
