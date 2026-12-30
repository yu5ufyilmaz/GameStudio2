using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos.Events
{
    public enum EventStart
    {
        [InspectorName("Oyuncu alana girince")]
        AreaEntered,

        [InspectorName("Oyuncu alandayken bir şeye bakınca")]
        LookedAt,

        [InspectorName("Bir kapı açılınca")]
        DoorOpened,

        [InspectorName("Düşmanlar ölünce")]
        EnemiesDead,

        [InspectorName("Başka bir event bitince")]
        AfterEvent,

        [InspectorName("Yalnızca koddan ya da başka event'in Sinyal adımından")]
        Manual,
    }

    // Oyun içi bir olay: ne zaman başlayacağı burada, ne olacağı altındaki adımlarda (EventStep) durur.
    // Adımlar Hierarchy'deki sırayla oynar; sırayı değiştirmek için sürüklemek yeter.
    // Alan fizik kullanmaz, yani mermileri ve bakışı kesmez.
    [DisallowMultipleComponent]
    [AddComponentMenu("Sins/Game Event")]
    public class GameEvent : MonoBehaviour
    {
        [Tooltip("Olayı ne başlatır?")]
        [SerializeField]
        private EventStart startsWhen = EventStart.AreaEntered;

        [Tooltip("Alanın boyutu (metre). Alanın ortası bu nesnenin yeridir; nesneyi döndürünce alan da döner.")]
        [SerializeField]
        private Vector3 areaSize = new Vector3(3f, 2.5f, 3f);

        [Tooltip("Oyuncunun bakacağı şey")]
        [SerializeField]
        private Transform lookTarget;

        [Tooltip("Bakış, hedeften en çok bu kadar sapabilir (derece)")]
        [Range(3f, 45f)]
        [SerializeField]
        private float lookAngle = 14f;

        [Tooltip("Bu kadar süre bakınca başlar (saniye)")]
        [SerializeField]
        private float lookTime = 0.15f;

        [SerializeField]
        private DoorController door;

        [Tooltip("Hepsi ölünce başlar. Boşsa aşağıdaki event'in çıkardığı düşmanlara bakar.")]
        [SerializeField]
        private EnemyController[] enemies = new EnemyController[0];

        [Tooltip("Beklenen event. Alana girince başlayan olayda boş bırakılabilir; doluysa o bitmeden alan çalışmaz.")]
        [SerializeField]
        private GameEvent otherEvent;

        [Tooltip("Koşul gerçekleştikten sonra ilk adımdan önce geçen süre (saniye)")]
        [SerializeField]
        private float startDelay;

        [Tooltip("İşaretliyse her seferinde yeniden oynar")]
        [SerializeField]
        private bool repeats;

        [Tooltip("Yeniden oynamadan önce geçmesi gereken süre (saniye)")]
        [SerializeField]
        private float cooldown = 10f;

        private readonly List<EnemyController> spawned = new List<EnemyController>();
        private Transform player;
        private Transform eye;
        private float lookedFor;
        private float readyAt;
        private int stepsRunning;

        public bool IsRunning { get; private set; }
        public bool IsFinished { get; private set; }

        // Bu olayda çıkan ya da uyanan düşmanlar
        public IReadOnlyList<EnemyController> Enemies => spawned;

        public EventStart StartsWhen => startsWhen;
        public Vector3 AreaSize
        {
            get => areaSize;
            set => areaSize = Vector3.Max(value, Vector3.one * 0.1f);
        }

        // İçinde başka bir event varsa onun adımları karışmaz
        public List<EventStep> Steps
        {
            get
            {
                var steps = new List<EventStep>();
                foreach (EventStep step in GetComponentsInChildren<EventStep>())
                    if (step.enabled && step.GetComponentInParent<GameEvent>() == this)
                        steps.Add(step);
                return steps;
            }
        }

        private void Start()
        {
            foreach (EventStep step in Steps)
                step.Prepare(this);
        }

        // Nesne kapatılınca yarım kalan olay takılı kalmasın
        private void OnDisable()
        {
            IsRunning = false;
        }

        private void Update()
        {
            if (IsRunning || IsFinished && !repeats || Time.time < readyAt || LoadingScreen.IsVisible || !FindPlayer())
                return;
            if (IsTriggered())
                Play();
        }

        // Olayı hemen başlatır; oynuyorsa bir şey yapmaz
        public void Play()
        {
            if (IsRunning || !isActiveAndEnabled)
                return;
            IsRunning = true;
            StartCoroutine(Run());
        }

        // Kayıt noktasından dönünce: olay oynamadan bitmiş sayılır; kapılar ve ışıklar son halini alır
        public void Skip()
        {
            StopAllCoroutines();
            IsRunning = false;
            IsFinished = true;
            foreach (EventStep step in Steps)
                step.Skip(this);
        }

        // Bitmiş olayı yeniden kurar
        public void Rearm()
        {
            StopAllCoroutines();
            IsRunning = IsFinished = false;
            readyAt = lookedFor = 0f;
            spawned.Clear();
            foreach (EventStep step in Steps)
                step.Prepare(this);
        }

        public void Register(EnemyController enemy)
        {
            if (enemy != null && !spawned.Contains(enemy))
                spawned.Add(enemy);
        }

        public bool AreEnemiesDead => AreDead(spawned);

        private IEnumerator Run()
        {
            if (startDelay > 0f)
                yield return new WaitForSeconds(startDelay);
            stepsRunning = 0;
            foreach (EventStep step in Steps)
            {
                if (step.Delay > 0f)
                    yield return new WaitForSeconds(step.Delay);
                if (step == null)
                    continue;
                if (step.Waits)
                    yield return step.Play(this);
                else
                    StartCoroutine(RunBeside(step));
            }
            while (stepsRunning > 0)
                yield return null;
            IsRunning = false;
            IsFinished = true;
            readyAt = Time.time + cooldown;
        }

        private IEnumerator RunBeside(EventStep step)
        {
            stepsRunning++;
            yield return step.Play(this);
            stepsRunning--;
        }

        #region Koşullar

        private bool FindPlayer()
        {
            if (player != null)
                return true;
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found == null)
                return false;
            player = found.transform;
            eye = Camera.main != null ? Camera.main.transform : player;
            return true;
        }

        private bool IsTriggered()
        {
            switch (startsWhen)
            {
                case EventStart.AreaEntered:
                    return (otherEvent == null || otherEvent.IsFinished) && IsInside(player.position);
                case EventStart.LookedAt:
                    lookedFor = IsInside(player.position) && IsLooking() ? lookedFor + Time.deltaTime : 0f;
                    return lookedFor > 0f && lookedFor >= lookTime;
                case EventStart.DoorOpened:
                    return door != null && door.IsOpen;
                case EventStart.EnemiesDead:
                    if (enemies.Length > 0)
                        return AreDead(enemies);
                    return otherEvent != null && otherEvent.IsFinished && otherEvent.spawned.Count > 0 && otherEvent.AreEnemiesDead;
                case EventStart.AfterEvent:
                    return otherEvent != null && otherEvent.IsFinished;
                default:
                    return false;
            }
        }

        // Ayak hizası alanın altında kalsa da sayılsın diye bel yüksekliğine bakılır
        private bool IsInside(Vector3 feet)
        {
            Vector3 local = Quaternion.Inverse(transform.rotation) * (feet + Vector3.up * 0.9f - transform.position);
            return Mathf.Abs(local.x) <= areaSize.x * 0.5f
                && Mathf.Abs(local.y) <= areaSize.y * 0.5f + 0.5f
                && Mathf.Abs(local.z) <= areaSize.z * 0.5f;
        }

        // Oyuncu, kemikler, pikaplar ve görünmez alanlar bakışı kesmez
        private const int SightMask = (1 << 0) | (1 << 7) | (1 << 8) | (1 << 16);

        private bool IsLooking()
        {
            if (lookTarget == null)
                return false;
            Vector3 way = lookTarget.position - eye.position;
            if (Vector3.Angle(eye.forward, way) > lookAngle)
                return false;
            return !Physics.Linecast(eye.position, lookTarget.position, out RaycastHit hit, SightMask, QueryTriggerInteraction.Ignore)
                || hit.transform.IsChildOf(lookTarget)
                || lookTarget.IsChildOf(hit.transform)
                || Vector3.Distance(hit.point, lookTarget.position) < 0.4f;
        }

        // Ölen düşmanın nesnesi bir süre sonra yok olur, o da ölü sayılır
        private static bool AreDead(IReadOnlyList<EnemyController> list)
        {
            foreach (EnemyController enemy in list)
                if (enemy != null && !EventStep.IsDead(enemy))
                    return false;
            return true;
        }

        #endregion

        private void OnDrawGizmos()
        {
            bool usesArea = startsWhen == EventStart.AreaEntered || startsWhen == EventStart.LookedAt;
            Color color = IsRunning ? new Color(1f, 0.25f, 0.1f) : IsFinished ? Color.gray : new Color(1f, 0.75f, 0.1f);
            Gizmos.color = color;
            if (usesArea)
            {
                Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, areaSize);
                color.a = 0.08f;
                Gizmos.color = color;
                Gizmos.DrawCube(Vector3.zero, areaSize);
                Gizmos.matrix = Matrix4x4.identity;
            }
            else
                Gizmos.DrawWireSphere(transform.position, 0.3f);

            color.a = 0.6f;
            Gizmos.color = color;
            if (startsWhen == EventStart.LookedAt && lookTarget != null)
                Gizmos.DrawLine(transform.position, lookTarget.position);
            if (startsWhen == EventStart.DoorOpened && door != null)
                Gizmos.DrawLine(transform.position, door.transform.position);
            if ((startsWhen == EventStart.AfterEvent || startsWhen == EventStart.EnemiesDead) && otherEvent != null)
                Gizmos.DrawLine(transform.position, otherEvent.transform.position);
#if UNITY_EDITOR
            UnityEditor.Handles.Label(transform.position + Vector3.up * (usesArea ? areaSize.y * 0.5f + 0.2f : 0.5f), name);
#endif
        }
    }
}
