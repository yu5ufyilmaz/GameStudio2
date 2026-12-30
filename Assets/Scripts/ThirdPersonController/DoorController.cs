using DotGalacticos.Sound;
using UnityEngine;
using UnityEngine.AI;

// Menteşesi etrafında dönen kapı. Oyuncu E ile açıp kapatır, yürüyen düşmanlar yaklaşınca kendiliğinden açılır.
[RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
public class DoorController : MonoBehaviour
{
    private const float EnemyCheckInterval = 0.25f;
    private const int EnemyMask = (1 << 9) | (1 << 10); // Enemy, Bones

    [Tooltip("Menteşenin yeri, kapının kendi uzayında")]
    [SerializeField]
    private Vector3 hinge;

    [Tooltip("Çift kanatlı kapıda diğer kanat; ikisi birlikte açılır")]
    [SerializeField]
    private DoorController partner;

    [SerializeField]
    private float openAngle = 85f;

    [Tooltip("Tam açılma süresi (saniye)")]
    [SerializeField]
    private float swingTime = 0.55f;

    [Tooltip("Düşman bu kadar yaklaşınca kapı açılır (metre)")]
    [SerializeField]
    private float enemyRange = 1.4f;

    public bool IsOpen { get; private set; }

    // Kilitli kapıyı oyuncu da düşman da açamaz; olaylar (GameEvents) açabilir
    [Tooltip("Oyuncu ve düşmanlar açamaz; bir event açana kadar kapalı kalır")]
    [SerializeField]
    private bool isLocked;

    public bool IsLocked
    {
        get => isLocked;
        set
        {
            isLocked = value;
            BlockPath();
            if (partner != null)
            {
                partner.isLocked = value;
                partner.BlockPath();
            }
        }
    }

    public bool IsMoving => swing < 1f;

    private static readonly Collider[] Nearby = new Collider[32];

    private BoxCollider box;
    private CharacterController player;

    private Vector3 closedPosition;
    private Quaternion closedRotation;
    private Vector3 hingePoint;
    private Vector3 closedCenter;

    private float angle;
    private float startAngle;
    private float targetAngle;
    private float moveTime = 0.55f;
    private float swing = 1f; // 0 hareketin başı, 1 sonu
    private bool ignoringPlayer;
    private string shutSound;
    private NavMeshObstacle barrier;
    private float nextEnemyCheck;

    private void Awake()
    {
        box = GetComponent<BoxCollider>();
        closedPosition = transform.position;
        closedRotation = transform.rotation;
        hingePoint = transform.TransformPoint(hinge);
        closedCenter = transform.TransformPoint(box.center);
        nextEnemyCheck = Time.time + Random.value * EnemyCheckInterval;

        BlockPath();
    }

    // Yürüyen düşman çarpışmaya bakmaz, kilitli kapının içinden geçerdi: kapalı ve kilitliyken yürüme alanını keser
    private void BlockPath()
    {
        if (box == null)
            return;
        bool isShut = isLocked && !IsOpen;
        if (isShut && barrier == null)
        {
            barrier = gameObject.AddComponent<NavMeshObstacle>();
            barrier.shape = NavMeshObstacleShape.Box;
            barrier.center = box.center;
            barrier.size = box.size;
            barrier.carving = true;
        }
        if (barrier != null)
            barrier.enabled = isShut;
    }

    private void Start()
    {
        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
        if (playerObject != null)
            player = playerObject.GetComponent<CharacterController>();
    }

    private void Update()
    {
        if (swing < 1f)
            Swing();
        else if (ignoringPlayer && !TouchesPlayer())
            IgnorePlayer(false);

        if (!IsOpen && !isLocked && Time.time >= nextEnemyCheck)
        {
            nextEnemyCheck = Time.time + EnemyCheckInterval;
            OpenForEnemies();
        }
    }

    // Kapı her zaman açan kişiden uzağa doğru açılır.
    public void ToggleDoor(Vector3 userPosition)
    {
        if (isLocked)
        {
            GameAudio.Play("Door.Locked", closedCenter);
            return;
        }
        SetOpen(!IsOpen, userPosition);
    }

    // seconds: hareketin süresi; 0 kapının kendi süresi
    public void SetOpen(bool open, Vector3 userPosition, float seconds = 0f)
    {
        Vector3 leaf = Flat(closedCenter - hingePoint);
        Vector3 normal = Vector3.Cross(Vector3.up, leaf).normalized;
        Vector3 away = Vector3.Dot(userPosition - closedCenter, normal) > 0f ? -normal : normal;

        if (open != IsOpen)
            PlayMove(open, seconds);
        Move(open, away, seconds);
        if (partner != null)
            partner.Move(open, away, seconds);
    }

    private void Move(bool open, Vector3 away, float seconds)
    {
        if (open == IsOpen)
            return;

        IsOpen = open;
        BlockPath();
        startAngle = angle;
        targetAngle = 0f;
        if (open)
        {
            // Pozitif açı kapıyı "up x leaf" yönüne götürür.
            Vector3 positiveSide = Vector3.Cross(Vector3.up, Flat(closedCenter - hingePoint));
            targetAngle = Vector3.Dot(positiveSide, away) > 0f ? openAngle : -openAngle;
        }
        swing = 0f;
        moveTime = seconds > 0f ? seconds : swingTime;

        // Dönen kanat oyuncuyu duvara sıkıştırmasın; oyuncu çekilince tekrar katı olur.
        IgnorePlayer(true);
    }

    // Kapanan kapı yerine oturunca vurur, açılan kapı başlarken. Olay atlanırken (çok kısa süre) sessizdir.
    private void PlayMove(bool open, float seconds)
    {
        shutSound = null;
        if (seconds > 0f && seconds < 0.05f)
            return;
        bool isFast = seconds > 0f && seconds < 0.3f;
        if (open)
            GameAudio.Play(isFast ? "Door.Burst" : "Door.Open", closedCenter);
        else
            shutSound = isFast ? "Door.Slam" : "Door.Close";
    }

    private void Swing()
    {
        swing = Mathf.MoveTowards(swing, 1f, Time.deltaTime / moveTime);
        angle = Mathf.Lerp(startAngle, targetAngle, Mathf.SmoothStep(0f, 1f, swing));

        Quaternion turn = Quaternion.AngleAxis(angle, Vector3.up);
        transform.SetPositionAndRotation(
            hingePoint + turn * (closedPosition - hingePoint),
            turn * closedRotation
        );
        if (swing >= 1f && shutSound != null)
        {
            GameAudio.Play(shutSound, closedCenter);
            shutSound = null;
        }
    }

    private void OpenForEnemies()
    {
        int count = Physics.OverlapSphereNonAlloc(
            closedCenter,
            enemyRange,
            Nearby,
            EnemyMask,
            QueryTriggerInteraction.Collide
        );
        for (int i = 0; i < count; i++)
        {
            NavMeshAgent agent = Nearby[i].GetComponentInParent<NavMeshAgent>();
            if (agent != null && agent.enabled && agent.velocity.sqrMagnitude > 0.04f)
            {
                SetOpen(true, agent.transform.position);
                return;
            }
        }
    }

    private void IgnorePlayer(bool ignore)
    {
        ignoringPlayer = ignore && player != null;
        if (player != null)
            Physics.IgnoreCollision(box, player, ignore);
    }

    private bool TouchesPlayer()
    {
        return player != null
            && player.enabled
            && Physics.ComputePenetration(
                box,
                transform.position,
                transform.rotation,
                player,
                player.transform.position,
                player.transform.rotation,
                out _,
                out _
            );
    }

    private static Vector3 Flat(Vector3 vector)
    {
        vector.y = 0f;
        return vector;
    }
}
