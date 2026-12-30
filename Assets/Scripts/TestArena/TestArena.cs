using System.Collections;
using System.Collections.Generic;
using DotGalacticos;
using DotGalacticos.Events;
using DotGalacticos.Guns;
using DotGalacticos.Guns.Demo;
using Gelibolu.Combat;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Mekanik deneme sahnesi: yürüme alanını açılışta kurar, silahları ve düşmanları dizer, isabetleri
// ekranda gösterir. Yeni bir silah ya da düşman denemek için ilgili listeye eklemek yeterli.
[DefaultExecutionOrder(-300)]
public class TestArena : MonoBehaviour
{
    [Header("Yerler")]
    [SerializeField]
    private Transform[] WeaponStands;

    [SerializeField]
    private Transform[] AmmoStands;

    [Tooltip("Ateş etmeyen hedeflerin yerleri; ölen hedef kendiliğinden yenilenir")]
    [SerializeField]
    private Transform[] TargetPoints;

    [Tooltip("Çatışma alanındaki düşmanların yerleri; aynı zamanda devriye noktaları")]
    [SerializeField]
    private Transform[] FighterPoints;

    [SerializeField]
    private Transform BossPoint;

    [Header("Konulacaklar")]
    [SerializeField]
    private GameObject[] Weapons;

    [SerializeField]
    private GameObject[] AmmoAndHealth;

    [SerializeField]
    private GameObject EnemyPrefab;

    [SerializeField]
    private GameObject[] Bosses;

    [Tooltip("Çatışma alanındaki düşmanların silahları, sırayla dağıtılır")]
    [SerializeField]
    private GunScriptableObject[] EnemyGuns = new GunScriptableObject[0];

    [Header("İnfaz köşesi")]
    [Tooltip("Lavabo, ocak, ayna, tezgâh, kanca ve korkuluk; T ile yenilenir")]
    [SerializeField]
    private GameObject FinishCorner;

    [Tooltip("Arkası dönük, sessizce öldürülebilecek düşmanın yeri")]
    [SerializeField]
    private Transform SilentPoint;

    [SerializeField]
    private float TargetRespawnTime = 4f;

    [SerializeField]
    private float RestartAfterDeath = 3f;

    private readonly List<GameObject> pickups = new List<GameObject>();
    private readonly List<GameObject> fighters = new List<GameObject>();
    private readonly List<string> hits = new List<string>();
    private GameObject[] targets;

    private PlayerHealth player;
    private PlayerGunSelector guns;
    private bool isPeaceful;
    private bool isImmortal;
    private bool showHelp = true;
    private bool showMinds;
    private int nextBoss;
    private int damageTaken;
    private GUIStyle textStyle;

    // Yumruk hedefi: başlangıcın solunda durur, vurulsa da yerinden ayrılmaz, yüzünü oyuncuya döner
    private static readonly Vector3 PunchPoint = new Vector3(-4f, 0f, 1.5f);
    private Transform punchPoint;
    private GameObject punchTarget;
    private MeleeTuningPanel tuning;

    private void Awake()
    {
        // Zemin ve duvarlar bu nesnenin altında
        NavMeshSurface surface = gameObject.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();
        // Asıl köşe örnek olarak kapalı durur, oynanan onun kopyasıdır: kırılanlar T ile geri gelir
        if (FinishCorner != null)
            FinishCorner.SetActive(false);

        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        player = playerObject.GetComponent<PlayerHealth>();
        guns = playerObject.GetComponent<PlayerGunSelector>();
        targets = new GameObject[TargetPoints.Length];
    }

    private void OnEnable()
    {
        EnemyReactions.HitLanded += OnHitLanded;
        player.OnTakeDamage += OnPlayerHit;
        player.OnDeath += OnPlayerDeath;
    }

    private void OnDisable()
    {
        EnemyReactions.HitLanded -= OnHitLanded;
        if (player == null)
            return;
        player.OnTakeDamage -= OnPlayerHit;
        player.OnDeath -= OnPlayerDeath;
    }

    private void Start()
    {
        for (int i = 0; i < targets.Length; i++)
            targets[i] = SpawnEnemy(EnemyPrefab, TargetPoints[i], true);
        punchPoint = new GameObject("Punch Point").transform;
        punchPoint.SetParent(transform, false);
        punchPoint.position = PunchPoint;
        punchPoint.rotation = Quaternion.LookRotation(-PunchPoint);
        SpawnPunchTarget();
        tuning = gameObject.AddComponent<MeleeTuningPanel>();
        ResetArena();
        PlaceVictims();
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
            return;

        if (Input.GetKeyDown(KeyCode.T))
            ResetArena();
        if (Input.GetKeyDown(KeyCode.H))
            Refill();
        if (Input.GetKeyDown(KeyCode.P))
            SetPeaceful(!isPeaceful);
        if (Input.GetKeyDown(KeyCode.N))
            isImmortal = !isImmortal;
        if (Input.GetKeyDown(KeyCode.B))
            SpawnBoss();
        if (Input.GetKeyDown(KeyCode.Y))
            SpawnBrawler(0f, 3.5f, nextStyle);
        if (Input.GetKeyDown(KeyCode.J))
            SpawnPouncer();
        if (Input.GetKeyDown(KeyCode.K))
            foreach (GameEvent gameEvent in FindObjectsByType<GameEvent>(FindObjectsSortMode.None))
                gameEvent.Rearm();
        if (Input.GetKeyDown(KeyCode.U))
            for (int i = 0; i < 3; i++)
                SpawnBrawler((i - 1) * 35f, 4.5f, i);
        if (Input.GetKeyDown(KeyCode.O))
            DazeNearest();
        if (Input.GetKeyDown(KeyCode.F8))
            showMinds = !showMinds;
        if (Input.GetKeyDown(KeyCode.F1))
            showHelp = !showHelp;

        TendPunchTarget();

        if (isImmortal && player.CurrentHealth > 0 && player.CurrentHealth < player.MaxHealth)
            player.GainHealth(player.MaxHealth);
    }

    private void ResetArena()
    {
        foreach (GameObject fighter in fighters)
            if (fighter != null)
                Destroy(fighter);
        fighters.Clear();
        // Sıradaki her düşmanda başka bir silah olur
        for (int i = 0; i < FighterPoints.Length; i++)
        {
            GameObject fighter = SpawnEnemy(EnemyPrefab, FighterPoints[i], isPeaceful);
            if (EnemyGuns.Length > 0)
                fighter.GetComponent<EnemyController>().Arm(EnemyGuns[(i + firstGun) % EnemyGuns.Length]);
            fighters.Add(fighter);
        }
        firstGun++;

        if (FinishCorner != null)
        {
            if (corner != null)
                Destroy(corner);
            corner = Instantiate(FinishCorner, FinishCorner.transform.parent);
            corner.SetActive(true);
        }

        foreach (GameObject pickup in pickups)
            if (pickup != null)
                Destroy(pickup);
        pickups.Clear();
        PlacePickups(Weapons, WeaponStands);
        PlacePickups(AmmoAndHealth, AmmoStands);

        hits.Clear();
        damageTaken = 0;
    }

    private void PlacePickups(GameObject[] prefabs, Transform[] stands)
    {
        // Kaidesi olmayanlar son kaidenin yanına, aynı sırayla yere dizilir
        Transform last = stands[stands.Length - 1];
        Vector3 step = stands.Length > 1 ? last.position - stands[stands.Length - 2].position : Vector3.right;
        for (int i = 0; i < prefabs.Length; i++)
        {
            int extra = i - stands.Length + 1;
            Transform stand = extra > 0 ? last : stands[i];
            pickups.Add(Instantiate(prefabs[i], stand.position + step * Mathf.Max(0, extra), stand.rotation));
        }
    }

    private GameObject SpawnEnemy(GameObject prefab, Transform point, bool passive)
    {
        GameObject enemy = Instantiate(prefab, point.position, point.rotation);
        EnemyController controller = enemy.GetComponent<EnemyController>();
        // Hedefler kendi aralarında, savaşçılar çatışma alanında dolaşır; herkes başka noktadan başlasın
        Transform[] area = System.Array.IndexOf(TargetPoints, point) >= 0 ? TargetPoints : FighterPoints;
        var patrol = new Transform[area.Length];
        int first = Random.Range(0, patrol.Length);
        for (int i = 0; i < patrol.Length; i++)
            patrol[i] = area[(first + i) % patrol.Length];
        controller.SetPatrolPoints(patrol);
        controller.SetPassive(passive);
        return enemy;
    }

    private void SpawnPunchTarget()
    {
        punchTarget = SpawnEnemy(EnemyPrefab, punchPoint, true);
        punchTarget.GetComponent<EnemyController>().SetPatrolPoints(new[] { punchPoint });
    }

    private void TendPunchTarget()
    {
        if (punchTarget == null || !punchTarget.TryGetComponent(out EnemyReactions reactions) || !reactions.IsStanding)
            return;
        // Dayanıklı hedef: can dolar, vuruş hissi uzun uzun denenebilir
        EnemyHealth health = punchTarget.GetComponent<EnemyHealth>();
        if (tuning.IsTargetTough && health.CurrentHealth < health.MaxHealth / 2)
            health.CurrentHealth = health.MaxHealth;

        Vector3 toPlayer = player.transform.position - punchTarget.transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude > 0.01f)
            punchTarget.transform.rotation = Quaternion.RotateTowards(
                punchTarget.transform.rotation,
                Quaternion.LookRotation(toPlayer),
                160f * Time.deltaTime
            );
    }

    private GameObject corner;

    // İnfaz köşesindeki her eşyanın önünde bir düşman durur; ölünce yenisi gelir
    private void PlaceVictims()
    {
        if (corner != null)
            foreach (DotGalacticos.Melee.FinishSpot spot in corner.GetComponentsInChildren<DotGalacticos.Melee.FinishSpot>())
            {
                Vector3 front = spot.transform.position + spot.transform.forward * 1.15f;
                if (Physics.Raycast(front, Vector3.down, out RaycastHit ground, 3f, 1 << 7 | 1 << 8, QueryTriggerInteraction.Ignore))
                    front = ground.point;
                StartCoroutine(KeepVictim(front, spot.transform.rotation));
            }
        if (SilentPoint != null)
            StartCoroutine(KeepVictim(SilentPoint.position, SilentPoint.rotation));
    }

    private IEnumerator KeepVictim(Vector3 position, Quaternion rotation)
    {
        Transform point = new GameObject("Finish Victim Point").transform;
        point.SetParent(transform, false);
        point.SetPositionAndRotation(position, rotation);
        while (true)
        {
            GameObject victim = SpawnEnemy(EnemyPrefab, point, true);
            victim.GetComponent<EnemyController>().SetPatrolPoints(new[] { point });
            EnemyHealth health = victim.GetComponent<EnemyHealth>();
            while (victim != null && health.CurrentHealth > 0)
                yield return new WaitForSeconds(0.5f);
            yield return new WaitForSeconds(TargetRespawnTime);
        }
    }

    // En yakındaki ayakta düşman sersemler: infazı yumruk atmadan denemek için
    private void DazeNearest()
    {
        EnemyReactions nearest = null;
        float best = 6f;
        foreach (EnemyReactions enemy in FindObjectsByType<EnemyReactions>(FindObjectsSortMode.None))
        {
            float distance = Vector3.Distance(enemy.transform.position, player.transform.position);
            if (distance >= best || !enemy.IsStanding)
                continue;
            best = distance;
            nearest = enemy;
        }
        if (nearest != null)
            nearest.Daze();
    }

    private IEnumerator RespawnPunchTarget()
    {
        yield return new WaitForSeconds(TargetRespawnTime);
        SpawnPunchTarget();
    }

    private IEnumerator RespawnTarget(int index)
    {
        yield return new WaitForSeconds(TargetRespawnTime);
        // Ceset yerinde kalır, kendi süresi dolunca kaybolur
        targets[index] = SpawnEnemy(EnemyPrefab, TargetPoints[index], true);
    }

    private void SpawnBoss()
    {
        if (Bosses.Length == 0)
            return;
        fighters.Add(SpawnEnemy(Bosses[nextBoss], BossPoint, isPeaceful));
        nextBoss = (nextBoss + 1) % Bosses.Length;
    }

    private int firstGun;
    private int nextStyle;
    private static readonly string[] StyleNames = { "acemi", "kavgacı", "iri" };
    private static readonly DotGalacticos.Melee.MeleeStyle[] Styles =
    {
        DotGalacticos.Melee.MeleeStyle.Rookie, DotGalacticos.Melee.MeleeStyle.Brawler, DotGalacticos.Melee.MeleeStyle.Heavy,
    };

    // Oyuncunun önüne yumruklarıyla dövüşen bir düşman koyar; her basışta sıradaki tip gelir
    private GameObject SpawnBrawler(float angle, float distance, int style)
    {
        nextStyle = (style + 1) % Styles.Length;
        Vector3 way = Quaternion.Euler(0f, player.transform.eulerAngles.y + angle, 0f) * Vector3.forward;
        Vector3 spot = player.transform.position + way * distance;
        if (!NavMesh.SamplePosition(spot, out NavMeshHit ground, 3f, NavMesh.AllAreas))
            return null;
        GameObject enemy = Instantiate(EnemyPrefab, ground.position, Quaternion.LookRotation(-way));
        EnemyController controller = enemy.GetComponent<EnemyController>();
        controller.Style = Styles[style];
        controller.SetPatrolPoints(FighterPoints);
        controller.SetPassive(isPeaceful);
        controller.Arm(null);
        fighters.Add(enemy);
        return enemy;
    }

    // Beş metre öteden koşup üstüne atlayan düşman
    private void SpawnPouncer()
    {
        GameObject enemy = SpawnBrawler(0f, 5f, 1);
        if (enemy != null)
            EnemyPounce.Begin(enemy.GetComponent<EnemyController>(), new DotGalacticos.Melee.PounceSettings());
    }

    private void SetPeaceful(bool peaceful)
    {
        isPeaceful = peaceful;
        foreach (GameObject fighter in fighters)
            if (fighter != null)
                fighter.GetComponent<EnemyController>().SetPassive(peaceful);
    }

    private void Refill()
    {
        player.GainHealth(player.MaxHealth);
        foreach (GunScriptableObject gun in guns.Carried)
            gun.AmmoConfig.CurrentAmmo = gun.AmmoConfig.MaxAmmo;
    }

    private void OnPlayerHit(int damage)
    {
        damageTaken += damage;
    }

    private void OnPlayerDeath(Vector3 position)
    {
        StartCoroutine(Restart());
    }

    private IEnumerator Restart()
    {
        yield return new WaitForSeconds(RestartAfterDeath);
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    private void OnHitLanded(EnemyReactions enemy, BodyRegion region, int damage, int healthLeft)
    {
        float distance = Vector3.Distance(player.transform.position, enemy.transform.position);
        string result = healthLeft > 0 ? $"{healthLeft} can kaldı" : "ÖLDÜ";
        hits.Insert(0, $"{RegionName(region)}  -{damage}  {result}  ({distance:0} m)");
        if (hits.Count > 8)
            hits.RemoveAt(hits.Count - 1);

        int target = System.Array.IndexOf(targets, enemy.gameObject);
        if (target >= 0 && healthLeft <= 0)
            StartCoroutine(RespawnTarget(target));
        if (enemy.gameObject == punchTarget && healthLeft <= 0)
            StartCoroutine(RespawnPunchTarget());
    }

    private static string RegionName(BodyRegion region)
    {
        switch (region)
        {
            case BodyRegion.Head:
                return "Kafa";
            case BodyRegion.Torso:
                return "Göğüs";
            case BodyRegion.Abdomen:
                return "Karın";
            case BodyRegion.Pelvis:
                return "Kalça";
            case BodyRegion.LeftUpperArm:
            case BodyRegion.LeftForearm:
                return "Sol kol";
            case BodyRegion.RightUpperArm:
            case BodyRegion.RightForearm:
                return "Silah kolu";
            default:
                return region.IsLeftLeg() ? "Sol bacak" : "Sağ bacak";
        }
    }

    // Yapay zekayı ayarlarken: elindeki silah, davranışı, mermisi ve o an yaptığı iş
    private void DrawMinds()
    {
        Camera view = Camera.main;
        if (view == null)
            return;
        foreach (EnemyTactics mind in EnemySquad.Members)
        {
            Vector3 point = view.WorldToScreenPoint(mind.transform.position + Vector3.up * 2.1f);
            if (point.z < 0f || !mind.TryGetComponent(out EnemyController enemy) || enemy.IsPassive)
                continue;
            EnemyWeaponUse weapon = enemy.Weapon;
            string label = weapon != null ? $"{weapon.Gun.name} {weapon.Clip}/{weapon.Spare}" : "silahsız";
            label += $"\n{mind.Tactic} - {mind.StateName}{(mind.SeesPlayer ? " (görüyor)" : "")}";
            GUI.Label(new Rect(point.x - 90f, Screen.height - point.y - 40f, 260f, 60f), label, textStyle);
        }
    }

    private void OnGUI()
    {
        if (textStyle == null)
            textStyle = new GUIStyle(GUI.skin.label);
        textStyle.fontSize = Mathf.Max(12, Screen.height / 60);
        if (showMinds)
            DrawMinds();
        float line = textStyle.fontSize * 1.5f;
        float width = textStyle.fontSize * 32f;

        string text = $"Alınan hasar: {damageTaken}\n";
        if (showHelp)
            text =
                "T: düşmanları, silahları ve infaz köşesini yenile\n"
                + "H: can ve mermi doldur\n"
                + "E: ölen düşmanın üstünü ara\n"
                + $"P: düşmanlar {(isPeaceful ? "ateş etmiyor" : "ateş ediyor")}\n"
                + $"N: ölümsüzlük {(isImmortal ? "açık" : "kapalı")}\n"
                + "B: sıradaki boss\n"
                + "E: yerdeki silahı al    G: eldeki silahı fırlat\n"
                + "1: uzun silah    2: tabanca    3: silahı kaldır\n"
                + "Eller boşken sol / sağ tık: direkt\n"
                + "Basılı tut, bırak: kroşe    Yukarı tekerlek: it    V: tekme (silahla da)\n"
                + "Koşarken tık: sıçrayarak yumruk    Koşarken V: uçan tekme\n"
                + "Boşluk: blok, kollar vuruşun geldiği yana döner\n"
                + "Boşluk + sol / sağ tık: yanı kendin seç, doğruysa hiç hasar geçmez\n"
                + "Boşluğa vuruş değmeden hemen önce basmak: savuşturma\n"
                + "Q: yakala, yeniden Q: judo atışı    Tutarken tık: yumruk, V: diz\n"
                + "Düşman seni yakalarsa Q'ya art arda bas\n"
                + "F: infaz (sersemlemiş, yerdeki ya da tuttuğun düşman)\n"
                + "Sağ arka köşe, çevresel infazlar: O ile yakındaki düşmanı sersemlet, eşyanın yanında F\n"
                + "Arkası dönük düşmana yavaşça yaklaş, F: sessiz infaz (silah elindeyken de)\n"
                + $"Y: yumruklu rakip (sıradaki: {StyleNames[nextStyle]})    U: üç kişilik grup\n"
                + "J: üstüne atlayan düşman (Q'ya art arda: üstünden at)\n"
                + "K: arkandaki evin event'lerini yeniden kur\n"
                + "F2: yumruk ayarları\n"
                + "F8: düşmanların ne yaptığını başlarının üstünde göster\n"
                + "F9: çalan sesleri ve odanın ölçüsünü göster\n"
                + "F1: bu listeyi gizle\n\n"
                + text;
        text += string.Join("\n", hits);

        int lines = text.Split('\n').Length;
        var area = new Rect(line, Screen.height * 0.02f, width, lines * line);
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(area.x + 8f, area.y + 4f, area.width - 16f, area.height), text, textStyle);
    }
}
