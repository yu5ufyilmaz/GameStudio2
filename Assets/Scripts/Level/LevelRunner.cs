using System.Collections;
using System.Collections.Generic;
using DotGalacticos.Events;
using DotGalacticos.Guns.Demo;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Küçük bölümleri çalıştırır: yürüme alanını kurar, düşmanları yerlerine koyar, oyuncu ölünce son kayıt noktasından,
// çıkışa varınca en baştan başlatır. Yeni bir bölümde duvar ve eşyalar Geometry'nin altında durur, kapılar durmaz.
[DefaultExecutionOrder(-300)]
public class LevelRunner : MonoBehaviour
{
    [Tooltip("Yürüme alanı bunun altındaki çarpışma kutularından kurulur")]
    [SerializeField]
    private Transform Geometry;

    [SerializeField]
    private GameObject EnemyPrefab;

    [Tooltip("Yerden toplananlar; kayıt noktasından önce alınanlar ölünce geri gelmez")]
    [SerializeField]
    private Transform Pickups;

    [SerializeField]
    private float RestartAfterDeath = 3f;

    [SerializeField]
    private float RestartAfterExit = 8f;

    // Kayıttan dönen oyuncunun en az bu kadar canı olur (can sınırının payı)
    private const float LeastHealth = 0.6f;

    private readonly Dictionary<string, GameObject> pickups = new Dictionary<string, GameObject>();
    private PlayerHealth player;
    private BloodDebt debt;
    private LevelProgress loaded;
    private float startTime;
    private bool isOver;
    private int kills;

    public PlayerHealth Player => player;
    public bool IsOver => isOver;

    private void Awake()
    {
        NavMeshSurface surface = Geometry.gameObject.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();

        player = GameObject.FindGameObjectWithTag("Player").GetComponent<PlayerHealth>();
        debt = GetComponent<BloodDebt>();
        loaded = LevelProgress.Last != null && LevelProgress.Last.Scene == SceneManager.GetActiveScene().name ? LevelProgress.Last : null;

        if (Pickups != null)
            foreach (Transform pickup in Pickups)
                pickups[pickup.name] = pickup.gameObject;

        if (loaded != null)
            MovePlayer(loaded.Position, loaded.Yaw);
    }

    private void MovePlayer(Vector3 position, float yaw)
    {
        var body = player.GetComponent<CharacterController>();
        body.enabled = false;
        player.transform.SetPositionAndRotation(position + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
        body.enabled = true;
        Physics.SyncTransforms();
    }

    private void OnEnable()
    {
        player.OnDeath += OnPlayerDeath;
    }

    private void OnDisable()
    {
        if (player != null)
            player.OnDeath -= OnPlayerDeath;
    }

    private void Start()
    {
        startTime = Time.time;
        if (debt != null)
            debt.Begin(this, loaded);
        if (loaded != null)
            Load();
        foreach (EnemySpawnPoint point in GetComponentsInChildren<EnemySpawnPoint>())
            if (point.GetComponentInParent<SpawnStep>() == null)
                Spawn(point);
    }

    private void Load()
    {
        startTime -= loaded.Seconds;
        kills = loaded.Kills;
        player.CurrentHealth = Mathf.Clamp(loaded.Health, Mathf.RoundToInt(player.MaxHealth * LeastHealth), player.MaxHealth);
        player.GetComponent<PlayerGunSelector>().Restore(loaded.Guns);
        foreach (string taken in loaded.Taken)
            if (pickups.TryGetValue(taken, out GameObject pickup))
                pickup.SetActive(false);
        foreach (GameEvent played in GetComponentsInChildren<GameEvent>())
            if (loaded.Events.Contains(played.name))
                played.Skip();
    }

    public EnemyController Spawn(EnemySpawnPoint point)
    {
        EnemyController enemy = point.Spawn(EnemyPrefab);
        enemy.GetComponent<EnemyHealth>().OnDeath += _ => kills++;
        if (debt != null)
            debt.Watch(enemy, point.Title);
        return enemy;
    }

    // CheckpointStep çağırır
    public void Save(GameEvent current, Vector3 position, float yaw)
    {
        if (isOver || player.CurrentHealth <= 0)
            return;
        var progress = new LevelProgress
        {
            Scene = SceneManager.GetActiveScene().name,
            Position = position,
            Yaw = yaw,
            Health = player.CurrentHealth,
            Seconds = Time.time - startTime,
            Kills = kills,
            Guns = player.GetComponent<PlayerGunSelector>().Keep(),
        };
        foreach (GameEvent played in GetComponentsInChildren<GameEvent>())
            if (played == current || played.IsFinished)
                progress.Events.Add(played.name);
        foreach (KeyValuePair<string, GameObject> pickup in pickups)
            if (pickup.Value == null || !pickup.Value.activeSelf)
                progress.Taken.Add(pickup.Key);
        if (debt != null)
            debt.Save(progress);
        LevelProgress.Last = progress;
    }

    public void Finish()
    {
        if (isOver)
            return;
        int seconds = Mathf.RoundToInt(Time.time - startTime);
        InteractPrompt.Create().Show($"You made it out    {kills} down    {seconds / 60}:{seconds % 60:00}");
        LevelProgress.Last = null;
        StartCoroutine(Restart(RestartAfterExit));
    }

    private void OnPlayerDeath(Vector3 position)
    {
        if (!isOver)
            StartCoroutine(Restart(RestartAfterDeath));
    }

    private IEnumerator Restart(float delay)
    {
        isOver = true;
        yield return new WaitForSeconds(delay);
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}
