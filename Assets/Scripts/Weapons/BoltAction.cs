using UnityEngine;

namespace DotGalacticos.Guns
{
    // Sürgülü tüfeğin mekaniği (Kar98). Her atıştan sonra kurma kolu çekilip boş kovan atılır;
    // doldururken sürgü açılır, boşsa beşli şerit, değilse tek tek fişek sürülür ve kapanır.
    // Tüfeğin kendi Animator'ı oynatılmaz, her karede istenen ana ayarlanır. Böylece sağ elin
    // hedefi ile sürgü hiç ayrışmaz. Eli bu hedefe FirstPersonView götürür.
    public class BoltAction : MonoBehaviour
    {
        private enum Phase
        {
            Ready,
            Fired,
            Cycling,
            Opening,
            InsertingClip,
            InsertingRound,
            Closing,
        }

        [Tooltip("Kurma kolunu tutan elin bileği (kurma koluyla birlikte hareket eder)")]
        [SerializeField]
        private Transform BoltGrip;

        [Tooltip("Doldururken sağ elin bileği (doldurma klipleri hareket ettirir)")]
        [SerializeField]
        private Transform ReloadGrip;

        [SerializeField]
        private GameObject SpentCase;

        [Header("El hedefini oyuncunun el kemiğine çevirir")]
        [SerializeField]
        private Quaternion WristRotation = Quaternion.identity;

        [SerializeField]
        private Vector3 WristOffset;

        [Header("Süreler (saniye)")]
        [SerializeField]
        private float BoltDelay = 0.3f;

        [SerializeField]
        private float CycleDuration = 1.62f;

        [SerializeField]
        private float OpenDuration = 0.62f;

        [SerializeField]
        private float ClipDuration = 1.65f;

        [SerializeField]
        private float RoundDuration = 0.78f;

        [SerializeField]
        private float CloseDuration = 0.68f;

        // Kliplerdeki anlar, klip süresine oranla
        private const float EjectTime = 0.607f;
        private const float BoltReleaseTime = 0.9f;
        private const float InsertTime = 0.72f;

        private const float ReachDuration = 0.2f;
        private const int StripSize = 5;
        private const int IgnoreRaycastLayer = 2;
        private const float CaseLifetime = 8f;

        // Mekaniğin sesleri: aşama, o aşamanın hangi anında (oran), ses, yükseklik
        private static readonly (Phase Phase, float Time, string Sound, float Volume)[] Sounds =
        {
            (Phase.Cycling, 0.08f, "MagTouch", 0.7f),
            (Phase.Cycling, 0.48f, "BoltBack", 0.8f),
            (Phase.Cycling, 0.86f, "BoltForward", 1f),
            (Phase.Opening, 0.12f, "MagTouch", 0.7f),
            (Phase.Opening, 0.66f, "BoltBack", 0.8f),
            (Phase.InsertingClip, 0.31f, "MagTouch", 0.8f),
            (Phase.InsertingClip, 0.36f, "RifleMagIn", 0.7f),
            (Phase.InsertingClip, 0.76f, "MagTouch", 0.6f),
            (Phase.InsertingRound, 0.42f, "ShellIn", 0.8f),
            (Phase.Closing, 0.6f, "BoltForward", 1f),
        };

        private Animator animator;
        private CharacterController owner;
        private AmmoScriptableObject ammo;
        private Phase phase;
        private float time;
        private bool isPhaseEventDone;

        public bool IsBusy => phase != Phase.Ready;
        public bool IsReloading => phase >= Phase.Opening;

        // Sağ elin kabzadan ayrılıp hedefe gitme oranı. Doldurma klipleri kabzadan başlayıp
        // kabzada bittiği için orada geçiş gerekmez.
        public float HandWeight
        {
            get
            {
                switch (phase)
                {
                    case Phase.Ready:
                        return 0f;
                    case Phase.Fired:
                        return Mathf.SmoothStep(0f, 1f, (time - BoltDelay) / ReachDuration + 1f);
                    case Phase.Cycling:
                        return 1f
                            - Mathf.SmoothStep(
                                0f,
                                1f,
                                (Progress - BoltReleaseTime) / (1f - BoltReleaseTime)
                            );
                    default:
                        return 1f;
                }
            }
        }

        // Parmakların kabzayı bırakıp açılma oranı
        public float FingerWeight
        {
            get
            {
                switch (phase)
                {
                    case Phase.Opening:
                        return Mathf.SmoothStep(0f, 1f, Progress / 0.3f);
                    case Phase.Closing:
                        return 1f - Mathf.SmoothStep(0f, 1f, (Progress - 0.75f) / 0.25f);
                    default:
                        return HandWeight;
                }
            }
        }

        // Şarjöre daha kaç fişek girebilir
        private int Missing =>
            Mathf.Min(ammo.ClipSize - ammo.CurrentClipAmmo, ammo.CurrentAmmo);

        private float Progress => Mathf.Clamp01(time / DurationOf(phase));

        private void Awake()
        {
            animator = GetComponent<Animator>();
            animator.speed = 0f;
            SpentCase.SetActive(false);
        }

        public void Initialize(CharacterController player)
        {
            owner = player;
        }

        public void OnFired()
        {
            Enter(Phase.Fired);
        }

        // Doldurmayı başlatır ve toplam süresini döndürür.
        public float BeginReload(AmmoScriptableObject ammoConfig)
        {
            ammo = ammoConfig;
            Enter(Phase.Opening);

            int missing = Missing;
            return OpenDuration
                + (NextInsertion() == Phase.InsertingClip ? ClipDuration : missing * RoundDuration)
                + CloseDuration;
        }

        // Oyuncunun sağ el kemiği için dünya uzayında hedef
        public void GetWrist(out Vector3 position, out Quaternion rotation)
        {
            Transform grip = IsReloading ? ReloadGrip : BoltGrip;
            rotation = grip.rotation * WristRotation;
            position = grip.position + rotation * WristOffset;
        }

        // Elin dünyaya göre hızı; ağır çekimde 1'den büyük
        public float Rate { get; set; } = 1f;

        private void Update()
        {
            if (phase == Phase.Ready)
                return;

            float before = Progress;
            time += Time.deltaTime * Rate;
            foreach ((Phase cuePhase, float cueTime, string sound, float volume) in Sounds)
                if (cuePhase == phase && before < cueTime && Progress >= cueTime)
                    GunHandling.PlaySound(sound, transform.position, volume, GunType.Kar98, true);

            if (!isPhaseEventDone)
                PlayPhaseEvent();

            if (time >= DurationOf(phase))
                Enter(NextPhase(), time - DurationOf(phase));
            else
                Sample();
        }

        private void PlayPhaseEvent()
        {
            if (phase == Phase.Cycling && Progress >= EjectTime)
            {
                isPhaseEventDone = true;
                ThrowCase();
            }
            else if (
                (phase == Phase.InsertingClip || phase == Phase.InsertingRound)
                && Progress >= InsertTime
            )
            {
                // Fişek görüntüde şarjöre girdiği anda mermi sayısı artar.
                isPhaseEventDone = true;
                int count = Mathf.Clamp(Missing, 0, phase == Phase.InsertingClip ? StripSize : 1);
                ammo.CurrentClipAmmo += count;
                ammo.CurrentAmmo -= count;
            }
        }

        private Phase NextPhase()
        {
            switch (phase)
            {
                case Phase.Fired:
                    return Phase.Cycling;
                case Phase.Opening:
                case Phase.InsertingClip:
                case Phase.InsertingRound:
                    return NextInsertion();
                default:
                    return Phase.Ready;
            }
        }

        private Phase NextInsertion()
        {
            int missing = Missing;
            if (missing <= 0)
                return Phase.Closing;
            return ammo.CurrentClipAmmo == 0 && missing >= StripSize
                ? Phase.InsertingClip
                : Phase.InsertingRound;
        }

        private void Enter(Phase next, float elapsed = 0f)
        {
            phase = next;
            time = elapsed;
            isPhaseEventDone = false;
            Sample();
        }

        private void Sample()
        {
            bool isStill = phase == Phase.Ready || phase == Phase.Fired;
            animator.Play(StateOf(phase), 0, isStill ? 0f : Mathf.Min(Progress, 0.9999f));
            animator.Update(0f);
        }

        private float DurationOf(Phase value)
        {
            switch (value)
            {
                case Phase.Fired:
                    return BoltDelay;
                case Phase.Cycling:
                    return CycleDuration;
                case Phase.Opening:
                    return OpenDuration;
                case Phase.InsertingClip:
                    return ClipDuration;
                case Phase.InsertingRound:
                    return RoundDuration;
                case Phase.Closing:
                    return CloseDuration;
                default:
                    return 1f;
            }
        }

        private static string StateOf(Phase value)
        {
            switch (value)
            {
                case Phase.Cycling:
                    return "Bolt";
                case Phase.Opening:
                    return "Reload Open";
                case Phase.InsertingClip:
                    return "Clip Insert";
                case Phase.InsertingRound:
                    return "Single Round";
                case Phase.Closing:
                    return "Reload Close";
                default:
                    return "Idle";
            }
        }

        // Klipteki animasyon olayının alıcısı. Kovanı zamanı gelince Update attığı için burada iş yok.
        public void EjectSpentCase() { }

        // Boş kovan tüfekten ayrılır, sağa fırlar ve yere düşer.
        private void ThrowCase()
        {
            GameObject casing = Instantiate(
                SpentCase,
                SpentCase.transform.position,
                SpentCase.transform.rotation
            );
            casing.name = "Kar98 Spent Case";
            casing.transform.localScale = SpentCase.transform.lossyScale;
            casing.layer = IgnoreRaycastLayer;
            casing.SetActive(true);

            Bounds bounds = casing.GetComponent<MeshFilter>().sharedMesh.bounds;
            Vector3 size = bounds.size;
            int axis =
                size.x >= size.y && size.x >= size.z ? 0
                : size.y >= size.z ? 1
                : 2;
            CapsuleCollider capsule = casing.AddComponent<CapsuleCollider>();
            capsule.center = bounds.center;
            capsule.direction = axis;
            capsule.height = size[axis];
            capsule.radius = Mathf.Min(size[(axis + 1) % 3], size[(axis + 2) % 3]) * 0.48f;
            if (owner != null)
                Physics.IgnoreCollision(capsule, owner);

            // Tüfek modelinde namlu -X, yukarı +Y, kovan çıkışı +Z yönünde.
            Vector3 side = transform.forward;
            Vector3 up = transform.up;
            Vector3 rear = transform.right;
            Rigidbody body = casing.AddComponent<Rigidbody>();
            body.mass = 0.012f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity =
                (side + up * 0.55f + rear * 0.12f) * 1.6f
                + (owner != null ? owner.velocity : Vector3.zero);
            body.angularVelocity = side * 8f + rear * 15f + up * 4f;
            Destroy(casing, CaseLifetime);
        }
    }
}
