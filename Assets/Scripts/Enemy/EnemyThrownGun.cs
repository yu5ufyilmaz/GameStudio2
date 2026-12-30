using DotGalacticos.Melee;
using UnityEngine;

// Mermisi biten düşmanın oyuncuya fırlattığı silah. Yerdeki silahlar oyuncuya çarpmadığından isabeti kendisi
// ölçer; değince ya da yere düşünce sıradan bir silaha dönüşür.
[RequireComponent(typeof(Rigidbody))]
public class EnemyThrownGun : MonoBehaviour
{
    private const float HitRadius = 0.38f;
    private const float Lifetime = 2f;

    private EnemyController owner;
    private Transform target;
    private Rigidbody body;
    private Vector3 last;
    private int damage;

    public void Launch(EnemyController thrower, Transform player, int hitDamage)
    {
        owner = thrower;
        target = player;
        damage = hitDamage;
        body = GetComponent<Rigidbody>();
        // Atanın kendi gövdesine çarpıp elinde kalmasın: oyuncu, düşman, kemik katmanları
        body.excludeLayers = (1 << 6) | (1 << 9) | (1 << 10);
        last = body.worldCenterOfMass;
        Destroy(this, Lifetime);
    }

    private void FixedUpdate()
    {
        if (target == null)
            return;
        Vector3 now = body.worldCenterOfMass;
        Vector3 way = now - last;
        // Oyuncunun gövdesi: ayağından başına bir çizgi
        for (float t = 0f; t <= 1f; t += 0.25f)
        {
            Vector3 point = last + way * t;
            Vector3 spine = target.position;
            spine.y = Mathf.Clamp(point.y, spine.y + 0.2f, spine.y + 1.75f);
            if ((point - spine).sqrMagnitude < HitRadius * HitRadius)
            {
                Strike(point, way);
                return;
            }
        }
        last = now;
    }

    private void Strike(Vector3 point, Vector3 way)
    {
        bool isBlocked = target.TryGetComponent(out PlayerMelee melee) && melee.IsBlocking;
        if (!isBlocked && target.TryGetComponent(out PlayerHealth health))
        {
            int before = health.CurrentHealth;
            health.TakeDamage(damage, point);
            if (owner != null)
                owner.ReportHurt(before);
        }
        MeleeSettings settings = MeleeSettings.Current;
        MeleeSettings.PlayAt(settings.Thud, point, 0.8f, isBlocked ? 1.2f : 0.95f);
        body.linearVelocity = -way.normalized * 1.6f + Vector3.up * 1.4f;
        Destroy(this);
    }

    private void OnCollisionEnter(Collision collision)
    {
        Destroy(this);
    }
}
