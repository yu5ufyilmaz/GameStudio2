using System;
using System.Collections.Generic;
using Cinemachine;
using DotGalacticos.Guns;
using DotGalacticos.Guns.Demo;
using DotGalacticos.Melee;
using UnityEngine;
using UnityEngine.Rendering;

namespace DotGalacticos
{
    // Birinci şahıs görünümü. Oyuncunun asıl vücudu sadece gölge olarak çizilir. Kamerada görünenler
    // aynı modelden oyun başında oluşturulan iki kopyadır: silahı tutan kollar ve aşağı bakınca
    // görünen gövde ile bacaklar (kafası ve kolları yok, bacakları asıl iskeleti izler).
    // Silah kameraya göre durur, iki kol da her karede silahın üstündeki tutuşlara uzanır (GunGrips);
    // şarjör değiştirirken silahı ve sol eli GunHandling oynatır. Nişan, geri tepme ve sallanma kopyanın
    // tamamına uygulanır.
    [DefaultExecutionOrder(-100)]
    public partial class FirstPersonView : MonoBehaviour
    {
        // Bütün konumlar kamera uzayında ve metre cinsindendir (x sağ, y yukarı, z ileri).
        [Serializable]
        public class GunPose
        {
            public GunType Type;

            [Tooltip("Kolların bağlı olduğu gövdenin yana dönüşü (derece)")]
            public float BodyYaw;
            public Vector3 BodyOffset;

            [Tooltip("Silahın normal duruştaki yeri")]
            public Vector3 HipPosition;

            [Tooltip("Nişan alırken gözün geze uzaklığı (metre)")]
            public float EyeRelief;
            public float AimFieldOfView;

            [Tooltip("Namlunun kameradan uzaklığı; duvara yaklaşınca silah bu kadar pay bırakır")]
            public float Length;

            [Tooltip("Her atışta silahın geri tepmesi (metre)")]
            public float Kick;
        }

        // Görünen bir bacak. Ayak yere bastığı anda orada kalır, kalkınca animasyona geri döner.
        private class Leg
        {
            public Transform Thigh;
            public Transform Calf;
            public Transform Foot;
            public Transform Toe;

            // Asıl iskeletteki aynı kemikler; tekmenin gölgesi de düşsün
            public Transform[] Sources;

            // Ayağın, ucu ileri tabanı aşağı bakarkenki dönüşüne göre kendi dönüşü
            public Quaternion FootRest;
            public bool IsPlanted;
            public Vector3 PlantPoint;
            public float PlantYaw;

            // Animasyondaki ayağa göre kayma ve dönme
            public Vector3 Offset;
            public float Yaw;
        }

        [SerializeField]
        private Transform CameraRoot;

        [SerializeField]
        private CinemachineVirtualCamera VirtualCamera;

        [SerializeField]
        private Transform Skeleton;

        [SerializeField]
        private SkinnedMeshRenderer[] Renderers;

        [Header("Kamera")]
        [SerializeField]
        private float FieldOfView = 60f;

        [SerializeField]
        private float AimSpeed = 10f;

        [SerializeField, Range(0f, 2f)]
        [Tooltip("Yürürken kameranın adımlarla sallanma miktarı; 0 kapatır")]
        private float HeadBob = 1f;

        [Header("Silah duruşları")]
        [SerializeField]
        private GunPose[] Poses =
        {
            new GunPose
            {
                Type = GunType.Rifle,
                BodyYaw = 40f,
                BodyOffset = new Vector3(0.06f, -0.05f, 0.02f),
                HipPosition = new Vector3(0.13f, -0.19f, 0.33f),
                EyeRelief = 0.19f,
                AimFieldOfView = 42f,
                Length = 0.9f,
                Kick = 0.02f,
            },
            new GunPose
            {
                Type = GunType.Pistol,
                BodyYaw = 5f,
                BodyOffset = new Vector3(0.05f, -0.05f, 0.12f),
                HipPosition = new Vector3(0.11f, -0.19f, 0.38f),
                EyeRelief = 0.4f,
                AimFieldOfView = 48f,
                Length = 0.65f,
                Kick = 0.025f,
            },
            new GunPose
            {
                Type = GunType.Shotgun,
                BodyYaw = 40f,
                BodyOffset = new Vector3(0.06f, -0.05f, 0.03f),
                HipPosition = new Vector3(0.13f, -0.17f, 0.35f),
                EyeRelief = 0.26f,
                AimFieldOfView = 48f,
                Length = 0.9f,
                Kick = 0.06f,
            },
            new GunPose
            {
                Type = GunType.Kar98,
                BodyYaw = 20f,
                BodyOffset = new Vector3(0.07f, -0.05f, 0.24f),
                HipPosition = new Vector3(0.13f, -0.19f, 0.24f),
                EyeRelief = 0.36f,
                AimFieldOfView = 38f,
                Length = 1.05f,
                Kick = 0.07f,
            },
            new GunPose
            {
                Type = GunType.M1911,
                BodyYaw = 5f,
                BodyOffset = new Vector3(0.05f, -0.05f, 0.12f),
                HipPosition = new Vector3(0.1f, -0.225f, 0.4f),
                EyeRelief = 0.42f,
                AimFieldOfView = 48f,
                Length = 0.68f,
                Kick = 0.035f,
            },
            new GunPose
            {
                Type = GunType.G18,
                BodyYaw = 5f,
                BodyOffset = new Vector3(0.05f, -0.05f, 0.12f),
                HipPosition = new Vector3(0.1f, -0.225f, 0.4f),
                EyeRelief = 0.42f,
                AimFieldOfView = 48f,
                Length = 0.68f,
                Kick = 0.018f,
            },
        };

        private const string Prefix = "CC_Base_";

        // Modelin göz noktası, vücudun kendi uzayında.
        private static readonly Vector3 EyePoint = new Vector3(-0.0405f, 1.532f, 0.085f);
        private static readonly Vector3 RightElbowHint = new Vector3(0.6f, -1f, -0.3f);
        private static readonly Vector3 LeftElbowHint = new Vector3(-0.6f, -1f, -0.2f);

        // Kamera gövdenin merkezinden biraz önde, görünen gövde ise geride durur; böylece aşağı
        // bakınca yakanın içi değil, göğsün önü, bacaklar ve ayaklar görünür. Tam aşağı bakışta
        // yaka görüşe gireceği için gövde biraz daha geri çekilir.
        private const float CameraForward = 0.1f;
        private const float BodyBehindCamera = 0.2f;
        private const float BodyBehindLookingDown = 0.34f;

        // Paltonun etekleri bacakları kapatmasın diye geriye ve yana açılır (derece).
        private const string CoatName = "palto";
        private const float CoatBack = 20f;
        private const float CoatOut = 9f;

        // Silahsız duruş: gard ve vuruşların omuz yeri
        private static readonly GunPose UnarmedPose = new GunPose
        {
            BodyOffset = new Vector3(0f, -0.05f, 0.1f),
            HipPosition = new Vector3(0f, -0.25f, 0.3f),
            Length = 0.5f,
        };

        // Dövüşmezken kollar omuzdan sarkar ve adımla salınır. Omuzların göze göre kayması (metre):
        // yürürken gövdenin gerçek yerine yakın, koşarken eller görüşe girsin diye biraz yukarı ve önde.
        private static readonly Vector3 WalkShoulders = new Vector3(0f, 0.06f, 0.06f);
        private static readonly Vector3 RunShoulders = new Vector3(0f, 0.09f, 0.12f);

        // Nişan alırken nefesle oluşan hafif oynama (derece)
        private const float BreathAngle = 0.12f;

        private const float EquipDuration = 0.45f;

        // Ağır çekimde görüş bu kadar genişler (derece)
        private const float LeapWiden = 7f;

        // Silah prefabının içindeki nişan noktaları: gözün gezden arpacığa baktığı çizgi.
        // Yeni bir silaha bu iki boş nesneyi eklemek nişanın çalışması için yeterli.
        private const string RearSightName = "RearSight";
        private const string FrontSightName = "FrontSight";

        private Transform viewModel;

        // Dirsekte üst kol ile ön kolun ortasında duran kemik; deri burada ezilmesin
        private readonly Dictionary<string, Quaternion> elbowRests = new Dictionary<string, Quaternion>();

        // Bileğin son dönüşü; ters yöne sıçramasın
        private readonly float[] lastTwist = new float[2];

        // Dirseğin baktığı yön: önceki karede ve şimdi (kamera uzayı)
        private readonly Vector3[] elbowFrom = new Vector3[2];
        private readonly Vector3[] elbowBend = new Vector3[2];
        private readonly Vector3[] armFrom = new Vector3[2];
        private readonly Vector3[] armWay = new Vector3[2];
        private readonly float[] elbowTime = new float[2];
        private Transform armRoot;
        private Vector3 armRootPosition;
        private Quaternion armRootRotation;
        private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        private readonly Dictionary<Transform, Quaternion> restRotations =
            new Dictionary<Transform, Quaternion>();

        private PlayerGunSelector gunSelector;
        private ShootController shootController;
        private ThirdPersonController player;
        private CharacterController characterController;
        private PlayerHealth health;

        private GunPose pose;
        private GunScriptableObject gun;
        private int lastShotCount;
        private Transform frontSight;

        // Silahın tutuşları, hareketli parçaları ve şarjör değiştirmesi
        private GunHandling handling;
        private Transform gunHolder;
        private readonly Dictionary<HandGrip, Quaternion[]> gripFingers = new Dictionary<HandGrip, Quaternion[]>();
        private readonly Quaternion[] handRests = new Quaternion[2];
        private readonly Dictionary<Transform, Quaternion> fingerParents = new Dictionary<Transform, Quaternion>();
        private Quaternion[] restingIndex;

        // Parmağın tetiğe gitme oranı; nişan ve ateş dışında gövdenin yanında durur
        private float triggerBlend;

        // Sürgülü tüfekte sağ el kabzadan ayrılıp kurma koluna ve fişeklere gider.
        private BoltAction bolt;
        private Transform[] rightArm;
        private Transform[] leftArm;
        private Transform[][] handFingers;
        private Quaternion[] workingFingers;
        private Quaternion gunBody = Quaternion.identity;

        // Kopyanın nişan alırkenki yeri; normal duruşta sıfır noktasındadır.
        private Vector3 aimPosition;
        private Quaternion aimRotation = Quaternion.identity;

        private float aimBlend;
        private float workBlend;
        private float sprintBlend;
        private float wallBlend;
        private float equipTime;
        private float kick;

        // Fırlatma: geçen süre, eksiyse fırlatılmıyor
        private float throwTime = -1f;
        private bool isThrown;
        private Action throwReleased;
        private Action throwEnded;

        // Görünen gövde
        private Transform body;
        private Transform bodySkeleton;
        private Vector3 skeletonPosition;
        private Quaternion skeletonRotation;
        private Vector3 sourceHipPosition;
        private bool isHipMoved;
        private Transform bodyHip;
        private Transform bodyWaist;
        private Transform bodyNeck;
        private Quaternion waistRotation;
        private Transform sourceHip;
        private Transform leftToe;
        private Transform rightToe;
        private readonly List<KeyValuePair<Transform, Transform>> followedBones =
            new List<KeyValuePair<Transform, Transform>>();
        private float bodyDrop;
        private float toeRestHeight;
        private Leg[] legs;
        private readonly Transform[] coatThighs = new Transform[2];
        private readonly Quaternion[] coatRotations = new Quaternion[2];
        private Vector3 hipBeforeKick;
        private readonly Quaternion[] legsBeforeKick = new Quaternion[6];

        // Adımlar: asıl iskeletin ayaklarından okunur, kamera ve eller bunlarla sallanır.
        private Vector3 hipAverage;
        private float stepHeightAverage;
        private Vector2 bob;
        private Vector2 handBob;
        private float armSwing;

        // 0 kollar gövdeye bağlı sarkar, 1 dövüşte bakışla birlikte döner
        private float tension;
        private Quaternion toBody = Quaternion.identity;
        private float strafeRoll;
        private Quaternion viewRotation = Quaternion.identity;
        private Vector2 sway;
        private Vector3 lastLookAngles;

        // Boş kolların ağırlığı: bakış dönerken, yürümeye başlarken ve yere inerken eller geriden gelir,
        // biraz geçip yerine oturur (metre, kamera uzayı)
        private Vector3 heft;
        private Vector3 heftSpeed;
        private Vector3 lastVelocity;
        private Vector3 smoothPush;
        private const float HeftRate = 11f;
        private const float HeftDamping = 0.62f;

        private bool isDead;
        private float deathTime;
        private float eyeHeight;

        // Nişan alırken fareyi yavaşlatmak için: 1 normal görüş, küçüldükçe daha yakın görüş.
        public float ZoomFactor =>
            VirtualCamera != null
                ? Mathf.Tan(VirtualCamera.m_Lens.FieldOfView * 0.5f * Mathf.Deg2Rad)
                    / Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad)
                : 1f;

        // Silahın göze gelme oranı (0-1)
        public float AimAmount => frontSight != null ? aimBlend : 0f;

        // Göz arpacığın arkasına geçti; ortadaki nişangaha artık gerek yok.
        public bool IsLookingThroughSights => frontSight != null && aimBlend > 0.5f;

        #region Yakın dövüş

        // Yerdekine vururken öne eğilme (0-1)
        public float Stoop { get; set; }
        private static readonly Vector3 StoopOffset = new Vector3(0f, -0.62f, 0.3f);

        // 1'den büyük Stoop dizin üstüne çöker
        private const float DeepestStoop = 1.45f;
        private float StoopShare => (Mathf.SmoothStep(0f, 1f, Stoop) + Mathf.Max(0f, Stoop - 1f)) * (1f - Moves.CrouchAmount);

        // Gözü verilen yüksekliğe (dünya, metre) indirecek Stoop
        public float StoopTo(float height)
        {
            float room = 1f - Moves.CrouchAmount;
            if (room < 0.05f)
                return 0f;
            float standing = EyePosition.y - StoopOffset.y * StoopShare;
            float share = (standing - height) / (-StoopOffset.y * room);
            if (share <= 0f)
                return 0f;
            // SmoothStep'in tersi
            return share < 1f ? 0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * share) / 3f) : Mathf.Min(share, DeepestStoop);
        }

        // Yerdekine vururken görüntünün aşağı eğilmesi (derece); nişanı ve oyuncunun bakışını değiştirmez
        public float LookDown { get; set; }

        // Sırtüstü yere devrilme (0 ayakta, 1 yerde)
        public float Floored { get; set; }
        private const float FlooredEye = 0.4f;
        private const float FlooredBack = -0.12f;

        // Ellerdeki kan (0-1). Ten rengini koyu kırmızıya çeker; açıkta kalan tek ten ellerdir.
        private float shownBlood;

        public void ShowBlood(float amount)
        {
            if (Mathf.Abs(amount - shownBlood) < 0.01f)
                return;
            shownBlood = amount;
            Color stained = Color.Lerp(Color.white, new Color(0.5f, 0.07f, 0.05f), amount);
            foreach (SkinnedMeshRenderer shown in viewModel.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Material[] materials = shown.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !materials[i].name.StartsWith("Cha"))
                        continue;
                    var tint = new MaterialPropertyBlock();
                    tint.SetColor("_BaseColor", stained);
                    shown.SetPropertyBlock(tint, i);
                }
            }
        }

        // Gard ve vuruşların kol hareketi; zamanını PlayerMelee ilerletir
        public MeleeArms Melee { get; } = new MeleeArms();

        // Kol ve parmak kemikleri; HandContact elleri tuttuğu bedenin yüzeyinde durdurur. Parmaklar önce sağ, sonra sol
        public Transform Limb(string bone) => bones[Prefix + bone];
        public Transform[] FingerJoints => fingerJoints;
        public Quaternion[] FistHand => fistHand;
        public Quaternion[] OpenHand => openHand;

        // Yenen darbeyle savrulan baş; zamanını PlayerMelee ilerletir
        public Flinch Flinch { get; } = new Flinch();

        // Baş savrulurken eller onunla dönmez, bu kadarı eski yerinde kalır
        private const float HandsStay = 0.6f;

        // Tekmenin bacak hareketi; elde silah varken de çalışır
        public MeleeLeg Kick { get; } = new MeleeLeg();

        // Eller ve bacaklar bu karedeki yerine kondu; PlayerMelee vuruşun değip değmediğine burada bakar
        public event Action LimbsPlaced;

        // Atlayış, eğilme ve duvardan uzanma
        public PlayerMoves Moves { get; private set; }
        public float EyeHeight => eyeHeight;
        public Vector3 LookDirection => CameraRoot.forward;

        private Quaternion[] looseHand;
        private Quaternion[] openHand;
        private Quaternion[] fistHand;
        private Transform[] fingerJoints;

        public Vector3 EyePosition => CameraRoot.position;
        public Vector3 EyeAngles => CameraRoot.eulerAngles;

        // Dünyadaki bir noktanın, ellerin yazıldığı kamera uzayındaki yeri
        public Vector3 ToCamera(Vector3 point) => viewModel.InverseTransformPoint(point);

        // Duruşların yazıldığı bilek noktası. Görünen bilek bunun WristShift kadar önündedir.
        public Vector3 WristPoint(bool right) =>
            bones[Prefix + (right ? "R" : "L") + "_Hand"].position - FistDirection(right) * FirstPersonArms.WristShift;

        // Yumruğun önü: parmak köklerinin biraz ilerisi
        public Vector3 FistDirection(bool right)
        {
            string side = Prefix + (right ? "R" : "L");
            return (bones[side + "_Mid1"].position - bones[side + "_Hand"].position).normalized;
        }

        public Vector3 FistPoint(bool right)
        {
            return bones[Prefix + (right ? "R" : "L") + "_Mid1"].position + FistDirection(right) * 0.02f;
        }

        // Tekme uzayı: başlangıcı göz, yönü gövdenin baktığı yer
        private Vector3 KickOrigin => transform.TransformPoint(new Vector3(0f, eyeHeight, CameraForward));

        public Vector3 ToKickSpace(Vector3 point) => Quaternion.Inverse(transform.rotation) * (point - KickOrigin);

        public Vector3 AnklePoint => legs[1].Foot.position;

        public Vector3 SoleDirection =>
            legs[1].Foot.rotation * Quaternion.Inverse(legs[1].FootRest) * Vector3.down;

        // Verilen duruşta bilekten taban noktasına (tekme uzayı, metre)
        public Vector3 SoleFromAnkle(KickPose kickPose)
        {
            Quaternion now = legs[1].Foot.rotation * Quaternion.Inverse(legs[1].FootRest);
            Quaternion then = Quaternion.LookRotation(kickPose.Toes, -kickPose.Sole);
            return then * (Quaternion.Inverse(now) * (SolePoint - AnklePoint));
        }

        // Tabanın ön yarısı
        public Vector3 SolePoint =>
            Vector3.Lerp(legs[1].Foot.position, legs[1].Toe.position, 0.6f) + SoleDirection * 0.045f;

        // Yumruk bir yüzeyde durdurulunca elleri aynı karede yeni yerine koyar
        public void PlaceHandsAgain()
        {
            PlaceEmptyHands();
            PlaceViewModel();
        }

        #endregion

        // Merminin gideceği yön: nişan alırken arpacığın gösterdiği yer, almazken ekranın ortası.
        public Ray GetAimRay(Transform view)
        {
            Vector3 direction = IsLookingThroughSights
                ? Vector3.Slerp(
                    view.forward,
                    (frontSight.position - view.position).normalized,
                    aimBlend * 2f - 1f
                )
                : view.forward;
            return new Ray(view.position, direction);
        }

        private void Awake()
        {
            gunSelector = GetComponent<PlayerGunSelector>();
            shootController = GetComponent<ShootController>();
            player = GetComponent<ThirdPersonController>();
            characterController = GetComponent<CharacterController>();
            health = GetComponent<PlayerHealth>();
            eyeHeight = CameraRoot.localPosition.y;

            // İskelet henüz animasyonla oynamadan kopyalanmalı, bu yüzden Awake ve erken çalışma sırası.
            BuildBody();
            BuildViewModel();

            string[] arm = { "Upperarm", "Forearm", "ForearmTwist01", "ForearmTwist02", "Hand" };
            rightArm = FindBones("R", arm);
            leftArm = FindBones("L", arm);
            handFingers = new[] { FindFingers("L"), FindFingers("R") };
            foreach (Transform[] fingers in handFingers)
                foreach (Transform joint in fingers)
                    fingerParents[joint] = joint.parent.rotation;
            handRests[0] = bones[Prefix + "L_Hand"].rotation;
            handRests[1] = bones[Prefix + "R_Hand"].rotation;

            // Silah elin değil kameranın çocuğu gibi durur; modellerin boyu el kemiğinin ölçeğine göre ayarlı.
            gunHolder = new GameObject("Gun").transform;
            gunHolder.SetParent(viewModel, false);
            gunHolder.localScale = bones["GunSpawnPoint"].lossyScale;

            // PlayerGunSelector ilk silahı kendi Awake'inde oluşturur, o yüzden önce bağlanıyoruz.
            gunSelector.GunEquipped += OnGunEquipped;
            gunSelector.GunHolstered += OnGunHolstered;
            gunSelector.SetGunParent(gunHolder);
            BuildLeftHolder();
            health.OnDeath += OnDeath;

            if (!TryGetComponent(out PlayerMelee _))
                gameObject.AddComponent<PlayerMelee>();
            Moves = gameObject.AddComponent<PlayerMoves>();
        }

        private void OnDestroy()
        {
            if (gunSelector != null)
            {
                gunSelector.GunEquipped -= OnGunEquipped;
                gunSelector.GunHolstered -= OnGunHolstered;
            }
            if (health != null)
                health.OnDeath -= OnDeath;
            if (viewModel != null)
                Destroy(viewModel.gameObject);
            if (body != null)
                Destroy(body.gameObject);
        }

        private void BuildViewModel()
        {
            // Oyuncunun altına konmuyor: Animator aynı isimli kemikleri orada bulursa karıştırabilir.
            viewModel = new GameObject("FirstPersonViewModel").transform;
            viewModel.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            armRoot = CopyBone(Skeleton, viewModel, bones);
            FirstPersonArms.ShapeHands(bones);
            foreach (Transform bone in bones.Values)
                restRotations[bone] = bone.localRotation;
            armRootPosition = armRoot.localPosition;
            armRootRotation = armRoot.localRotation;

            foreach (string side in new[] { "R", "L" })
                elbowRests[side] =
                    Quaternion.Inverse(bones[Prefix + side + "_Upperarm"].rotation)
                    * bones[Prefix + side + "_ElbowShareBone"].rotation;

            if (FirstPersonArms.Build(viewModel, bones, Renderers[0]))
            {
                foreach (SkinnedMeshRenderer source in Renderers)
                    source.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                return;
            }

            // Kol modeli yoksa karakterin kendi derisi çizilir. Gövde, boyun ve bacaklar kameranın arkasındaki tek
            // noktaya toplanır, yoksa aşağı bakınca görünen gövdenin üstüne binerler.
            Transform hidden = new GameObject("Hidden").transform;
            hidden.SetParent(viewModel, false);
            hidden.localPosition = new Vector3(0f, -0.35f, -0.45f);
            hidden.localScale = Vector3.one * 0.0001f;

            var armBones = new Dictionary<string, Transform>();
            foreach (string bone in bones.Keys)
                armBones[bone] = hidden;
            foreach (string side in new[] { "L_", "R_" })
                KeepBones(bones[Prefix + side + "Upperarm"], armBones);

            foreach (SkinnedMeshRenderer source in Renderers)
            {
                CopyRenderer(source, viewModel, armBones);
                source.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }

        private static void KeepBones(Transform bone, Dictionary<string, Transform> visible)
        {
            visible[bone.name] = bone;
            foreach (Transform child in bone)
                KeepBones(child, visible);
        }

        private static Transform CopyBone(
            Transform source,
            Transform parent,
            Dictionary<string, Transform> copies
        )
        {
            Transform copy = new GameObject(source.name).transform;
            copy.SetParent(parent, false);
            copy.localPosition = source.localPosition;
            copy.localRotation = source.localRotation;
            copy.localScale = source.localScale;
            copies[source.name] = copy;

            foreach (Transform child in source)
                CopyBone(child, copy, copies);

            return copy;
        }

        private static void CopyRenderer(
            SkinnedMeshRenderer source,
            Transform parent,
            Dictionary<string, Transform> copies
        )
        {
            var copy = new GameObject(source.name).AddComponent<SkinnedMeshRenderer>();
            copy.transform.SetParent(parent, false);
            copy.gameObject.layer = source.gameObject.layer;

            copy.sharedMesh = source.sharedMesh;
            copy.sharedMaterials = source.sharedMaterials;
            copy.bones = Array.ConvertAll(
                source.bones,
                bone => copies[bone != null ? bone.name : "RL_BoneRoot"]
            );
            copy.renderingLayerMask = source.renderingLayerMask;
            copy.shadowCastingMode = ShadowCastingMode.Off;
            copy.updateWhenOffscreen = true;
        }

        #region Görünen gövde

        private void BuildBody()
        {
            body = new GameObject("FirstPersonBody").transform;
            body.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var copies = new Dictionary<string, Transform>();
            bodySkeleton = CopyBone(Skeleton, body, copies);
            skeletonPosition = Skeleton.localPosition;
            skeletonRotation = Skeleton.localRotation;

            var sources = new Dictionary<string, Transform>();
            foreach (Transform bone in Skeleton.GetComponentsInChildren<Transform>(true))
                sources[bone.name] = bone;

            sourceHip = sources[Prefix + "Hip"];
            leftToe = sources[Prefix + "L_ToeBase"];
            rightToe = sources[Prefix + "R_ToeBase"];
            bodyHip = copies[Prefix + "Hip"];
            toeRestHeight = copies[Prefix + "L_ToeBase"].position.y;
            legs = Array.ConvertAll(
                new[] { "L_", "R_" },
                side => new Leg
                {
                    Thigh = copies[Prefix + side + "Thigh"],
                    Calf = copies[Prefix + side + "Calf"],
                    Foot = copies[Prefix + side + "Foot"],
                    Toe = copies[Prefix + side + "ToeBase"],
                    Sources = new[]
                    {
                        sources[Prefix + side + "Thigh"],
                        sources[Prefix + side + "Calf"],
                        sources[Prefix + side + "Foot"],
                    },
                }
            );
            foreach (Leg leg in legs)
            {
                Vector3 toes = leg.Toe.position - leg.Foot.position;
                toes.y = 0f;
                leg.FootRest =
                    Quaternion.Inverse(Quaternion.LookRotation(toes, Vector3.up)) * leg.Foot.rotation;
            }

            // Belden yukarısı nişan animasyonuyla öne eğilmesin, yoksa bacakların önünü kapatır.
            bodyWaist = copies[Prefix + "Waist"];
            bodyNeck = copies[Prefix + "NeckTwist01"];
            waistRotation = bodyWaist.rotation;
            bodyWaist.localScale = new Vector3(1f, 1f, 0.85f);

            // Kolları diğer kopya çiziyor, kafa ise kameranın yerinde.
            foreach (string hidden in new[] { "L_Upperarm", "R_Upperarm", "NeckTwist01" })
                copies[Prefix + hidden].localScale = Vector3.one * 0.0001f;

            // Paltonun kendi uyluk kemikleri var; bacaklar hareket ederken etek açık kalır.
            var coatCopies = new Dictionary<string, Transform>(copies);
            for (int i = 0; i < 2; i++)
            {
                string thighName = Prefix + (i == 0 ? "L" : "R") + "_Thigh";
                Transform thigh = copies[thighName];
                coatThighs[i] = CopyBone(thigh, thigh.parent, coatCopies);
                coatRotations[i] =
                    Quaternion.AngleAxis(CoatBack, Vector3.right)
                    * Quaternion.AngleAxis(i == 0 ? -CoatOut : CoatOut, Vector3.forward)
                    * thigh.rotation;
                FollowBones(sources[thighName], copies);
            }
            followedBones.Add(Pair(sources, copies, "Hip"));
            followedBones.Add(Pair(sources, copies, "Pelvis"));

            foreach (SkinnedMeshRenderer source in Renderers)
            {
                bool isCoat = source.name.StartsWith(CoatName, StringComparison.OrdinalIgnoreCase);
                CopyRenderer(source, body, isCoat ? coatCopies : copies);
            }
        }

        private static KeyValuePair<Transform, Transform> Pair(
            Dictionary<string, Transform> sources,
            Dictionary<string, Transform> copies,
            string bone
        )
        {
            return new KeyValuePair<Transform, Transform>(
                sources[Prefix + bone],
                copies[Prefix + bone]
            );
        }

        private void FollowBones(Transform source, Dictionary<string, Transform> copies)
        {
            if (!copies.TryGetValue(source.name, out Transform copy))
                return;

            followedBones.Add(new KeyValuePair<Transform, Transform>(source, copy));
            foreach (Transform child in source)
                FollowBones(child, copies);
        }

        // LateUpdate iskeleti kameraya göre kaydırıyor; animasyon ve fizik onu kendi yerinde bulsun.
        private void Update()
        {
            if (isDead)
                return;
            Skeleton.localPosition = skeletonPosition;
            Skeleton.localRotation = skeletonRotation;
            if (isHipMoved)
                sourceHip.localPosition = sourceHipPosition;
            isHipMoved = false;
        }

        private void PlaceBody()
        {
            // Asıl vücut da aynı yere kayar, yoksa gölgesi görünen gövdenin üstüne düşer.
            float pitch = Mathf.Asin(Mathf.Clamp(-CameraRoot.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float behind = Mathf.Lerp(
                BodyBehindCamera,
                BodyBehindLookingDown,
                Mathf.InverseLerp(45f, 68f, pitch)
            );
            Skeleton.position += transform.TransformVector(
                new Vector3(-hipAverage.x, bodyDrop, CameraForward - behind - hipAverage.z)
            );

            body.SetPositionAndRotation(transform.position, transform.rotation);
            bodySkeleton.localPosition = Skeleton.localPosition;
            bodyHip.localPosition = sourceHip.localPosition;
            foreach (KeyValuePair<Transform, Transform> pair in followedBones)
                pair.Value.localRotation = pair.Key.localRotation;

            bodyWaist.rotation = body.rotation * waistRotation;
            for (int i = 0; i < 2; i++)
                coatThighs[i].rotation = body.rotation * coatRotations[i];

            foreach (Leg leg in legs)
                PlantFoot(leg, Time.deltaTime);
            SinkBody();
            FoldLegs();
            TipBody();

            if (Kick.Weight > 0f)
            {
                hipBeforeKick = bodyHip.localPosition;
                for (int i = 0; i < 2; i++)
                {
                    legsBeforeKick[i * 3] = legs[i].Thigh.localRotation;
                    legsBeforeKick[i * 3 + 1] = legs[i].Calf.localRotation;
                    legsBeforeKick[i * 3 + 2] = legs[i].Foot.localRotation;
                }
                PlaceKick();
            }
        }

        // Eğilirken ve duvardan uzanırken: ayaklar bastığı yerde kalır, kalça iner ya da yana kayar
        private void SinkBody()
        {
            Vector3 shift = Moves.HipShift;
            if (shift.sqrMagnitude < 0.00001f)
                return;
            shift = transform.TransformVector(shift);
            Quaternion facing = body.rotation;

            var ankles = new Vector3[2];
            var feet = new Quaternion[2];
            for (int i = 0; i < 2; i++)
            {
                ankles[i] = legs[i].Foot.position;
                feet[i] = legs[i].Foot.rotation;
            }
            bodyHip.position += shift;
            sourceHipPosition = sourceHip.localPosition;
            isHipMoved = true;
            sourceHip.position += shift;

            // Gövde uzandığı yana yatar
            bodyWaist.rotation = facing * Quaternion.AngleAxis(-Moves.LeanAmount * 26f, Vector3.forward) * waistRotation;

            for (int i = 0; i < 2; i++)
            {
                Leg leg = legs[i];
                // Çömelince dizler hafif dışa açılır
                Vector3 knee = facing * new Vector3((i == 0 ? -0.3f : 0.3f) * Moves.CrouchAmount, 0f, 1f);
                BendLeg(leg, ankles[i], knee);
                leg.Foot.rotation = feet[i];
                // Etek arkaya, yere serilir
                coatThighs[i].rotation =
                    facing * Quaternion.AngleAxis(CoatSpread * Moves.CrouchAmount, Vector3.right) * coatRotations[i];
                leg.Sources[0].rotation = leg.Thigh.rotation;
                leg.Sources[1].rotation = leg.Calf.rotation;
                leg.Sources[2].rotation = leg.Foot.rotation;
            }
        }
        private const float CoatSpread = 50f;

        // Havada ve yerdeyken bacaklar tahta gibi uzanmaz: ileri atlarken geriye bükülür, geriye düşerken bir diz
        // kalkar, yana atlarken makaslanır. Kalkarken ikisi de gövdenin altına toplanır.
        private void FoldLegs()
        {
            float amount = Moves.Prone;
            float gather = Moves.Gather;
            if (amount <= 0f)
                return;
            Quaternion facing = body.rotation;
            float along = Vector3.Dot(Moves.LeapDirection, transform.forward);
            float side = Vector3.Dot(Moves.LeapDirection, transform.right);
            float front = Mathf.Max(0f, along);
            float back = Mathf.Max(0f, -along);
            for (int i = 0; i < 2; i++)
            {
                Leg leg = legs[i];
                float length = Vector3.Distance(leg.Thigh.position, leg.Calf.position) + Vector3.Distance(leg.Calf.position, leg.Foot.position);
                float outward = i == 0 ? -1f : 1f;
                bool isBent = i == (side > 0.3f ? 0 : 1);
                // Kalçadan bileğe, bacak boyuna oranla
                Vector3 fold =
                    front * (isBent ? new Vector3(outward * 0.14f, -0.8f, -0.36f) : new Vector3(outward * 0.1f, -0.93f, -0.16f))
                    + back * (isBent ? new Vector3(outward * 0.1f, -0.7f, 0.06f) : new Vector3(outward * 0.16f, -0.95f, 0.06f))
                    + Mathf.Abs(side) * (isBent ? new Vector3(0f, -0.66f, 0.1f) : new Vector3(0f, -0.92f, -0.22f));
                fold /= Mathf.Max(0.01f, front + back + Mathf.Abs(side));
                fold = Vector3.Lerp(fold, new Vector3(outward * 0.1f, -0.6f, 0.08f), gather);
                Vector3 ankle = Vector3.Lerp(leg.Foot.position, leg.Thigh.position + facing * fold * length, Mathf.Max(amount, gather));
                BendLeg(leg, ankle, facing * new Vector3(outward * 0.25f, 0f, 1f));
                leg.Sources[0].rotation = leg.Thigh.rotation;
                leg.Sources[1].rotation = leg.Calf.rotation;
                leg.Sources[2].rotation = leg.Foot.rotation;
            }
        }

        // Atlarken gövde boynun çevresinde atlanan yöne yatar. Boyun göze hep ayaktaki kadar yakındır, yoksa gövde
        // kameradan kopmuş görünür. Yerdeyken boylu boyunca uzanır; geriye atlayınca bacaklar önde kalır.
        private void TipBody()
        {
            float prone = Moves.Prone;
            if (prone <= 0f)
                return;
            float height = eyeHeight + Moves.EyeShift.y;
            float angle = Mathf.Lerp(
                Mathf.Acos(Mathf.Clamp01(height / (eyeHeight - 0.35f * Moves.Gather))) * Mathf.Rad2Deg,
                LyingAngle,
                prone * prone * (1f - 0.5f * Moves.Gather));
            Quaternion turn = Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.up, Moves.LeapDirection));
            Vector3 neck = bodyNeck.position;
            Vector3 lowered = neck + Vector3.down * (eyeHeight - height);
            foreach (Transform tipped in new[] { body, Skeleton })
                tipped.SetPositionAndRotation(lowered + turn * (tipped.position - neck), turn * tipped.rotation);

            // Ayak yere girmez, diz bükülür
            float floor = transform.position.y + LyingAnkle;
            foreach (Leg leg in legs)
            {
                Vector3 ankle = leg.Foot.position;
                if (ankle.y >= floor)
                    continue;
                ankle.y = floor;
                BendLeg(leg, ankle, leg.Calf.position - (leg.Thigh.position + leg.Foot.position) * 0.5f + body.forward * 0.02f);
                leg.Sources[0].rotation = leg.Thigh.rotation;
                leg.Sources[1].rotation = leg.Calf.rotation;
                leg.Sources[2].rotation = leg.Foot.rotation;
            }
        }

        private const float LyingAngle = 87f;
        private const float LyingAnkle = 0.08f;

        // Sağ bacağı tekmeye, gövdeyi geriye koyar; sol ayak bastığı yerde kalır. Aynı karede yeniden çağrılabilir.
        public void PlaceKick()
        {
            float weight = Kick.Weight;
            KickPose kickPose = Kick.Pose;
            Quaternion facing = body.rotation;

            bodyHip.localPosition = hipBeforeKick;
            for (int i = 0; i < 2; i++)
            {
                legs[i].Thigh.localRotation = legsBeforeKick[i * 3];
                legs[i].Calf.localRotation = legsBeforeKick[i * 3 + 1];
                legs[i].Foot.localRotation = legsBeforeKick[i * 3 + 2];
            }

            Leg support = legs[0];
            Leg leg = legs[1];
            Vector3 supportAnkle = support.Foot.position;
            Quaternion supportRotation = support.Foot.rotation;
            Vector3 ankle = Vector3.Lerp(leg.Foot.position, KickOrigin + facing * kickPose.Ankle, weight);
            Quaternion foot = Quaternion.Slerp(
                leg.Foot.rotation,
                facing * Quaternion.LookRotation(kickPose.Toes, -kickPose.Sole) * leg.FootRest,
                weight
            );

            bodyHip.position += facing * kickPose.Hips * weight;
            bodyWaist.rotation =
                facing * Quaternion.AngleAxis(-kickPose.Lean * weight, Vector3.right) * waistRotation;
            BendLeg(support, supportAnkle, body.forward);
            support.Foot.rotation = supportRotation;
            BendLeg(leg, ankle, facing * kickPose.Knee);
            leg.Foot.rotation = foot;

            // Kalkan ayak yere yeniden basınca eski yerini aramasın
            leg.IsPlanted = false;
            leg.Offset = Vector3.zero;
            leg.Yaw = 0f;

            foreach (Leg shown in legs)
            {
                shown.Sources[0].rotation = shown.Thigh.rotation;
                shown.Sources[1].rotation = shown.Calf.rotation;
                shown.Sources[2].rotation = shown.Foot.rotation;
            }
        }

        private void PlantFoot(Leg leg, float deltaTime)
        {
            const float maxSlide = 0.16f;
            const float maxTurn = 40f;

            Vector3 toe = leg.Toe.position;
            float height = toe.y - transform.position.y - toeRestHeight;
            bool isTouching = player.Grounded && height < (leg.IsPlanted ? 0.045f : 0.025f);
            float yaw = body.eulerAngles.y;

            if (leg.IsPlanted)
            {
                Vector3 slide = leg.PlantPoint - toe;
                slide.y = 0f;
                float turn = Mathf.DeltaAngle(yaw, leg.PlantYaw);
                leg.IsPlanted =
                    isTouching && slide.magnitude < maxSlide && Mathf.Abs(turn) < maxTurn;
            }
            else if (
                isTouching
                && new Vector2(leg.Offset.x, leg.Offset.z).magnitude < 0.03f
                && Mathf.Abs(leg.Yaw) < 6f
            )
            {
                leg.IsPlanted = true;
                leg.PlantPoint = toe + leg.Offset;
                leg.PlantPoint.y = GroundHeight(leg.PlantPoint) + toeRestHeight;
                leg.PlantYaw = yaw + leg.Yaw;
            }

            float lift = 0f;
            if (leg.IsPlanted)
            {
                Vector3 target = leg.PlantPoint - toe;
                target.y = Mathf.Lerp(leg.Offset.y, target.y, 1f - Mathf.Exp(-18f * deltaTime));
                leg.Offset = target;
                leg.Yaw = Mathf.DeltaAngle(yaw, leg.PlantYaw);
            }
            else
            {
                float fade = Mathf.Exp(-11f * deltaTime);
                leg.Offset *= fade;
                leg.Yaw *= fade;

                // Dururken dönünce ayak yerde sürünmez, küçük bir adım atar.
                if (isTouching)
                    lift =
                        0.35f * new Vector2(leg.Offset.x, leg.Offset.z).magnitude
                        + 0.0012f * Mathf.Abs(leg.Yaw);
            }

            Quaternion rotation = Quaternion.AngleAxis(leg.Yaw, Vector3.up);
            Vector3 ankle =
                toe + leg.Offset + Vector3.up * lift + rotation * (leg.Foot.position - toe);
            Quaternion footRotation = rotation * leg.Foot.rotation;
            // Diz animasyondaki yönde bükülür; bacak dümdüzse öne.
            BendLeg(leg, ankle, leg.Calf.position - leg.Thigh.position + body.forward * 0.02f);
            leg.Foot.rotation = footRotation;
        }

        private float GroundHeight(Vector3 point)
        {
            const float range = 0.3f;
            float ground = transform.position.y;
            bool isFound = Physics.Raycast(
                new Vector3(point.x, ground + range, point.z),
                Vector3.down,
                out RaycastHit hit,
                range * 2f,
                player.GroundLayers,
                QueryTriggerInteraction.Ignore
            );
            return isFound ? ground + range - hit.distance : ground;
        }

        private void BendLeg(Leg leg, Vector3 ankle, Vector3 kneeDirection)
        {
            Vector3 hip = leg.Thigh.position;
            Vector3 knee = leg.Calf.position;
            float upper = Vector3.Distance(hip, knee);
            float lower = Vector3.Distance(knee, leg.Foot.position);

            Vector3 direction = (ankle - hip).normalized;
            float distance = Mathf.Min(Vector3.Distance(hip, ankle), (upper + lower) * 0.999f);

            Vector3 bend = Vector3.ProjectOnPlane(kneeDirection, direction).normalized;
            float cos = Mathf.Clamp(
                (upper * upper + distance * distance - lower * lower) / (2f * upper * distance),
                -1f,
                1f
            );
            Vector3 newKnee =
                hip + direction * (upper * cos) + bend * (upper * Mathf.Sqrt(1f - cos * cos));

            leg.Thigh.rotation =
                Quaternion.FromToRotation(knee - hip, newKnee - hip) * leg.Thigh.rotation;
            leg.Calf.rotation =
                Quaternion.FromToRotation(
                    leg.Foot.position - leg.Calf.position,
                    hip + direction * distance - leg.Calf.position
                ) * leg.Calf.rotation;
        }

        // Adımların yüksekliğini ve kolların salınımını animasyondaki ayaklardan okur.
        private void UpdateSteps(float deltaTime)
        {
            Vector3 hip = transform.InverseTransformPoint(sourceHip.position);
            Vector3 left = transform.InverseTransformPoint(leftToe.position);
            Vector3 right = transform.InverseTransformPoint(rightToe.position);
            float stepHeight = hip.y - Mathf.Min(left.y, right.y);

            if (stepHeightAverage == 0f)
            {
                hipAverage = hip;
                stepHeightAverage = stepHeight;
            }
            hipAverage = Vector3.Lerp(hipAverage, hip, 1f - Mathf.Exp(-3f * deltaTime));
            stepHeightAverage = Approach(stepHeightAverage, stepHeight, 2f, deltaTime);

            float speed = Mathf.Clamp01(HorizontalSpeed / player.MoveSpeed);

            // Animasyon kalçayı sabit yükseklikte tutuyor; gövde, basan ayak yere değecek kadar iner.
            bodyDrop = Approach(
                bodyDrop,
                player.Grounded
                    ? Mathf.Clamp(toeRestHeight - Mathf.Min(left.y, right.y), -0.12f, 0.08f)
                    : 0f,
                20f,
                deltaTime
            );

            // Kalça, basan ayağın üzerinde yükselir ve o ayağa doğru kayar.
            var target = new Vector2(
                Mathf.Clamp((left.y - right.y) / 0.12f, -1f, 1f) * 0.014f,
                Mathf.Clamp((stepHeight - stepHeightAverage) * 0.6f, -0.05f, 0.05f)
            );
            bob = Vector2.Lerp(bob, target * speed, 1f - Mathf.Exp(-14f * deltaTime));
            handBob = Vector2.Lerp(handBob, bob, 1f - Mathf.Exp(-9f * deltaTime));

            armSwing = Approach(
                armSwing,
                Mathf.Clamp((left.z - right.z) / 0.7f, -1f, 1f) * speed,
                14f,
                deltaTime
            );

            float sideways = transform.InverseTransformDirection(characterController.velocity).x;
            strafeRoll = Approach(
                strafeRoll,
                -Mathf.Clamp(sideways / player.SprintSpeed, -1f, 1f) * 1.5f,
                6f,
                deltaTime
            );
        }

        private float HorizontalSpeed =>
            new Vector2(characterController.velocity.x, characterController.velocity.z).magnitude;

        private void PlaceCamera()
        {
            float amount = HeadBob * Mathf.Lerp(1f, 0.25f, aimBlend);
            CameraRoot.localPosition = new Vector3(
                bob.x * amount,
                eyeHeight + bob.y * amount,
                CameraForward
            ) + StoopOffset * StoopShare + Moves.EyeShift + Flinch.Offset
                // Öfkeliyken baş öne uzanır, omuzların arasına gömülür
                + new Vector3(0f, -0.04f, 0.045f) * Melee.Fury;
            if (Floored > 0f)
            {
                float down = Mathf.SmoothStep(0f, 1f, Floored);
                Vector3 eye = CameraRoot.localPosition;
                CameraRoot.localPosition = new Vector3(eye.x, Mathf.Lerp(eye.y, FlooredEye, down), eye.z + FlooredBack * down);
            }
            // Yatarken kendi gövdesi dik dururdu, kameranın içinden geçerdi
            bool showsBody = Floored < 0.25f;
            if (body.gameObject.activeSelf != showsBody)
                body.gameObject.SetActive(showsBody);
            viewRotation =
                CameraRoot.rotation
                * Quaternion.Euler(0f, 0f, (strafeRoll - bob.x * 25f) * amount + Moves.ViewRoll)
                * Quaternion.Euler(handling != null ? handling.CameraAngles : Vector3.zero)
                * Quaternion.Euler(leftHandling != null ? leftHandling.CameraAngles : Vector3.zero)
                * Quaternion.Euler(Melee.CameraAngles + Melee.FurySway * (1f - 0.8f * aimBlend) + Flinch.Angles + Vector3.right * (Kick.Pose.LookDown * Kick.Weight + LookDown));
        }

        #endregion

        private void OnGunEquipped(GunScriptableObject equippedGun)
        {
            gun = equippedGun;
            bolt = gun.Bolt;
            lastShotCount = gun.ShotCount;
            equipTime = 0f;
            kick = 0f;
            throwTime = -1f;

            pose = Array.Find(Poses, p => p.Type == gun.Type) ?? Poses[0];

            foreach (Renderer gunRenderer in gun.Model.GetComponentsInChildren<Renderer>(true))
                gunRenderer.shadowCastingMode = ShadowCastingMode.Off;

            // GunScriptableObject her karede silahı bu dönüşe geri çeker; artık yerini tutucu belirliyor.
            gun.SpawnPosition = Vector3.zero;
            gun.SpawnRotation = Vector3.zero;
            gun.Model.transform.localPosition = Vector3.zero;
            gun.Model.transform.localRotation = Quaternion.identity;
            handling = new GunHandling(gun, characterController);
            EquipLeft(gunSelector.IsDual ? gunSelector.LeftGun : null);
            restingIndex = BendFinger(handFingers[1], 3, handling.RightGrip.RestingIndex, 0);
            inHand = 0f;
            GunInHand = false;
            BuildHands();

            ResetHands();
            if (bolt != null)
            {
                // Kurma kolunu ve fişekleri tutan yarı açık parmaklar
                CurlFingers("R", 50f, 60f, 45f, 55f, 0f, 0f);
                WrapThumb("R", 15f, 35f, 20f);
                // Kurma kolunu ve fişeği tutan el ne düz açık ne sıkıdır
                Quaternion[] straight = LocalRotations(handFingers[1]);
                Quaternion[] closed = FingersOf(handling.RightGrip, 1);
                workingFingers = new Quaternion[straight.Length];
                for (int i = 0; i < straight.Length; i++)
                    workingFingers[i] = Quaternion.Slerp(straight[i], closed[i], 0.4f);
            }
            gunBody = PlaceShoulders();
            PlaceGun();
            ReadGunEnds();
            FindSights();
        }

        public bool IsReloadingGun => IsHandReloading(true) || IsHandReloading(false);

        // Şarjör değiştirmeyi başlatır, yaklaşık süresini döndürür
        public float BeginReload() => leftHandling != null ? BeginDualReload() : handling.BeginReload();

        // Fişek fişek dolan silahta ateş tuşu dolumu keser
        public void StopReloading() => handling?.StopEarly();

        #region Silah fırlatma

        // Kabzanın normal yerine göre kayması (metre) ve silahın dönüşü (derece); + x açısı namluyu indirir.
        // Silah omuza çekilir, kol öne savrulur; elden çıktıktan sonra boş el aşağı, görüşün dışına iner.
        private static readonly (float Time, Vector3 Offset, Vector3 Angles)[] ThrowKeys =
        {
            (0f, Vector3.zero, Vector3.zero),
            (0.17f, new Vector3(0.05f, 0.1f, -0.13f), new Vector3(-58f, 8f, -12f)),
            (0.23f, new Vector3(0.055f, 0.115f, -0.14f), new Vector3(-64f, 8f, -12f)),
            (0.32f, new Vector3(-0.03f, 0.13f, 0.15f), new Vector3(6f, -4f, 4f)),
            (0.4f, new Vector3(-0.07f, 0.02f, 0.19f), new Vector3(42f, -10f, 12f)),
            (0.58f, new Vector3(-0.1f, -0.38f, 0.02f), new Vector3(60f, -14f, 16f)),
        };
        private const float ThrowRelease = 0.32f;

        // released: silahın elden çıktığı an, silah o karedeki yerindeyken. ended: kol indi.
        public void BeginThrow(Action released, Action ended)
        {
            throwReleased = released;
            throwEnded = ended;
            throwTime = 0f;
            isThrown = false;
            handling.Abort();
            leftHandling?.Abort();
            handling.Nudge(new Vector3(-1.2f, 0.8f, 0.6f));
        }

        private void UpdateThrow(float deltaTime)
        {
            float before = throwTime;
            throwTime += deltaTime;
            // Düşük kare hızında elden çıkma anı atlanmasın
            if (!isThrown && before < ThrowRelease)
                throwTime = Mathf.Min(throwTime, ThrowRelease);
        }

        private void FinishThrowStep()
        {
            if (!isThrown && throwTime >= ThrowRelease)
            {
                isThrown = true;
                handling.Nudge(new Vector3(3.2f, -1f, -0.8f));
                throwReleased?.Invoke();
            }
            else if (throwTime >= ThrowKeys[ThrowKeys.Length - 1].Time)
            {
                throwTime = -1f;
                throwEnded?.Invoke();
            }
        }

        private void SampleThrow(out Vector3 offset, out Vector3 angles)
        {
            int next = 1;
            while (next < ThrowKeys.Length - 1 && throwTime > ThrowKeys[next].Time)
                next++;
            var (from, fromOffset, fromAngles) = ThrowKeys[next - 1];
            var (to, toOffset, toAngles) = ThrowKeys[next];
            float t = Mathf.Clamp01((throwTime - from) / (to - from));
            // Geriye yumuşak çekilir, öne hızlanarak çıkar, elden çıkınca savrulmaya devam eder
            t = to < ThrowRelease ? Mathf.SmoothStep(0f, 1f, t) : to > ThrowRelease ? t : t * t;
            offset = Vector3.Lerp(fromOffset, toOffset, t);
            angles = Vector3.Lerp(fromAngles, toAngles, t);
        }

        #endregion

        private void OnGunHolstered()
        {
            gun = null;
            bolt = null;
            handling = null;
            EquipLeft(null);
            frontSight = null;
            equipTime = 0f;
            kick = 0f;
            throwTime = -1f;
            pose = UnarmedPose;
            Melee.Clear();

            BuildHands();
            PlaceShoulders();
        }

        private void BuildHands()
        {
            if (fingerJoints != null)
                return;
            // Gevşek parmaklar ile yumruk bir kez hesaplanır, sonra aralarında geçilir
            ResetHands();
            fingerJoints = FindFingers("R", "L");
            Vector3[] fist = MeleeSettings.Current != null ? MeleeSettings.Current.Fist : null;
            if (HasFingers(fist))
            {
                SetFingers("R", fist);
                SetFingers("L", Array.ConvertAll(fist, a => new Vector3(a.x, -a.y, -a.z)));
            }
            fistHand = LocalRotations(fingerJoints);

            ResetHands();
            CurlFingers("R", 36f, 48f, 32f, 42f, 0f, 0f);
            CurlFingers("L", 36f, 48f, 32f, 42f, 0f, 0f);
            WrapThumb("R", 6f, 24f, 18f);
            WrapThumb("L", 6f, 24f, 18f);
            looseHand = LocalRotations(fingerJoints);

            ResetHands();
            CurlFingers("R", 4f, 10f, 0f, 8f, 0f, 0f);
            CurlFingers("L", 4f, 10f, 0f, 8f, 0f, 0f);
            WrapThumb("R", -8f, 12f, 8f);
            WrapThumb("L", -8f, 12f, 8f);
            openHand = LocalRotations(fingerJoints);
        }

        // PlaceGun'dan hemen sonra çağrılmalı: kopya sıfır noktasındayken dünya uzayı = kamera uzayı.
        private void FindSights()
        {
            // İki tabancayla göz gezden bakmaz
            if (leftGun != null)
            {
                frontSight = null;
                aimPosition = Vector3.zero;
                aimRotation = Quaternion.identity;
                return;
            }

            Transform rearSight = gun.Model.transform.Find(RearSightName);
            frontSight = gun.Model.transform.Find(FrontSightName);
            aimPosition = Vector3.zero;
            aimRotation = Quaternion.identity;

            if (rearSight == null || frontSight == null)
            {
                frontSight = null;
                Debug.LogWarning(
                    $"{gun.Name}: {RearSightName} / {FrontSightName} yok, nişan silaha göre hizalanamıyor."
                );
                return;
            }

            // Gez ile arpacığı kameranın tam ortasındaki çizgiye getir.
            aimRotation = Quaternion.Inverse(
                Quaternion.LookRotation(frontSight.position - rearSight.position, Vector3.up)
            );
            aimPosition = new Vector3(0f, 0f, pose.EyeRelief) - aimRotation * rearSight.position;
        }

        #region Ellerin silaha yerleştirilmesi

        // Hesap kamera uzayında yapılıyor: kopya sıfır noktasındayken dünya uzayı = kamera uzayı.
        private void ResetHands()
        {
            viewModel.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (KeyValuePair<Transform, Quaternion> rest in restRotations)
                rest.Key.localRotation = rest.Value;
            armRoot.localPosition = armRootPosition;
        }

        // Kolların bağlı olduğu gövdeyi, gözü kameraya gelecek şekilde yerleştirir.
        private Quaternion PlaceShoulders()
        {
            return PlaceShoulders(pose.BodyYaw, pose.BodyOffset);
        }

        private Quaternion PlaceShoulders(float yaw, Vector3 offset)
        {
            return PlaceShoulders(Quaternion.Euler(0f, yaw, 0f), offset);
        }

        private Quaternion PlaceShoulders(Quaternion bodyRotation, Vector3 offset)
        {
            armRoot.localRotation = bodyRotation * armRootRotation;
            armRoot.localPosition = offset + bodyRotation * (armRootPosition - EyePoint);
            return bodyRotation;
        }

        // Silahsızken iki kol da her karede adımlara göre salınır; dövüşte gard ve vuruş duruşuna geçer.
        private void PlaceEmptyHands()
        {
            viewModel.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            tension = Mathf.MoveTowards(tension, Mathf.SmoothStep(0f, 1f, Melee.Weight), 9f * Time.deltaTime);
            Melee.SettleBody(Time.deltaTime);
            // Bakış aşağı inince sarkan kollar kamerayla dönmez, gövdeyle kalır
            toBody = Quaternion.Inverse(viewRotation) * transform.rotation;
            // Omuzlar kalçanın tersine döner: öne giden kolun omzu da öne gelir
            float swingYaw = -armSwing * Mathf.Lerp(5f, 11f, sprintBlend);
            Quaternion bodyRotation = PlaceShoulders(
                Quaternion.Slerp(toBody * Quaternion.Euler(0f, swingYaw, 0f), Quaternion.Euler(0f, pose.BodyYaw + Melee.BodyYaw, 0f), tension),
                Vector3.Lerp(toBody * Vector3.Lerp(WalkShoulders, RunShoulders, sprintBlend), pose.BodyOffset + Melee.BodyPush, tension)
            );
            PlaceEmptyHand("R", rightArm, Vector3.right, armSwing, bodyRotation);
            PlaceEmptyHand("L", leftArm, Vector3.left, -armSwing, bodyRotation);
            // Koşarken eller yarı kapanır
            float fist = Mathf.Max(Melee.Fist, 0.6f * sprintBlend * (1f - Melee.Weight));
            for (int i = 0; i < fingerJoints.Length; i++)
                fingerJoints[i].localRotation = Quaternion.Slerp(
                    Quaternion.Slerp(looseHand[i], fistHand[i], fist * (1f - (i < fingerJoints.Length / 2 ? Melee.RightOpen : Melee.LeftOpen))), openHand[i], Melee.Palm);
        }

        // Omuzdan sarkan kol: üst kol ve dirsek açılarından bileğin yeri çıkar. Sağ ele göre, kamera uzayı.
        private HandPose HangingArm(string side, float swing, Vector3 mirror)
        {
            Vector3 shoulder = bones[Prefix + side + "_Upperarm"].position;
            Vector3 elbow = bones[Prefix + side + "_Forearm"].position;
            float upperLength = Vector3.Distance(shoulder, elbow);
            float lowerLength = Vector3.Distance(elbow, bones[Prefix + side + "_Hand"].position);

            float ahead = Mathf.Max(0f, swing);
            float breath = Mathf.Sin(Time.time * 1.7f);
            // Yürürken dirsek yalnızca öne gelirken bükülür, koşarken hep dik açıya yakındır
            float shoulderAngle = Mathf.Lerp(5f + 30f * swing + breath * 0.7f, -6f + 44f * swing, sprintBlend);
            float elbowAngle = Mathf.Lerp(17f + 47f * ahead * ahead + breath, 92f + 14f * swing, sprintBlend);
            // El, kolun biraz arkasından gelir
            float handAngle = shoulderAngle + elbowAngle + Mathf.Lerp(6f - 9f * swing, 4f, sprintBlend);

            // Koşarken eller öne geldikçe göğsün ortasına yaklaşır
            float inward = Mathf.Lerp(0.04f, 0.16f + 0.22f * ahead, sprintBlend);
            Vector3 upper = Along(shoulderAngle, Mathf.Lerp(0.13f, 0.2f, sprintBlend));
            Vector3 lower = Along(shoulderAngle + elbowAngle, -inward);
            Vector3 hand = Along(handAngle, -inward - 0.05f);

            return new HandPose
            {
                Wrist = Vector3.Scale(shoulder, mirror)
                    + ToBody(upper * upperLength + lower * lowerLength - hand * FirstPersonArms.WristShift, mirror),
                Fingers = ToBody(hand, mirror),
                // Avuç uyluğa ve arkaya, el öne geldikçe ve koşarken yere bakar
                Palm = ToBody(Vector3.Lerp(new Vector3(-0.65f, -0.4f - 0.25f * ahead, -0.7f + 0.45f * ahead), new Vector3(-0.75f, -0.75f, -0.1f), sprintBlend), mirror),
                Elbow = ToBody(new Vector3(0.35f, -0.25f, -1f), mirror),
            };
        }

        // Aşağıdan öne doğru açı (derece) ve dışa açıklık
        private static Vector3 Along(float angle, float outward)
        {
            float radians = angle * Mathf.Deg2Rad;
            return new Vector3(outward, -Mathf.Cos(radians), Mathf.Sin(radians)).normalized;
        }

        private Vector3 ToBody(Vector3 direction, Vector3 mirror)
        {
            return Vector3.Scale(toBody * Vector3.Scale(direction, mirror), mirror);
        }

        // swing: 1 kol önde, -1 arkada (karşı ayakla birlikte)
        private void PlaceEmptyHand(
            string side,
            Transform[] arm,
            Vector3 outward,
            float swing,
            Quaternion bodyRotation
        )
        {
            foreach (Transform bone in arm)
                bone.localRotation = restRotations[bone];

            Vector3 mirror = new Vector3(outward.x, 1f, 1f);
            HandPose hand = Melee.Show(side == "R", HangingArm(side, Mathf.Clamp(swing, -1f, 1f), mirror));
            Quaternion handRotation =
                Quaternion.LookRotation(
                    Vector3.Scale(hand.Fingers, mirror),
                    Vector3.Scale(hand.Palm, mirror)
                )
                * Quaternion.Inverse(Quaternion.LookRotation(bodyRotation * outward, Vector3.down))
                * bones[Prefix + side + "_Hand"].rotation;

            BendArm(
                side,
                Vector3.Scale(hand.Wrist + hand.Fingers.normalized * FirstPersonArms.WristShift, mirror)
                    + heft * (Melee.IsStriking ? 0.35f : 1f),
                handRotation,
                Vector3.Scale(hand.Elbow, mirror),
                bodyRotation
            );
        }

        // Silahı kamera uzayındaki yerine, elleri de üstündeki tutuşlara koyar. Silah oynadıkça kollar izler.
        private void PlaceGun()
        {
            viewModel.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (leftGun != null)
            {
                PlaceDual();
                return;
            }
            handling.Pose(handling.RightGrip.Position);

            Placement place = new Placement(pose.HipPosition, Quaternion.identity) * handling.Gun;
            bool isThrowing = throwTime >= 0f;
            if (isThrowing)
            {
                SampleThrow(out Vector3 offset, out Vector3 angles);
                place = new Placement(pose.HipPosition, Quaternion.identity)
                    * Placement.Around(handling.RightGrip.Position, offset, angles);
            }
            gunHolder.localPosition = place.Position;
            gunHolder.localRotation = place.Rotation * GunRig.ModelFacing;

            HandGrip right = handling.RightGrip;
            Placement rightHand = place * new Placement(right.Position, right.Rotation);
            Placement leftHand = new Placement(pose.HipPosition, Quaternion.identity) * handling.LeftWrist;
            if (isThrowing)
            {
                // Sol el silahı bırakıp aşağı çekilir
                float leave = Mathf.SmoothStep(0f, 1f, throwTime / 0.2f);
                leftHand.Position += new Vector3(-0.06f, -0.3f, -0.1f) * leave;
            }
            Quaternion rightRotation = rightHand.Rotation * handRests[1];
            Vector3 rightWrist = rightHand.Position;

            float weight = bolt != null && !isThrowing ? bolt.HandWeight : 0f;
            if (weight > 0f)
            {
                bolt.GetWrist(out Vector3 wrist, out Quaternion wristRotation);
                wrist += wristRotation * Quaternion.Inverse(handRests[1]) * Vector3.right * FirstPersonArms.WristShift;
                rightWrist = Vector3.Lerp(rightWrist, wrist, weight);
                rightRotation = Quaternion.Slerp(rightRotation, wristRotation, weight);
            }

            PlaceArm("R", rightArm, rightWrist, rightRotation, RightElbowHint);
            PlaceArm("L", leftArm, leftHand.Position, leftHand.Rotation * handRests[0], LeftElbowHint);
            PlaceFingers();
            NoteGunHands(rightHand, leftHand);
        }

        private void PlaceArm(string side, Transform[] arm, Vector3 wrist, Quaternion rotation, Vector3 elbowHint)
        {
            foreach (Transform bone in arm)
                bone.localRotation = restRotations[bone];
            BendArm(side, wrist, rotation, elbowHint, gunBody);
        }

        private void PlaceFingers()
        {
            Quaternion[] from = FingersOf(handling.LeftFrom, 0);
            Quaternion[] to = FingersOf(handling.LeftTo, 0);
            for (int i = 0; i < from.Length; i++)
                handFingers[0][i].localRotation = Quaternion.Slerp(from[i], to[i], handling.LeftBlend);

            HandGrip grip = handling.RightGrip;
            Quaternion[] fingers = FingersOf(grip, 1);
            float open = bolt != null && throwTime < 0f ? bolt.FingerWeight : 0f;
            // Silah elden çıkarken parmaklar açılır
            float release = Mathf.InverseLerp(ThrowRelease - 0.03f, ThrowRelease + 0.05f, throwTime) * 0.75f;
            for (int i = 0; i < fingers.Length; i++)
            {
                Quaternion rotation = fingers[i];
                int joint = i - 3;
                if (joint >= 0 && joint < 3)
                    rotation = Quaternion.Slerp(restingIndex[joint], rotation, triggerBlend);
                if (open > 0f)
                    rotation = Quaternion.Slerp(rotation, workingFingers[i], open);
                if (release > 0f)
                    rotation = Quaternion.Slerp(rotation, restRotations[handFingers[1][i]], release);
                handFingers[1][i].localRotation = rotation;
            }
        }

        // Tutuştaki parmakların kemiklere göre dönüşü; her tutuş bir kez hesaplanır
        private Quaternion[] FingersOf(HandGrip grip, int hand)
        {
            if (gripFingers.TryGetValue(grip, out Quaternion[] rotations))
                return rotations;
            rotations = new Quaternion[grip.Fingers.Length];
            for (int first = 0; first < rotations.Length; first += 3)
                BendFinger(handFingers[hand], first, grip.Fingers, first).CopyTo(rotations, first);
            gripFingers[grip] = rotations;
            return rotations;
        }

        // Açılar T-poz eksenlerinde yazılıdır; üst boğum dönünce alttakiler de onunla taşınır.
        private Quaternion[] BendFinger(Transform[] joints, int first, Vector3[] angles, int firstAngle)
        {
            var rotations = new Quaternion[3];
            Quaternion turned = Quaternion.identity;
            for (int i = 0; i < 3; i++)
            {
                Transform joint = joints[first + i];
                Quaternion parent = turned * fingerParents[joint];
                Quaternion bend = Quaternion.Euler(angles[firstAngle + i]);
                rotations[i] = Quaternion.Inverse(parent) * bend * parent * restRotations[joint];
                turned = bend * turned;
            }
            return rotations;
        }

        private Transform[] FindBones(string side, params string[] names)
        {
            return Array.ConvertAll(names, name => bones[Prefix + side + "_" + name]);
        }

        private static Quaternion[] LocalRotations(Transform[] transforms)
        {
            return Array.ConvertAll(transforms, bone => bone.localRotation);
        }

        private static readonly string[] FingerNames = { "Thumb", "Index", "Mid", "Ring", "Pinky" };

        private Transform[] FindFingers(params string[] sides)
        {
            var joints = new List<Transform>();
            foreach (string side in sides)
                foreach (string finger in FingerNames)
                    for (int i = 1; i <= 3; i++)
                        joints.Add(bones[$"{Prefix}{side}_{finger}{i}"]);
            return joints.ToArray();
        }

        private static bool HasFingers(Vector3[] angles)
        {
            return angles != null && angles.Length == FingerNames.Length * 3;
        }

        private void SetFingers(string side, Vector3[] angles)
        {
            for (int i = 0; i < angles.Length; i++)
            {
                Transform joint = bones[$"{Prefix}{side}_{FingerNames[i / 3]}{i % 3 + 1}"];
                joint.rotation = Quaternion.Euler(angles[i]) * joint.rotation;
            }
        }

        // Başparmağı avuca doğru sarar (el T-pozdayken, avuç aşağı bakarken).
        private void WrapThumb(string side, float inward, float down, float tip)
        {
            Turn(side + "_Thumb1", Vector3.up, side == "R" ? inward : -inward);
            Turn(side + "_Thumb1", Vector3.right, down);
            Turn(side + "_Thumb2", Vector3.right, tip);
        }

        private void CurlFingers(
            string side,
            float first,
            float second,
            float indexFirst,
            float indexSecond,
            float thumbFirst,
            float thumbSecond
        )
        {
            float sign = side == "R" ? -1f : 1f;
            foreach (string finger in new[] { "Index", "Mid", "Ring", "Pinky" })
            {
                bool isIndex = finger == "Index";
                Turn($"{side}_{finger}1", Vector3.forward, sign * (isIndex ? indexFirst : first));
                Turn($"{side}_{finger}2", Vector3.forward, sign * (isIndex ? indexSecond : second));
            }
            Turn($"{side}_Thumb1", Vector3.forward, thumbFirst);
            Turn($"{side}_Thumb2", Vector3.forward, thumbSecond);
        }

        private void Turn(string bone, Vector3 axis, float angle)
        {
            Transform target = bones[Prefix + bone];
            target.rotation = Quaternion.AngleAxis(angle, axis) * target.rotation;
        }

        // Dirsek yeni yönüne bir anda dönmez. Kol dümdüzken yön bir karede tersine dönebiliyor, ön kol da
        // onunla fırıl fırıl dönüyordu. Aynı karede yeniden çağrılınca (yumruk yüzeyde durunca) ikinci kez ilerlemez.
        private Vector3 FollowElbow(int arm, Vector3 target, Vector3 direction)
        {
            if (elbowTime[arm] != Time.time)
            {
                elbowTime[arm] = Time.time;
                elbowFrom[arm] = elbowBend[arm];
                armFrom[arm] = armWay[arm];
            }
            // Kol yön değiştirince dirsek de onunla birlikte taşınır
            Vector3 from = Vector3.ProjectOnPlane(
                Quaternion.FromToRotation(armFrom[arm], direction) * elbowFrom[arm], direction).normalized;
            if (from.sqrMagnitude > 0.5f)
            {
                float turn = Vector3.SignedAngle(from, target, direction) * (1f - Mathf.Exp(-20f * Time.deltaTime));
                float most = 900f * Time.deltaTime;
                target = Quaternion.AngleAxis(Mathf.Clamp(turn, -most, most), direction) * from;
            }
            elbowBend[arm] = target;
            armWay[arm] = direction;
            return target;
        }

        // easy'ye kadar olduğu gibi, ondan sonra yavaşlayarak limit'e yaklaşır
        private static float SoftLimit(float angle, float easy, float limit)
        {
            float size = Mathf.Abs(angle);
            if (size <= easy)
                return angle;
            float room = limit - easy;
            return (limit - room * Mathf.Exp(-(size - easy) / room)) * (angle < 0f ? -1f : 1f);
        }

        // İki kemikli kol çözümü: omuz sabit, bilek istenen yere, dirsek ipucu yönüne.
        private void BendArm(
            string side,
            Vector3 wrist,
            Quaternion handRotation,
            Vector3 elbowHint,
            Quaternion bodyRotation
        )
        {
            Transform upperArm = bones[Prefix + side + "_Upperarm"];
            Transform forearm = bones[Prefix + side + "_Forearm"];
            Transform hand = bones[Prefix + side + "_Hand"];

            Quaternion upperArmRest = upperArm.rotation;
            Quaternion forearmRest = forearm.rotation;
            Quaternion handRest = hand.rotation;

            Vector3 shoulder = upperArm.position;
            float upperLength = Vector3.Distance(shoulder, forearm.position);
            float lowerLength = Vector3.Distance(forearm.position, hand.position);

            Vector3 toWrist = wrist - shoulder;
            Vector3 direction = toWrist.normalized;
            // Kol sonuna kadar uzanırken dirsek birden kilitlenmez, sınıra yumuşak yaklaşır
            float reach = (upperLength + lowerLength) * 0.998f;
            float ease = reach * 0.05f;
            float distance = toWrist.magnitude;
            if (distance > reach - ease)
                distance = reach - ease * Mathf.Exp(-(distance - reach + ease) / ease);

            float cos = Mathf.Clamp(
                (upperLength * upperLength + distance * distance - lowerLength * lowerLength)
                    / (2f * upperLength * distance),
                -1f,
                1f
            );
            Vector3 bend = Vector3.ProjectOnPlane(elbowHint, direction).normalized;
            int elbowSide = side == "R" ? 1 : 0;
            if (gun == null || inHand > 0f)
                bend = FollowElbow(elbowSide, bend, direction);
            else
            {
                elbowBend[elbowSide] = bend;
                armWay[elbowSide] = direction;
                elbowTime[elbowSide] = Time.time;
            }
            Vector3 elbow =
                shoulder
                + direction * (upperLength * cos)
                + bend * (upperLength * Mathf.Sqrt(1f - cos * cos));
            Vector3 forearmDirection = (shoulder + direction * distance - elbow).normalized;

            // Kolun modeldeki duruşu: T-poz, dirsek arkaya bakıyor.
            Vector3 outward = side == "R" ? Vector3.right : Vector3.left;
            Quaternion restFrame = Quaternion.Inverse(
                Quaternion.LookRotation(bodyRotation * outward, bodyRotation * Vector3.back)
            );

            upperArm.rotation =
                Quaternion.LookRotation(elbow - shoulder, bend) * restFrame * upperArmRest;
            forearm.rotation =
                Quaternion.LookRotation(forearmDirection, bend) * restFrame * forearmRest;
            hand.rotation = handRotation;

            // Bileğin dönüşünü ön kola yay, yoksa bilek sıkılmış gibi görünür.
            Vector3 palmNow = handRotation * Quaternion.Inverse(handRest) * Vector3.down;
            Vector3 palmRest = forearm.rotation * Quaternion.Inverse(forearmRest) * Vector3.down;
            float twist = Vector3.SignedAngle(
                Vector3.ProjectOnPlane(palmRest, forearmDirection),
                Vector3.ProjectOnPlane(palmNow, forearmDirection),
                forearmDirection
            );
            // Yarım turun üstünde açı işaret değiştirir ve ön kol çırpınır; bir önceki karedeki yönde kalır
            int arm = side == "R" ? 1 : 0;
            if (twist - lastTwist[arm] > 180f && twist > 120f)
                twist -= 360f;
            else if (lastTwist[arm] - twist > 180f && twist < -120f)
                twist += 360f;
            lastTwist[arm] = twist;
            float limited = gun == null ? 1f : side == "L" && leftGun == null ? InHandShare * (1f - leftOnGun) : 0f;
            if (limited > 0f)
            {
                // Boş el gerçek bir bileğin dönebileceğinden fazla dönmez, yoksa kumaş sıkılmış gibi durur
                float turned = Mathf.Lerp(twist, SoftLimit(twist, 75f, 105f), limited);
                hand.rotation = Quaternion.AngleAxis(turned - twist, forearmDirection) * hand.rotation;
                twist = turned;
                Vector3 knuckles = hand.rotation * Quaternion.Inverse(handRest) * (bodyRotation * outward);
                float bent = Vector3.Angle(forearmDirection, knuckles);
                float allowed = Mathf.Lerp(bent, SoftLimit(bent, 35f, 58f), limited);
                if (bent > allowed)
                    hand.rotation =
                        Quaternion.AngleAxis(allowed - bent, Vector3.Cross(forearmDirection, knuckles)) * hand.rotation;
            }
            Turn(side + "_ForearmTwist01", forearmDirection, twist * 0.35f);
            Turn(side + "_ForearmTwist02", forearmDirection, twist * 0.4f);

            Transform share = bones[Prefix + side + "_ElbowShareBone"];
            share.rotation = Quaternion.Slerp(upperArm.rotation * elbowRests[side], forearm.rotation * restRotations[share], 0.5f);
        }

        #endregion

        private void LateUpdate()
        {
            if (isDead)
            {
                DeathCamera();
                return;
            }

            float deltaTime = Time.deltaTime;
            // Eller düşmandayken kurma kolu bekler, silah omza dönünce çekilir
            if (bolt != null)
                bolt.Rate = inHand > 0f ? 0f : Moves.HandRate;
            if (deltaTime > 0f && pose != null)
            {
                UpdateSteps(deltaTime);
                // Ağır çekimde eller kendi hızında çalışır; yoksa her bakış dönüşü silahı üç kat savururdu
                UpdateMotion(deltaTime * Moves.HandRate);
            }

            PlaceBody();
            PlaceCamera();

            VirtualCamera.transform.rotation = viewRotation;
            VirtualCamera.m_Lens.FieldOfView = Mathf.Lerp(
                FieldOfView + Mathf.Max(LeapWiden * Moves.Slowness, 5f * Melee.Fury),
                gun != null ? pose.AimFieldOfView : FieldOfView,
                Mathf.SmoothStep(0f, 1f, aimBlend)
            );

            if (pose != null)
            {
                if (gun != null && inHand > 0f)
                    PlaceGunInHand();
                else if (gun != null)
                    PlaceGun();
                else
                    PlaceEmptyHands();
                PlaceViewModel();
                if (throwTime >= 0f)
                    FinishThrowStep();
            }
            LimbsPlaced?.Invoke();
        }

        private void UpdateMotion(float deltaTime)
        {
            // Şarjör değişirken silah aşağı inmez; nişan ve koşu duruşu bekler, eller görünür.
            bool isWorking = bolt != null && bolt.HandWeight > 0f;
            handling?.Update(deltaTime);
            UpdateDual(deltaTime);
            if (throwTime >= 0f)
                UpdateThrow(deltaTime);
            float shareBefore = inHand;
            UpdateGunInHand(deltaTime);
            if (shareBefore > 0f && inHand <= 0f && gun != null)
                gunBody = PlaceShoulders();
            bool isBusy = IsReloadingGun || GunInHand;
            bool isRunning = player.isRunning;
            bool isAiming =
                gun != null && shootController.isAiming && !isBusy && !isWorking && !isRunning && throwTime < 0f;

            wallBlend *= 1f - InHandShare;
            aimBlend = Mathf.MoveTowards(aimBlend, isAiming ? 1f : 0f, AimSpeed * 0.5f * deltaTime);
            triggerBlend = Approach(
                triggerBlend, isAiming || shootController.IsFiring && !isBusy && !isRunning ? 1f : 0f, 18f, deltaTime);
            workBlend = Approach(workBlend, isWorking ? 1f : 0f, 8f, deltaTime);
            sprintBlend = Approach(sprintBlend, isRunning && !isBusy && throwTime < 0f ? 1f : 0f, 8f, deltaTime);
            equipTime += deltaTime;

            // Geri tepme
            if (gun != null && gun.ShotCount != lastShotCount)
            {
                lastShotCount = gun.ShotCount;
                kick = 1f;
            }
            kick = Approach(kick, 0f, 12f, deltaTime);

            // Bakış yönü dönerken silah biraz geriden gelir.
            Vector3 lookAngles = CameraRoot.eulerAngles;
            var turn = new Vector2(
                Mathf.DeltaAngle(lastLookAngles.y, lookAngles.y),
                Mathf.DeltaAngle(lastLookAngles.x, lookAngles.x)
            );
            lastLookAngles = lookAngles;
            Vector2 swayTarget = Vector2.ClampMagnitude(turn / deltaTime * 0.01f, 3f);
            sway = Vector2.Lerp(sway, swayTarget, 1f - Mathf.Exp(-10f * deltaTime));

            UpdateHeft(turn / deltaTime, deltaTime);

            // Silah duvarın içine girmesin.
            float obstacle = 0f;
            if (
                inHand <= 0f
                && Physics.Raycast(
                    CameraRoot.position,
                    CameraRoot.forward,
                    out RaycastHit hit,
                    pose.Length,
                    player.GroundLayers,
                    QueryTriggerInteraction.Ignore
                )
            )
                obstacle = pose.Length - hit.distance;
            wallBlend = Approach(wallBlend, obstacle, 15f, deltaTime);

            // Atlarken silah gövdeden biraz geç gelir, inince öne kayar
            Vector3 speed = Moves.IsDown ? transform.InverseTransformDirection(characterController.velocity) : Vector3.zero;
            speed = Vector3.ClampMagnitude(speed, 8f);
            leapLag = Vector3.SmoothDamp(
                leapLag, new Vector3(-speed.x * 0.006f, -speed.y * 0.007f, -speed.z * 0.004f), ref leapLagSpeed, 0.11f, 10f, deltaTime);
        }
        private Vector3 leapLag;
        private Vector3 leapLagSpeed;

        // turnRate: bakışın dönme hızı (derece/sn; x sağa, y aşağı)
        private void UpdateHeft(Vector2 turnRate, float deltaTime)
        {
            // Hareketin değişimi: hızlanınca eller geride kalır, yere inince çöker
            Vector3 velocity = characterController.velocity;
            Vector3 push = transform.InverseTransformDirection(velocity - lastVelocity) / deltaTime;
            lastVelocity = velocity;
            smoothPush = Vector3.Lerp(smoothPush, Vector3.ClampMagnitude(push, 30f), 1f - Mathf.Exp(-18f * deltaTime));

            Vector2 drag = Vector2.ClampMagnitude(turnRate * 0.00016f, 0.045f);
            var target = new Vector3(
                -drag.x - smoothPush.x * 0.0011f,
                drag.y - smoothPush.y * 0.0016f,
                -smoothPush.z * 0.0014f
            );
            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime / 0.005f));
            float step = deltaTime / steps;
            for (int i = 0; i < steps; i++)
            {
                heftSpeed += ((target - heft) * (HeftRate * HeftRate) - heftSpeed * (2f * HeftDamping * HeftRate)) * step;
                heft += heftSpeed * step;
            }
            heft = Vector3.ClampMagnitude(heft, 0.07f);
        }

        private void PlaceViewModel()
        {
            float aim = Mathf.SmoothStep(0f, 1f, aimBlend);
            float steady = Mathf.Lerp(1f, 0.15f, aim);
            // Koşarken silah yana yatar; boş eller ise sadece salınır.
            float sprint = gun != null ? sprintBlend : 0f;
            // İki tabanca ise yana dönmez, namlular iner
            float sprintTurn = leftGun != null ? 0f : sprint;

            Vector3 basePosition = Vector3.Lerp(Vector3.zero, aimPosition, aim);
            Quaternion baseRotation = Quaternion.Slerp(Quaternion.identity, aimRotation, aim);

            // Eller adımı kameradan biraz sonra hisseder.
            Vector3 offset = new Vector3(handBob.x * 1.2f, handBob.y * 0.8f, 0f) * steady;

            // Aşağı bakınca silah gövdenin içine girmesin, öne uzansın.
            // Sarkan boş kollar ise ne kalkar ne duvardan kaçar.
            float held = gun != null ? 1f : tension;
            float wall = wallBlend * held;
            float lookDown = Mathf.InverseLerp(-0.4f, -0.95f, CameraRoot.forward.y) * held;
            offset += Vector3.up * (0.14f * lookDown * (1f - aim));
            offset += new Vector3(-sway.x, sway.y, 0f) * (0.006f * steady);
            offset += Vector3.back * (pose.Kick * kick * (1f - InHandShare));
            if (gun != null)
                offset += Melee.GunTremor * steady;
            offset += leapLag * Mathf.Lerp(1f, 0.15f, aim);

            // Silah çekme ve koşu: silah aşağı iner.
            float lower = 1f - Mathf.SmoothStep(0f, 1f, equipTime / EquipDuration);
            offset += new Vector3(0f, -0.22f, -0.03f) * lower;
            offset += new Vector3(leftGun != null ? 0f : 0.02f, -0.05f, -0.03f) * sprint;
            offset += new Vector3(-0.01f, 0.01f, 0.04f) * workBlend;

            offset += new Vector3(0f, -0.25f * wall, -0.7f * wall);

            Quaternion tilt = Quaternion.Euler(
                35f * lower
                    - 4f * workBlend
                    + 12f * sprint
                    + 25f * wall
                    - (1f - InHandShare) * kick * pose.Kick * 60f * Mathf.Lerp(1f, 0.6f, aim)
                    - sway.y * steady
                    + Mathf.Sin(Time.time * 1.3f) * BreathAngle * aim,
                -20f * sprintTurn
                    - sway.x * steady
                    + Mathf.Sin(Time.time * 0.8f) * BreathAngle * aim,
                5f * workBlend + leapLag.x * 220f * (1f - aim)
            );

            // Eğim silahın kabzası etrafında olsun, kameranın etrafında değil.
            Vector3 pivot = basePosition + baseRotation * pose.HipPosition;
            // Nişan alırken silah gözle birlikte gider ki arpacık kaymasın
            float stay = HandsStay * Mathf.Lerp(1f, 0.25f, aim);
            Quaternion hands = viewRotation * Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(Quaternion.Euler(Flinch.Angles)), stay);
            viewModel.SetPositionAndRotation(
                CameraRoot.position
                    - CameraRoot.rotation * Flinch.Offset * stay
                    + hands * (pivot + offset + tilt * (basePosition - pivot)),
                hands * tilt * baseRotation
            );
        }

        private void OnDeath(Vector3 position)
        {
            isDead = true;
            shootController.enabled = false;
            viewModel.gameObject.SetActive(false);
            body.gameObject.SetActive(false);
            Skeleton.localPosition = skeletonPosition;
            Skeleton.localRotation = skeletonRotation;
        }

        // Ölünce kamera yere doğru düşer ve yana yatar.
        private void DeathCamera()
        {
            deathTime += Time.deltaTime;
            float fall = Mathf.SmoothStep(0f, 1f, deathTime / 0.7f);

            Vector3 eye = CameraRoot.localPosition;
            eye.y = Mathf.Lerp(Mathf.Lerp(eyeHeight + Moves.EyeShift.y, FlooredEye, Mathf.SmoothStep(0f, 1f, Floored)), 0.3f, fall);
            CameraRoot.localPosition = eye;

            VirtualCamera.transform.rotation =
                CameraRoot.rotation * Quaternion.Euler(0f, 0f, 50f * fall);
            VirtualCamera.m_Lens.FieldOfView = FieldOfView;
        }

        private static float Approach(float current, float target, float speed, float deltaTime)
        {
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-speed * deltaTime));
        }
    }
}
