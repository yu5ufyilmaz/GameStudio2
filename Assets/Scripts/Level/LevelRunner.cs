using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Küçük bölümleri çalıştırır: yürüme alanını kurar, düşmanları yerlerine koyar, oyuncu ölünce ya da çıkışa
// varınca bölümü baştan başlatır. Yeni bir bölümde duvar ve eşyalar Geometry'nin altında durur, kapılar durmaz.
[DefaultExecutionOrder(-300)]
public class LevelRunner : MonoBehaviour
{
    [Tooltip("Yürüme alanı bunun altındaki çarpışma kutularından kurulur")]
    [SerializeField]
    private Transform Geometry;

    [SerializeField]
    private GameObject EnemyPrefab;

    [SerializeField]
    private float RestartAfterDeath = 3f;

    [SerializeField]
    private float RestartAfterExit = 5f;

    private readonly List<EnemyController> enemies = new List<EnemyController>();
    private PlayerHealth player;
    private float startTime;
    private bool isOver;

    private void Awake()
    {
        NavMeshSurface surface = Geometry.gameObject.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();

        player = GameObject.FindGameObjectWithTag("Player").GetComponent<PlayerHealth>();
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
        foreach (EnemySpawnPoint point in GetComponentsInChildren<EnemySpawnPoint>())
            enemies.Add(point.Spawn(EnemyPrefab));
    }

    public void Finish()
    {
        if (isOver)
            return;

        int down = 0;
        foreach (EnemyController enemy in enemies)
            if (enemy == null || enemy.isDie)
                down++;
        int seconds = Mathf.RoundToInt(Time.time - startTime);
        InteractPrompt.Create().Show($"You made it out    {down}/{enemies.Count} down    {seconds / 60}:{seconds % 60:00}");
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
