using DotGalacticos.Guns;
using DotGalacticos.Guns.Demo;
using DotGalacticos.Melee;
using Gelibolu.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Oyuncudaki değerleri göstergeye taşır. Sahneye elle konmaz: içinde oyuncu olan her sahnede kendisi kurulur.
public class GameHud : MonoBehaviour
{
    // Harita şimdilik kapalı (Yusuf, 2026-12-30). Açınca eski harita ve kamerası geri gelir.
    private static readonly bool HasMap = false;
    private static readonly string[] MapObjects = { "MinimapCanvas", "MinimapCamera", "PlayerIcon" };

    private static GameHud current;

    private HudView view;
    private PlayerHealth health;
    private PlayerGunSelector guns;
    private ShootController shooting;
    private PlayerMelee melee;
    private Image oldCrosshair;
    private Transform eye;
    private Vector3[] damageFrom;
    private int nextArc;
    private bool isDead;
    private GunScriptableObject lastGun;
    private int lastClip;
    private const float HalfScreen = 540f; // arayüzün 1080 birimlik boyunun yarısı

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Watch()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (current != null)
            return;
        PlayerHealth player = FindFirstObjectByType<PlayerHealth>();
        if (player == null)
            return;

        if (!HasMap)
            foreach (string mapObject in MapObjects)
            {
                GameObject found = GameObject.Find(mapObject);
                if (found != null)
                    found.SetActive(false);
            }

        var root = new GameObject("GameHud");
        SceneManager.MoveGameObjectToScene(root, player.gameObject.scene);
        current = root.AddComponent<GameHud>();
        current.Bind(player);
    }

    private void Bind(PlayerHealth player)
    {
        health = player;
        guns = player.GetComponent<PlayerGunSelector>();
        shooting = player.GetComponent<ShootController>();
        view = HudView.Create(transform);
        damageFrom = new Vector3[view.DamageArcs];
        health.OnTakeDamage += OnDamage;
        health.OnDeath += OnDeath;
        EnemyReactions.HitLanded += OnHitLanded;

        // Eski nişangâhın açılıp kapanma kuralı geçerli, yalnız görüntüsü değişti
        GameObject old = GameObject.Find("AimImage");
        if (old != null && old.TryGetComponent(out oldCrosshair))
            oldCrosshair.color = Color.clear;
    }

    private void OnDestroy()
    {
        EnemyReactions.HitLanded -= OnHitLanded;
        if (health == null)
            return;
        health.OnTakeDamage -= OnDamage;
        health.OnDeath -= OnDeath;
    }

    private void LateUpdate()
    {
        view.SetVisible(!isDead && Time.timeScale > 0f && !LoadingScreen.IsVisible);
        view.SetHealth(health.CurrentHealth, health.MaxHealth);
        if (melee == null)
            health.TryGetComponent(out melee);
        if (melee != null)
            view.SetRage(melee.Rage, melee.IsEnraged);
        ShowGuns();
        TurnDamage();
        view.Tick(Time.unscaledDeltaTime);
    }

    private void ShowGuns()
    {
        if (guns == null)
            return;
        view.SetGun(0, Describe(guns.GetSlot(PlayerGunSelector.PrimarySlot)));
        view.SetGun(1, Pair(
            Describe(guns.GetSlot(PlayerGunSelector.SidearmSlot)), guns.GetSlot(PlayerGunSelector.LeftSlot)));

        GunScriptableObject gun = guns.IsUnarmed ? null : guns.ActiveGun;
        bool isReloading = gun != null && shooting != null && shooting.isReloading;
        view.SetReload(isReloading && shooting.ReloadDuration > 0f ? shooting.reloadElapsedTime / shooting.ReloadDuration : -1f);

        int clip = gun != null ? gun.AmmoConfig.CurrentClipAmmo : 0;
        if (guns.IsDual)
            clip += guns.LeftGun.AmmoConfig.CurrentClipAmmo;
        if (gun != null && gun == lastGun && clip < lastClip)
            view.Kick(12f);
        lastGun = gun;
        lastClip = clip;

        bool isShown = oldCrosshair == null || oldCrosshair.isActiveAndEnabled;
        view.SetCrosshair(isShown, gun != null, gun != null && shooting != null ? SpreadPixels(gun) : 4f);
    }

    // Nişangâhın açıklığı merminin gerçekten sapabileceği alanı gösterir
    private float SpreadPixels(GunScriptableObject gun)
    {
        if (eye == null && Camera.main != null)
            eye = Camera.main.transform;
        if (eye == null || !eye.TryGetComponent(out Camera lens))
            return 4f;
        float reach = Mathf.Tan(shooting.HipSpread * Mathf.Deg2Rad);
        if (gun.ShootConfig.SpreadType == BulletSpreadType.Simple)
            reach += gun.ShootConfig.MinSpread.x;
        return 4f + reach / Mathf.Tan(lens.fieldOfView * 0.5f * Mathf.Deg2Rad) * HalfScreen;
    }

    private static HudGun Describe(PlayerGunSelector.GunSlot slot)
    {
        if (slot.Gun == null)
            return default;
        return new HudGun
        {
            IsOwned = true,
            IsActive = slot.IsActive,
            Icon = slot.Gun.Icon,
            Name = slot.Gun.Name,
            Clip = slot.Clip,
            ClipSize = slot.Gun.AmmoConfig.ClipSize,
            Reserve = slot.Reserve,
        };
    }

    // İkinci tabanca aynı yuvada görünür; elde değilse soluk durur, mermisi yazılmaz
    private static HudGun Pair(HudGun gun, PlayerGunSelector.GunSlot left)
    {
        if (left.Gun == null)
            return gun;
        gun.LeftIcon = left.Gun.Icon;
        gun.HasLeft = true;
        gun.IsDual = left.IsActive;
        if (!left.IsActive)
            return gun;
        gun.LeftClip = left.Clip;
        gun.LeftClipSize = left.Gun.AmmoConfig.ClipSize;
        // Yedek mermi ortak
        gun.Reserve += left.Reserve;
        return gun;
    }

    private void OnHitLanded(EnemyReactions enemy, BodyRegion region, int damage, int healthLeft)
    {
        // Yumrukta işaret yok: vuruşun kendisi görünüyor
        if (guns != null && !guns.IsUnarmed)
            view.ShowHit(healthLeft <= 0);
    }

    private void OnDamage(int damage)
    {
        Vector3 from = health.LastHitPoint - health.transform.position;
        from.y = 0f;
        if (from.sqrMagnitude < 0.0004f)
            return;
        damageFrom[nextArc] = from.normalized;
        view.ShowDamage(nextArc);
        nextArc = (nextArc + 1) % damageFrom.Length;
    }

    // Oyuncu dönünce işaret de döner
    private void TurnDamage()
    {
        if (eye == null)
        {
            if (Camera.main == null)
                return;
            eye = Camera.main.transform;
        }
        for (int i = 0; i < damageFrom.Length; i++)
            if (view.IsDamageShown(i))
                view.TurnDamage(i, Vector3.SignedAngle(Vector3.ProjectOnPlane(eye.forward, Vector3.up), damageFrom[i], Vector3.up));
    }

    private void OnDeath(Vector3 position)
    {
        isDead = true;
    }
}
