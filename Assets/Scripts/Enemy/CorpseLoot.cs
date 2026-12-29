using System.Collections.Generic;
using DotGalacticos.Guns.Demo;
using UnityEngine;

// Ölen düşmanın üzerindeki eşyalar. Yere hiçbir şey düşmez; oyuncu cesede bakıp E'ye basar ve üstünü arar.
// Neyin çıkacağını EnemyController'daki "Üzerindeki eşyalar" listesi belirler.
public class CorpseLoot : MonoBehaviour
{
    private static readonly List<CorpseLoot> All = new List<CorpseLoot>();

    private readonly List<GameObject> items = new List<GameObject>();
    private EnemyReactions reactions;
    private Transform[] bodyParts;

    public bool IsEmpty => items.Count == 0;

    // Sendeleyen ya da can çekişen düşmanın üstü aranmaz
    private bool CanSearch => !IsEmpty && (reactions == null || !reactions.IsReady || reactions.IsLifeless);

    public static CorpseLoot Create(GameObject enemy, AmmoDrop[] possible, float chance)
    {
        var loot = enemy.AddComponent<CorpseLoot>();
        loot.Fill(possible, chance);
        return loot;
    }

    private void Fill(AmmoDrop[] possible, float chance)
    {
        reactions = GetComponent<EnemyReactions>();
        Animator animator = GetComponent<Animator>();
        bodyParts =
            animator != null && animator.isHuman
                ? new[]
                {
                    animator.GetBoneTransform(HumanBodyBones.Hips),
                    animator.GetBoneTransform(HumanBodyBones.Head),
                    animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg),
                    animator.GetBoneTransform(HumanBodyBones.RightLowerLeg),
                }
                : new[] { transform };

        if (possible == null || possible.Length == 0 || Random.Range(0f, 100f) > chance)
            return;

        // Bir eşya kesin çıkar, ötekiler kendi ihtimalleriyle
        float total = 0f;
        foreach (AmmoDrop drop in possible)
            total += drop.dropChance;
        float pick = Random.Range(0f, total);
        bool hasFirst = false;
        foreach (AmmoDrop drop in possible)
        {
            pick -= drop.dropChance;
            bool isFirst = !hasFirst && pick <= 0f;
            hasFirst |= isFirst;
            if (drop.ammoPrefab != null && (isFirst || Random.Range(0f, 100f) < drop.dropChance * 0.5f))
                items.Add(drop.ammoPrefab);
        }
    }

    private void OnEnable()
    {
        All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
    }

    // Oyuncunun baktığı, uzanabileceği en yakın ceset
    public static CorpseLoot Find(Transform eye, float reach)
    {
        CorpseLoot best = null;
        float bestScore = float.PositiveInfinity;
        foreach (CorpseLoot loot in All)
        {
            if (!loot.CanSearch)
                continue;
            foreach (Transform part in loot.bodyParts)
            {
                if (part == null)
                    continue;
                Vector3 toPart = part.position - eye.position;
                float angle = Vector3.Angle(eye.forward, toPart);
                if (toPart.magnitude > reach || angle > 28f || angle >= bestScore)
                    continue;
                // Duvarın arkasındaki ceset aranmaz
                if (Physics.Linecast(eye.position, part.position + Vector3.up * 0.1f, WallMask, QueryTriggerInteraction.Ignore))
                    continue;
                bestScore = angle;
                best = loot;
            }
        }
        return best;
    }

    // Default, Obstacle ve Ground katmanları
    private const int WallMask = (1 << 0) | (1 << 7) | (1 << 8);

    // Alınabilen her şeyi verir, ekranda gösterilecek yazıyı döndürür. Yer olmayan mermi cesette kalır.
    public string TakeAll(GameObject player)
    {
        var lines = new List<string>();
        var guns = player.GetComponent<DotGalacticos.Guns.Demo.PlayerGunSelector>();
        var health = player.GetComponent<PlayerHealth>();
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].TryGetComponent(out AmmoPickups ammo) && guns != null)
            {
                int given = guns.GiveAmmo(ammo.Type, ammo.AmmoAmount);
                string label = AmmoName(ammo.Type);
                lines.Add(given > 0 ? $"+{given} {label}" : given == 0 ? $"{label}: full" : $"{label}: no gun for it");
                if (given > 0)
                    items.RemoveAt(i);
            }
            else if (items[i].TryGetComponent(out HealthPickup heal) && health != null)
            {
                bool isHurt = health.CurrentHealth < health.MaxHealth;
                lines.Add(isHurt ? $"+{heal.HealthAmount} Health" : "Health: full");
                if (isHurt)
                {
                    health.GainHealth(heal.HealthAmount);
                    items.RemoveAt(i);
                }
            }
            else
                items.RemoveAt(i);
        }
        return string.Join("    ", lines);
    }

    private static string AmmoName(GunType type)
    {
        return type == GunType.Pistol ? "Pistol ammo"
            : type == GunType.Shotgun ? "Shotgun shells"
            : "Rifle ammo";
    }
}
