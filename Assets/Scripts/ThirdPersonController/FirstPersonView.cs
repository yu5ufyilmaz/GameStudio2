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
    // Eller silaha takılırken bir kez yerleştirilir, bütün hareketler (nişan, geri tepme, sallanma)
    // kopyanın tamamına uygulanır.
    [DefaultExecutionOrder(-100)]
    public class FirstPersonView : MonoBehaviour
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

            [Tooltip("Sol avucun silah üzerindeki yeri (silahın kendi uzayında)")]
            public Vector3 LeftPalm;
            public Vector3 LeftFingerDirection;
            public Vector3 LeftPalmDirection;

            [Tooltip(
                "Parmak boğumlarının dönüşleri: başparmak, işaret, orta, yüzük, serçe; her biri üç "
                    + "boğum (derece, el T-pozda ve avuç aşağı bakarken). Boşsa genel kavrama kullanılır."
            )]
            public Vector3[] RightFingers;
            public Vector3[] LeftFingers;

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
                LeftPalm = new Vector3(0f, -0.045f, -0.095f),
                LeftFingerDirection = new Vector3(-0.8f, 0.3f, -0.55f),
                LeftPalmDirection = new Vector3(0f, 1f, 0.1f),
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
                LeftPalm = new Vector3(2f, -1.5f, -1.5f),
                LeftFingerDirection = new Vector3(-0.3f, -0.2f, -1f),
                LeftPalmDirection = new Vector3(-1f, 0f, 0f),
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
                LeftPalm = new Vector3(0f, -0.014f, -0.05f),
                LeftFingerDirection = new Vector3(-0.8f, 0.3f, -0.55f),
                LeftPalmDirection = new Vector3(0f, 1f, 0.1f),
                Length = 0.9f,
                Kick = 0.06f,
            },
            new GunPose
            {
                Type = GunType.Kar98,
                BodyYaw = 20f,
                BodyOffset = new Vector3(0.07f, -0.05f, 0.24f),
                HipPosition = new Vector3(0.13f, -0.19f, 0.24f),
                EyeRelief = 0.48f,
                AimFieldOfView = 38f,
                LeftPalm = new Vector3(0.057f, -0.1f, -0.538f),
                LeftFingerDirection = new Vector3(-0.91f, -0.01f, -0.41f),
                LeftPalmDirection = new Vector3(0f, 1f, 0f),
                Length = 1.05f,
                Kick = 0.07f,
            },
            // Parmaklar silahın kendi modeline değecek şekilde hesaplandı: işaret parmağı tetikte,
            // sol elin parmakları sağ elinkilerin üstünde.
            new GunPose
            {
                Type = GunType.M1911,
                BodyYaw = 5f,
                BodyOffset = new Vector3(0.05f, -0.05f, 0.12f),
                HipPosition = new Vector3(0.1f, -0.225f, 0.4f),
                EyeRelief = 0.42f,
                AimFieldOfView = 48f,
                LeftPalm = new Vector3(0.0443f, 0.0362f, 0.0293f),
                LeftFingerDirection = new Vector3(0f, -0.05f, -1f),
                LeftPalmDirection = new Vector3(-1f, 0f, 0f),
                RightFingers = new[]
                {
                    new Vector3(54.4f, 47.4f, 36.3f), new Vector3(-34f, -1.1f, -30.5f), new Vector3(-28.5f, 8.9f, -7f),
                    new Vector3(0f, -3.3f, 20.3f), new Vector3(0f, 0f, -101.2f), new Vector3(0f, 0f, -59.8f),
                    new Vector3(0f, 0f, -15f), new Vector3(0f, 0f, -88f), new Vector3(0f, 0f, -60f),
                    new Vector3(0f, 0f, -21f), new Vector3(0f, 0f, -88f), new Vector3(0f, 0f, -54f),
                    new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -83f), new Vector3(0f, 0f, -51f),
                },
                LeftFingers = new[]
                {
                    new Vector3(10.3f, -37.4f, 4f), new Vector3(-3.7f, 19.4f, 1.9f), new Vector3(0.1f, 1.5f, 2.9f),
                    new Vector3(0f, 0f, 85f), new Vector3(0f, 0f, 14f), new Vector3(0f, 0f, 30f),
                    new Vector3(0f, 0f, 59f), new Vector3(0f, 0f, 60f), new Vector3(0f, 0f, 0f),
                    new Vector3(0f, 0f, 88f), new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 60f),
                    new Vector3(0f, 0f, 95f), new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 21f),
                },
                Length = 0.68f,
                Kick = 0.035f,
            },
        };

        private const string Prefix = "CC_Base_";

        // Modelin göz noktası, vücudun kendi uzayında.
        private static readonly Vector3 EyePoint = new Vector3(-0.0405f, 1.532f, 0.085f);
        private static readonly Vector3 RightElbowHint = new Vector3(0.6f, -1f, -0.3f);
        private static readonly Vector3 LeftElbowHint = new Vector3(-0.6f, -1f, -0.2f);
        private const float PalmToWrist = 0.085f;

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

        // Sürgülü tüfekte sağ el kabzadan ayrılıp kurma koluna ve fişeklere gider. Tüfek elin
        // çocuğu olduğu için bu sırada kendi yerinde sabit tutulur.
        private BoltAction bolt;
        private Transform[] rightArm;
        private Transform[] leftArm;
        private Transform[] rightFingers;
        private Quaternion[] rightArmGrip;
        private Quaternion[] rightFingersGrip;
        private Quaternion[] rightFingersOpen;
        private Vector3 gripWrist;
        private Quaternion gripWristRotation;
        private Pose gunPose;
        private Pose gunInHandPose;
        private bool isHandWorking;

        // Kopyanın nişan alırkenki yeri; normal duruşta sıfır noktasındadır.
        private Vector3 aimPosition;
        private Quaternion aimRotation = Quaternion.identity;

        private float aimBlend;
        private float lowerBlend;
        private float workBlend;
        private float sprintBlend;
        private float wallBlend;
        private float equipTime;
        private float kick;

        // Görünen gövde
        private Transform body;
        private Transform bodySkeleton;
        private Vector3 skeletonPosition;
        private Transform bodyHip;
        private Transform bodyWaist;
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

        // Göz arpacığın arkasına geçti; ortadaki nişangaha artık gerek yok.
        public bool IsLookingThroughSights => frontSight != null && aimBlend > 0.5f;

        #region Yakın dövüş

        // Yerdekine vururken öne eğilme (0-1)
        public float Stoop { get; set; }
        private static readonly Vector3 StoopOffset = new Vector3(0f, -0.62f, 0.3f);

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

        // Tekmenin bacak hareketi; elde silah varken de çalışır
        public MeleeLeg Kick { get; } = new MeleeLeg();

        // Eller ve bacaklar bu karedeki yerine kondu; PlayerMelee vuruşun değip değmediğine burada bakar
        public event Action LimbsPlaced;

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
            rightFingers = FindBones(
                "R",
                "Index1",
                "Index2",
                "Mid1",
                "Mid2",
                "Ring1",
                "Ring2",
                "Pinky1",
                "Pinky2",
                "Thumb1",
                "Thumb2"
            );

            // PlayerGunSelector ilk silahı kendi Awake'inde oluşturur, o yüzden önce bağlanıyoruz.
            gunSelector.GunEquipped += OnGunEquipped;
            gunSelector.GunHolstered += OnGunHolstered;
            gunSelector.SetGunParent(bones["GunSpawnPoint"]);
            health.OnDeath += OnDeath;

            if (!TryGetComponent(out PlayerMelee _))
                gameObject.AddComponent<PlayerMelee>();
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
            if (!isDead)
                Skeleton.localPosition = skeletonPosition;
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
            ) + StoopOffset * Mathf.SmoothStep(0f, 1f, Stoop);
            viewRotation =
                CameraRoot.rotation
                * Quaternion.Euler(0f, 0f, (strafeRoll - bob.x * 25f) * amount)
                * Quaternion.Euler(Melee.CameraAngles + Vector3.right * (Kick.Pose.LookDown * Kick.Weight));
        }

        #endregion

        private void OnGunEquipped(GunScriptableObject equippedGun)
        {
            gun = equippedGun;
            bolt = gun.Bolt;
            isHandWorking = false;
            lastShotCount = gun.ShotCount;
            equipTime = 0f;
            kick = 0f;

            pose = Array.Find(Poses, p => p.Type == gun.Type) ?? Poses[0];

            foreach (Renderer gunRenderer in gun.Model.GetComponentsInChildren<Renderer>(true))
                gunRenderer.shadowCastingMode = ShadowCastingMode.Off;

            PlaceHands();
            FindSights();
        }

        private void OnGunHolstered()
        {
            gun = null;
            bolt = null;
            frontSight = null;
            isHandWorking = false;
            equipTime = 0f;
            kick = 0f;
            pose = UnarmedPose;
            Melee.Clear();

            // Gevşek parmaklar ile yumruk bir kez hesaplanır, sonra aralarında geçilir
            ResetHands();
            fingerJoints = FindFingers();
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
            PlaceShoulders();
        }

        // PlaceHands'ten hemen sonra çağrılmalı: kopya sıfır noktasındayken dünya uzayı = kamera uzayı.
        private void FindSights()
        {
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
                    Quaternion.Slerp(looseHand[i], fistHand[i], fist), openHand[i], Melee.Palm);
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

        private void PlaceHands()
        {
            ResetHands();

            if (bolt != null)
            {
                // Fişek ve kurma kolu tutan açık parmaklar; sonra kabzayı saran parmaklar.
                CurlFingers("R", 50f, 60f, 45f, 55f, 0f, 0f);
                WrapThumb("R", 15f, 35f, 20f);
                rightFingersOpen = LocalRotations(rightFingers);
                foreach (Transform finger in rightFingers)
                    finger.localRotation = restRotations[finger];

                CurlFingers("R", 70f, 75f, 45f, 55f, 0f, 0f);
                WrapThumb("R", 25f, 60f, 25f);
            }
            else if (HasFingers(pose.RightFingers))
                SetFingers("R", pose.RightFingers);
            else
                CurlFingers("R", 70f, 75f, 45f, 55f, 10f, 20f);

            if (HasFingers(pose.LeftFingers))
                SetFingers("L", pose.LeftFingers);
            else
                CurlFingers("L", 55f, 60f, 55f, 60f, 0f, 0f);

            Quaternion bodyRotation = PlaceShoulders();

            // Sağ el: silahın avuç içindeki yeri sabit, silah istenen yere gelecek şekilde el dönüyor.
            Transform model = gun.Model.transform;
            Transform rightHand = bones[Prefix + "R_Hand"];
            Quaternion toHand = Quaternion.Inverse(rightHand.rotation);
            Quaternion gunInHand = toHand * model.rotation;
            Vector3 gunOffset = toHand * (model.position - rightHand.position);

            // Silah modellerinin namlusu kendi -Z yönüne bakıyor.
            Quaternion gunRotation = Quaternion.Euler(0f, 180f, 0f);
            Quaternion rightRotation = gunRotation * Quaternion.Inverse(gunInHand);
            BendArm(
                "R",
                pose.HipPosition - rightRotation * gunOffset,
                rightRotation,
                RightElbowHint,
                bodyRotation
            );

            // Sol el silahın üzerindeki tutma noktasına gidiyor.
            Vector3 fingers = model.rotation * pose.LeftFingerDirection.normalized;
            Vector3 palm = model.rotation * pose.LeftPalmDirection.normalized;
            Quaternion leftRotation =
                Quaternion.LookRotation(fingers, palm)
                * Quaternion.Inverse(
                    Quaternion.LookRotation(bodyRotation * Vector3.left, Vector3.down)
                )
                * bones[Prefix + "L_Hand"].rotation;
            BendArm(
                "L",
                model.TransformPoint(pose.LeftPalm) - fingers * (PalmToWrist - FirstPersonArms.WristShift),
                leftRotation,
                LeftElbowHint,
                bodyRotation
            );

            rightArmGrip = LocalRotations(rightArm);
            rightFingersGrip = LocalRotations(rightFingers);
            gripWrist = rightHand.position;
            gripWristRotation = rightHand.rotation;
            gunPose = new Pose(model.position, model.rotation);
            gunInHandPose = new Pose(model.localPosition, model.localRotation);
        }

        // Kurma kolu çekilirken ve fişek sürülürken sağ kolu her karede yeniden çözer.
        private void PlaceWorkingHand()
        {
            float weight = bolt != null ? bolt.HandWeight : 0f;
            if (weight <= 0f && !isHandWorking)
                return;

            Transform model = gun.Model.transform;
            isHandWorking = weight > 0f;
            if (!isHandWorking)
            {
                SetLocalRotations(rightArm, rightArmGrip);
                SetLocalRotations(rightFingers, rightFingersGrip);
                model.localPosition = gunInHandPose.position;
                model.localRotation = gunInHandPose.rotation;
                return;
            }

            viewModel.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (Transform bone in rightArm)
                bone.localRotation = restRotations[bone];

            model.SetPositionAndRotation(gunPose.position, gunPose.rotation);
            bolt.GetWrist(out Vector3 wrist, out Quaternion wristRotation);
            Transform hand = bones[Prefix + "R_Hand"];
            wrist += wristRotation
                * (Quaternion.Inverse(hand.rotation) * (hand.position - bones[Prefix + "R_Forearm"].position).normalized)
                * FirstPersonArms.WristShift;
            BendArm(
                "R",
                Vector3.Lerp(gripWrist, wrist, weight),
                Quaternion.Slerp(gripWristRotation, wristRotation, weight),
                RightElbowHint,
                Quaternion.Euler(0f, pose.BodyYaw, 0f)
            );
            model.SetPositionAndRotation(gunPose.position, gunPose.rotation);

            for (int i = 0; i < rightFingers.Length; i++)
                rightFingers[i].localRotation = Quaternion.Slerp(
                    rightFingersGrip[i],
                    rightFingersOpen[i],
                    bolt.FingerWeight
                );
        }

        private Transform[] FindBones(string side, params string[] names)
        {
            return Array.ConvertAll(names, name => bones[Prefix + side + "_" + name]);
        }

        private static Quaternion[] LocalRotations(Transform[] transforms)
        {
            return Array.ConvertAll(transforms, bone => bone.localRotation);
        }

        private static void SetLocalRotations(Transform[] transforms, Quaternion[] rotations)
        {
            for (int i = 0; i < transforms.Length; i++)
                transforms[i].localRotation = rotations[i];
        }

        private static readonly string[] FingerNames = { "Thumb", "Index", "Mid", "Ring", "Pinky" };

        private Transform[] FindFingers()
        {
            var joints = new List<Transform>();
            foreach (string side in new[] { "R", "L" })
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
            if (gun == null)
                bend = FollowElbow(side == "R" ? 1 : 0, bend, direction);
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
            if (gun == null)
            {
                // Boş el gerçek bir bileğin dönebileceğinden fazla dönmez, yoksa kumaş sıkılmış gibi durur
                float turned = SoftLimit(twist, 75f, 105f);
                hand.rotation = Quaternion.AngleAxis(turned - twist, forearmDirection) * hand.rotation;
                twist = turned;
                Vector3 knuckles = hand.rotation * Quaternion.Inverse(handRest) * (bodyRotation * outward);
                float bent = Vector3.Angle(forearmDirection, knuckles);
                float allowed = SoftLimit(bent, 35f, 58f);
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
            if (deltaTime > 0f && pose != null)
            {
                UpdateSteps(deltaTime);
                UpdateMotion(deltaTime);
            }

            PlaceBody();
            PlaceCamera();

            VirtualCamera.transform.rotation = viewRotation;
            VirtualCamera.m_Lens.FieldOfView = Mathf.Lerp(
                FieldOfView,
                gun != null ? pose.AimFieldOfView : FieldOfView,
                Mathf.SmoothStep(0f, 1f, aimBlend)
            );

            if (pose != null)
            {
                if (gun != null)
                    PlaceWorkingHand();
                else
                    PlaceEmptyHands();
                PlaceViewModel();
            }
            LimbsPlaced?.Invoke();
        }

        private void UpdateMotion(float deltaTime)
        {
            // Sürgülü tüfek dolarken aşağı inmez, eller görünür.
            bool isWorking = bolt != null && bolt.HandWeight > 0f;
            bool isBusy = shootController.isReloading && bolt == null;
            bool isRunning = player.isRunning;
            bool isAiming =
                gun != null && shootController.isAiming && !isBusy && !isWorking && !isRunning;

            aimBlend = Mathf.MoveTowards(aimBlend, isAiming ? 1f : 0f, AimSpeed * 0.5f * deltaTime);
            lowerBlend = Approach(lowerBlend, isBusy ? 1f : 0f, 8f, deltaTime);
            workBlend = Approach(workBlend, isWorking ? 1f : 0f, 8f, deltaTime);
            sprintBlend = Approach(sprintBlend, isRunning ? 1f : 0f, 8f, deltaTime);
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
                Physics.Raycast(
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
        }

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
            offset += Vector3.back * (pose.Kick * kick);

            // Şarjör değiştirme, silah çekme ve koşu: silah aşağı iner.
            float lower = Mathf.Max(
                lowerBlend,
                1f - Mathf.SmoothStep(0f, 1f, equipTime / EquipDuration)
            );
            offset += new Vector3(0f, -0.22f, -0.03f) * lower;
            offset += new Vector3(0.02f, -0.05f, -0.03f) * sprint;
            offset += new Vector3(-0.01f, 0.01f, 0.04f) * workBlend;

            offset += new Vector3(0f, -0.25f * wall, -0.7f * wall);

            Quaternion tilt = Quaternion.Euler(
                35f * lower
                    - 4f * workBlend
                    + 12f * sprint
                    + 25f * wall
                    - kick * pose.Kick * 60f * Mathf.Lerp(1f, 0.6f, aim)
                    - sway.y * steady
                    + Mathf.Sin(Time.time * 1.3f) * BreathAngle * aim,
                -20f * sprint
                    - sway.x * steady
                    + Mathf.Sin(Time.time * 0.8f) * BreathAngle * aim,
                5f * workBlend
            );

            // Eğim silahın kabzası etrafında olsun, kameranın etrafında değil.
            Vector3 pivot = basePosition + baseRotation * pose.HipPosition;
            viewModel.SetPositionAndRotation(
                CameraRoot.position
                    + viewRotation * (pivot + offset + tilt * (basePosition - pivot)),
                viewRotation * tilt * baseRotation
            );
        }

        private void OnDeath(Vector3 position)
        {
            isDead = true;
            shootController.enabled = false;
            viewModel.gameObject.SetActive(false);
            body.gameObject.SetActive(false);
            Skeleton.localPosition = skeletonPosition;
        }

        // Ölünce kamera yere doğru düşer ve yana yatar.
        private void DeathCamera()
        {
            deathTime += Time.deltaTime;
            float fall = Mathf.SmoothStep(0f, 1f, deathTime / 0.7f);

            Vector3 eye = CameraRoot.localPosition;
            eye.y = Mathf.Lerp(eyeHeight, 0.3f, fall);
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
