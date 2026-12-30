using DotGalacticos.Sound;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Kan, mermi çarpması, namlu alevi ve mermi izi. İlk kullanıldığında kendini kurar, sahneye koymak
// gerekmez. Parçacıklar tek sistemde toplanır, lekeler belli bir sayıdan sonra eskisinin yerine geçer.
public class CombatEffects : MonoBehaviour
{
    // Zemin ve duvarlar: Default, Obstacle, Ground, Probs
    private const int WorldMask = (1 << 0) | (1 << 7) | (1 << 8) | (1 << 16);

    private class Pool
    {
        public Transform Stain;
        public float Size;
        public float Age;
    }

    private static CombatEffects instance;
    private static Mesh quad;

    private CombatEffectsSettings settings;
    private ParticleSystem drops;
    private ParticleSystem mist;
    private ParticleSystem dust;
    private ParticleSystem debris;
    private ParticleSystem sparks;
    private ParticleSystem flash;
    private ParticleSystem chunks;

    private readonly Queue<GameObject> bloodStains = new Queue<GameObject>();
    private readonly Queue<GameObject> bulletHoles = new Queue<GameObject>();
    private readonly List<Pool> pools = new List<Pool>();
    private int stainCount;
    private int mistFrame;
    private int mistLeft;

    private static CombatEffects Get()
    {
        if (instance == null)
        {
            var asset = Resources.Load<CombatEffectsSettings>("Combat/CombatEffects");
            if (asset == null)
            {
                Debug.LogError("Resources/Combat/CombatEffects bulunamadı, çatışma efektleri kapalı.");
                asset = ScriptableObject.CreateInstance<CombatEffectsSettings>();
            }
            instance = new GameObject("Combat Effects").AddComponent<CombatEffects>();
            instance.settings = asset;
            instance.Build();
        }
        return instance;
    }

    #region Dışarıdan çağrılanlar

    public static CombatEffectsSettings Settings => Get().settings;

    // Kopan uzvun yerinden fışkıran kan; strength 1'den 0'a azalır
    public static void BloodSpurt(Vector3 point, Vector3 direction, float strength)
    {
        CombatEffects fx = Get();
        for (int i = Mathf.CeilToInt(9f * strength * fx.settings.BloodAmount); i > 0; i--)
        {
            Emit(
                fx.drops,
                point,
                (direction + Random.insideUnitSphere * 0.22f) * (Random.Range(1.4f, 3.4f) * (0.35f + strength))
                    + Vector3.up * Random.Range(0f, 0.8f),
                Random.Range(0.01f, 0.034f),
                Random.Range(0.4f, 0.9f)
            );
        }
    }

    // Kopan yerden saçılan et ve kemik parçaları; yere düşüp bir süre kalır
    public static void FleshChunks(Vector3 point, Vector3 along, Vector3 impulse)
    {
        CombatEffects fx = Get();
        Vector3 way = along * 0.8f + Vector3.ClampMagnitude(impulse, 9f) * 0.22f;
        for (int i = Mathf.CeilToInt(9f * Mathf.Min(1.5f, fx.settings.BloodAmount)); i > 0; i--)
            Emit(
                fx.chunks,
                point + Random.insideUnitSphere * 0.03f,
                way * Random.Range(0.4f, 1.3f) + Random.insideUnitSphere * 1.5f + Vector3.up * Random.Range(0.3f, 1.6f),
                Random.Range(0.008f, 0.026f),
                Random.Range(8f, 14f)
            );
    }

    // amount: 1 sıradan bir mermi yarası; saçma tanesi daha az, kafa vuruşu daha çok
    public static void BloodHit(Vector3 point, Vector3 direction, float amount)
    {
        CombatEffects fx = Get();
        GameAudio.Play("Impact.Flesh", point, Mathf.Lerp(0.5f, 1f, amount));
        amount *= fx.settings.BloodAmount;
        if (amount <= 0f)
            return;
        direction.Normalize();

        // Kanın çoğu merminin çıktığı yöne, azı geriye, atıcıya doğru saçılır
        int count = Mathf.CeilToInt(18f * amount);
        for (int i = 0; i < count; i++)
        {
            bool exits = Random.value < 0.7f;
            Vector3 way = exits ? direction : -direction;
            float speed = exits ? Random.Range(1.5f, 6.5f) : Random.Range(0.6f, 2.6f);
            Vector3 velocity =
                (way + Random.insideUnitSphere * 0.45f).normalized * speed
                + Vector3.up * Random.Range(0f, 1.2f);
            Emit(fx.drops, point, velocity, Random.Range(0.008f, 0.028f), Random.Range(0.35f, 0.9f));
        }
        // Kan bulutu yarı saydamdır ve yakından bütün ekranı kaplar: pompalının her saçması ayrı bulut çıkarmasın
        if (fx.mistFrame != Time.frameCount)
            fx.mistLeft = 3;
        fx.mistFrame = Time.frameCount;
        for (int i = Mathf.Min(fx.mistLeft, Mathf.CeilToInt(2f * amount)); i > 0; i--)
        {
            fx.mistLeft--;
            Emit(
                fx.mist,
                point + direction * 0.04f,
                (direction + Random.insideUnitSphere * 0.5f) * Random.Range(0.6f, 1.8f),
                Random.Range(0.18f, 0.32f) * Mathf.Sqrt(Mathf.Min(amount, 1.6f)),
                Random.Range(0.3f, 0.55f)
            );
        }

        // Arkadaki duvar
        Vector3 spray = (direction + Random.insideUnitSphere * 0.18f).normalized;
        if (
            Random.value < amount
            && Physics.Raycast(
                point,
                spray,
                out RaycastHit wall,
                3.5f,
                WorldMask,
                QueryTriggerInteraction.Ignore
            )
        )
        {
            float near = Mathf.Lerp(1f, 0.55f, wall.distance / 3.5f);
            fx.BloodStain(wall, Random.Range(0.45f, 0.85f) * near * Mathf.Clamp(amount, 0.6f, 1.6f), spray);
        }

        // Arkadaki zemin
        if (Random.value < amount * 0.8f)
        {
            Vector3 landing = point + Vector3.ProjectOnPlane(spray, Vector3.up) * Random.Range(0.2f, 1.3f);
            fx.FloorStain(landing, Random.Range(0.2f, 0.45f) * Mathf.Clamp(amount, 0.6f, 1.5f), spray);
        }
    }

    // Yumrukla patlayan ağız ve burun: birkaç damla vuruşun yönüne sıçrar, yere küçük bir leke düşer.
    // Mermi yarası gibi bulut çıkarmaz.
    public static void BloodSpit(Vector3 point, Vector3 direction, float amount)
    {
        CombatEffects fx = Get();
        amount *= fx.settings.BloodAmount;
        if (amount <= 0f)
            return;
        for (int i = Mathf.CeilToInt(Random.Range(6f, 11f) * amount); i > 0; i--)
        {
            Emit(
                fx.drops,
                point + Random.insideUnitSphere * 0.02f,
                (direction.normalized + Random.insideUnitSphere * 0.55f) * Random.Range(0.8f, 3.2f)
                    + Vector3.up * Random.Range(0f, 0.7f),
                Random.Range(0.005f, 0.015f),
                Random.Range(0.35f, 0.8f)
            );
        }
        if (Random.value < 0.5f * amount)
            fx.FloorStain(
                point + Vector3.ProjectOnPlane(direction, Vector3.up) * Random.Range(0.1f, 0.7f),
                Random.Range(0.08f, 0.2f),
                direction
            );
    }

    // Yaralının yürürken yere bıraktığı damla
    public static void BloodDrip(Vector3 point)
    {
        CombatEffects fx = Get();
        if (fx.settings.BloodAmount > 0f)
            fx.FloorStain(point, Random.Range(0.06f, 0.16f), Random.onUnitSphere);
    }

    // Ayağın bastığı yerde kan var mı; adım sesi ıslanır
    public static bool HasBlood(Vector3 feet)
    {
        if (instance == null)
            return false;
        foreach (GameObject stain in instance.bloodStains)
        {
            if (stain == null)
                continue;
            Vector3 way = stain.transform.position - feet;
            float reach = stain.transform.localScale.x * 0.4f;
            if (reach > 0.08f && Mathf.Abs(way.y) < 0.25f && way.x * way.x + way.z * way.z < reach * reach)
                return true;
        }
        return false;
    }

    // Cesedin altında yavaşça büyüyen göl
    public static void BloodPool(Vector3 point, float size)
    {
        CombatEffects fx = Get();
        if (fx.settings.BloodAmount <= 0f || !Floor(point, out RaycastHit floor))
            return;
        size = Fit(floor, size, Quaternion.LookRotation(floor.normal));
        if (size <= 0f)
            return;
        GameObject stain = fx.PlaceStain(
            fx.bloodStains,
            fx.settings.MaxBloodStains,
            fx.settings.BloodPool,
            floor,
            size,
            Vector3.zero
        );
        if (stain == null)
            return;
        stain.transform.localScale = Vector3.one * (size * 0.1f);
        fx.pools.Add(new Pool { Stain = stain.transform, Size = size });
    }

    // Kafa bir kenara çarptı: yüzeyden toz ve kırıntı kalkar, mermi deliği ve kıvılcım olmaz
    public static void SurfaceDust(RaycastHit hit, Vector3 direction)
    {
        CombatEffects fx = Get();
        Vector3 away = (hit.normal - direction.normalized * 0.4f).normalized;
        Emit(fx.dust, hit.point, (away + Random.insideUnitSphere * 0.4f) * Random.Range(0.3f, 1f), Random.Range(0.08f, 0.16f), Random.Range(0.4f, 0.7f));
        for (int i = 0; i < 6; i++)
            Emit(
                fx.debris,
                hit.point,
                (away + Random.insideUnitSphere * 0.8f + Vector3.up * 0.4f) * Random.Range(1f, 3.6f),
                Random.Range(0.006f, 0.02f),
                Random.Range(0.4f, 0.9f)
            );
    }

    // Yanan etten çıkan duman
    public static void Smoke(Vector3 point)
    {
        CombatEffects fx = Get();
        Emit(fx.dust, point + Random.insideUnitSphere * 0.05f, Vector3.up * Random.Range(0.5f, 1f) + Random.insideUnitSphere * 0.2f, Random.Range(0.1f, 0.2f), Random.Range(0.8f, 1.3f));
    }

    // Mermi duvara, yere ya da eşyaya çarptı
    public static void SurfaceHit(RaycastHit hit, Vector3 direction)
    {
        CombatEffects fx = Get();
        CombatSounds.BulletImpact(hit);
        Vector3 bounce = Vector3.Reflect(direction.normalized, hit.normal);
        Vector3 away = (hit.normal + bounce * 0.5f).normalized;

        for (int i = 0; i < 2; i++)
        {
            Emit(
                fx.dust,
                hit.point + hit.normal * 0.03f,
                (away + Random.insideUnitSphere * 0.35f) * Random.Range(0.5f, 1.6f),
                Random.Range(0.12f, 0.24f),
                Random.Range(0.5f, 0.9f)
            );
        }
        for (int i = Random.Range(5, 10); i > 0; i--)
        {
            Emit(
                fx.debris,
                hit.point + hit.normal * 0.02f,
                (away + Random.insideUnitSphere * 0.7f) * Random.Range(1f, 4.5f),
                Random.Range(0.005f, 0.017f),
                Random.Range(0.4f, 0.9f)
            );
        }
        for (int i = Random.Range(0, 5); i > 0; i--)
        {
            Emit(
                fx.sparks,
                hit.point + hit.normal * 0.02f,
                (bounce + Random.insideUnitSphere * 0.6f) * Random.Range(3f, 8f),
                Random.Range(0.004f, 0.008f),
                Random.Range(0.08f, 0.22f)
            );
        }

        // Hareketli şeylerde (kapı, fizik nesnesi) delik havada asılı kalmasın
        bool isWorld = (WorldMask & (1 << hit.collider.gameObject.layer)) != 0;
        if (
            isWorld
            && hit.rigidbody == null
            && hit.collider.GetComponentInParent<DoorController>() == null
        )
        {
            fx.PlaceStain(
                fx.bulletHoles,
                fx.settings.MaxBulletHoles,
                fx.settings.BulletHole,
                hit,
                Random.Range(0.05f, 0.075f),
                Vector3.zero
            );
        }
    }

    public static void MuzzleFlash(Vector3 muzzle, Vector3 direction)
    {
        CombatEffects fx = Get();
        Emit(fx.flash, muzzle, Vector3.zero, Random.Range(0.16f, 0.26f), 0.045f);
        Emit(fx.dust, muzzle, direction * 1.2f, 0.09f, 0.35f);
    }

    public static LineRenderer CreateTracer(string name)
    {
        LineRenderer tracer = new GameObject(name).AddComponent<LineRenderer>();
        tracer.sharedMaterial = Get().settings.Tracer;
        tracer.positionCount = 2;
        tracer.generateLightingData = true;
        // Arkası sivri, ucu kalın
        tracer.widthCurve = AnimationCurve.Linear(0f, 0.15f, 1f, 1f);
        tracer.shadowCastingMode = ShadowCastingMode.Off;
        tracer.receiveShadows = false;
        tracer.enabled = false;
        return tracer;
    }

    #endregion

    #region Lekeler

    private void FloorStain(Vector3 point, float size, Vector3 along)
    {
        if (Floor(point, out RaycastHit floor))
            BloodStain(floor, size, along);
    }

    private static bool Floor(Vector3 point, out RaycastHit floor)
    {
        return Physics.Raycast(
                point + Vector3.up * 0.3f,
                Vector3.down,
                out floor,
                3f,
                WorldMask,
                QueryTriggerInteraction.Ignore
            )
            && floor.normal.y > 0.5f;
    }

    private void BloodStain(RaycastHit hit, float size, Vector3 along)
    {
        if (settings.BloodSplats == null || settings.BloodSplats.Length == 0)
            return;
        if (hit.rigidbody != null || hit.collider.GetComponentInParent<DoorController>() != null)
            return;
        PlaceStain(
            bloodStains,
            settings.MaxBloodStains,
            settings.BloodSplats[Random.Range(0, settings.BloodSplats.Length)],
            hit,
            size,
            along
        );
    }

    private GameObject PlaceStain(
        Queue<GameObject> stains,
        int limit,
        Material material,
        RaycastHit hit,
        float size,
        Vector3 along
    )
    {
        if (material == null)
            return null;

        // Eğik gelen kan, geldiği yönde uzar
        Vector3 streak = Vector3.ProjectOnPlane(along, hit.normal);
        Quaternion rotation =
            streak.sqrMagnitude > 0.1f
                ? Quaternion.LookRotation(hit.normal, streak)
                : Quaternion.LookRotation(hit.normal)
                    * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        size = Fit(hit, size, rotation);
        if (size <= 0f)
            return null;

        GameObject stain = null;
        while (stain == null && stains.Count >= limit)
            stain = stains.Dequeue();
        if (stain == null)
        {
            stain = new GameObject("Stain", typeof(MeshFilter), typeof(MeshRenderer));
            stain.transform.SetParent(transform, false);
            stain.GetComponent<MeshFilter>().sharedMesh = Quad();
            stain.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
        else
        {
            Transform reused = stain.transform;
            pools.RemoveAll(pool => pool.Stain == reused);
        }
        stain.GetComponent<MeshRenderer>().sharedMaterial = material;

        // Üst üste binen lekeler titremesin diye her biri biraz farklı yükseklikte durur
        stainCount = (stainCount + 1) % 12;
        stain.transform.SetPositionAndRotation(
            hit.point + hit.normal * (0.003f + stainCount * 0.0005f),
            rotation
        );
        stain.transform.localScale = new Vector3(size, size * (1f + streak.magnitude * 0.6f), size);
        stains.Enqueue(stain);
        return stain;
    }

    // Leke duvarın ya da basamağın kenarından taşıyorsa küçültür; hiç sığmıyorsa 0 döner
    private static float Fit(RaycastHit hit, float size, Quaternion rotation)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            bool fits = true;
            for (int corner = 0; corner < 4 && fits; corner++)
            {
                var offset = new Vector3(
                    corner % 2 == 0 ? -0.4f : 0.4f,
                    corner < 2 ? -0.4f : 0.4f,
                    0f
                );
                Vector3 origin = hit.point + rotation * (offset * size) + hit.normal * 0.06f;
                fits =
                    Physics.Raycast(
                        origin,
                        -hit.normal,
                        out RaycastHit surface,
                        0.1f,
                        WorldMask,
                        QueryTriggerInteraction.Ignore
                    )
                    && Vector3.Dot(surface.normal, hit.normal) > 0.95f;
            }
            if (fits)
                return size;
            size *= 0.5f;
        }
        return 0f;
    }

    // Yüzü +Z yönüne bakan 1x1 kare
    private static Mesh Quad()
    {
        if (quad != null)
            return quad;
        quad = new Mesh { name = "Stain Quad" };
        quad.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f),
            new Vector3(0.5f, -0.5f),
            new Vector3(-0.5f, 0.5f),
            new Vector3(0.5f, 0.5f),
        };
        quad.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
        quad.triangles = new[] { 0, 1, 2, 2, 1, 3 };
        quad.RecalculateNormals();
        quad.RecalculateTangents();
        quad.RecalculateBounds();
        return quad;
    }

    private void Update()
    {
        for (int i = pools.Count - 1; i >= 0; i--)
        {
            Pool pool = pools[i];
            if (pool.Stain == null)
            {
                pools.RemoveAt(i);
                continue;
            }
            pool.Age += Time.deltaTime;
            float progress = Mathf.Clamp01(pool.Age / PoolSpreadTime);
            float spread = Mathf.Lerp(0.1f, 1f, 1f - (1f - progress) * (1f - progress));
            pool.Stain.localScale = Vector3.one * (pool.Size * spread);
            if (progress >= 1f)
                pools.RemoveAt(i);
        }
    }

    private const float PoolSpreadTime = 9f;

    #endregion

    #region Parçacıklar

    private void Build()
    {
        drops = CreateSystem("Blood Drops", settings.BloodDrop, 600, 1f, Shrink(), 1f, 1);
        Stretch(drops, 0.016f);
        mist = CreateSystem("Blood Mist", settings.BloodMist, 80, 0.15f, Grow(2.6f), 2.6f, 4);
        dust = CreateSystem("Impact Dust", settings.Dust, 120, -0.03f, Grow(3.2f), 3.2f, 4);
        debris = CreateSystem("Impact Debris", settings.Debris, 300, 1f, Shrink(), 1f, 1);
        sparks = CreateSystem("Impact Sparks", settings.Spark, 120, 0.6f, Shrink(), 1f, 1);
        Stretch(sparks, 0.02f);
        BuildChunks();
        flash = CreateSystem("Muzzle Flash", settings.MuzzleFlash, 30, 0f, Shrink(), 1f, 2);
        // Alev karesi canlanmaz, her atışta başka biri seçilir
        ParticleSystem.TextureSheetAnimationModule frames = flash.textureSheetAnimation;
        frames.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
        frames.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
    }

    private void BuildChunks()
    {
        chunks = CreateSystem("Flesh Chunks", settings.Stump, 60, 1f, Shrink(), 1f, 1);
        var model = Resources.Load<GameObject>("Combat/Kopma/Parca");
        MeshFilter filter = model != null ? model.GetComponentInChildren<MeshFilter>() : null;
        var chunkRenderer = chunks.GetComponent<ParticleSystemRenderer>();
        if (filter == null)
        {
            chunkRenderer.enabled = false;
            return;
        }
        chunkRenderer.renderMode = ParticleSystemRenderMode.Mesh;
        chunkRenderer.mesh = filter.sharedMesh;
        chunkRenderer.alignment = ParticleSystemRenderSpace.World;
        ParticleSystem.MainModule main = chunks.main;
        main.startRotation3D = true;
        main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        ParticleSystem.CollisionModule collision = chunks.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.collidesWith = WorldMask;
        collision.bounce = 0.12f;
        collision.dampen = 0.55f;
        collision.radiusScale = 0.6f;
        collision.enableDynamicColliders = false;
    }

    private ParticleSystem CreateSystem(
        string systemName,
        Material material,
        int maxParticles,
        float gravity,
        AnimationCurve sizeOverLife,
        float sizeMultiplier,
        int tiles
    )
    {
        var holder = new GameObject(systemName);
        // Kapalıyken eklenmezse sistem ayarlanmadan oynamaya başlıyor
        holder.SetActive(false);
        holder.transform.SetParent(transform, false);
        ParticleSystem system = holder.AddComponent<ParticleSystem>();

        ParticleSystem.MainModule main = system.main;
        main.playOnAwake = false;
        // Kendisi parçacık üretmez, sadece Emit ile gelenleri oynatır; durmaması için döngüde
        main.loop = true;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = maxParticles;
        main.gravityModifier = gravity;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = false;

        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(sizeMultiplier, sizeOverLife);

        if (tiles > 1)
        {
            // HDRP/Lit parçacık rengini okumadığı için bulutlar karelerde seyrelerek kaybolur
            ParticleSystem.TextureSheetAnimationModule frames = system.textureSheetAnimation;
            frames.enabled = true;
            frames.numTilesX = tiles;
            frames.numTilesY = tiles;
            frames.frameOverTime = new ParticleSystem.MinMaxCurve(
                1f,
                AnimationCurve.Linear(0f, 0f, 1f, 1f)
            );

            ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 0.15f;
            drag.dampen = 0.12f;
        }

        var particleRenderer = holder.GetComponent<ParticleSystemRenderer>();
        particleRenderer.sharedMaterial = material;
        particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
        particleRenderer.enabled = material != null;
        holder.SetActive(true);
        system.Play();
        return system;
    }

    private static void Stretch(ParticleSystem system, float velocityScale)
    {
        var particleRenderer = system.GetComponent<ParticleSystemRenderer>();
        particleRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        particleRenderer.velocityScale = velocityScale;
        particleRenderer.lengthScale = 1f;
    }

    private static AnimationCurve Shrink()
    {
        return new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.7f, 0.9f),
            new Keyframe(1f, 0f)
        );
    }

    // Küçük başlar, hızla açılıp ilk boyutunun "times" katına çıkar
    private static AnimationCurve Grow(float times)
    {
        return new AnimationCurve(
            new Keyframe(0f, 1f / times, 0f, 2f),
            new Keyframe(1f, 1f, 0f, 0f)
        );
    }

    private static void Emit(
        ParticleSystem system,
        Vector3 position,
        Vector3 velocity,
        float size,
        float lifetime
    )
    {
        system.Emit(
            new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
            },
            1
        );
    }

    #endregion
}
