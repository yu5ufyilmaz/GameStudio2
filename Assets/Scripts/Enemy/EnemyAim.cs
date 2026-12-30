using DotGalacticos.Guns;
using DotGalacticos.Guns.Demo;
using Gelibolu.Actors;
using UnityEngine;

// Düşmanın silahını oyuncuya doğrultur ve her atışta tepme verir.
// Hazır ateş animasyonu başka bir duruş için çekildiğinden kollar göğe bakıyor, atışlarla da eş gitmiyordu;
// burada iki el silahta, namlu hedefte durur. Nişan almadığı sürece silah, yürüyüşle salınan sağ elde taşınır.
// EnemyReactions gövdeyi kurunca ekler.
[DisallowMultipleComponent]
public class EnemyAim : MonoBehaviour
{
    // Silahın kendi ölçülerinde nereden tutulduğu
    private struct GunShape
    {
        public Vector3 Barrel; // Namlunun yönü
        public Vector3 Top; // Silahın üstü
        public Vector3 Muzzle;
        public Vector3 GripTop;
        public Vector3 GripBottom;
        public float GripHalfDepth;
        public float GripHalfWidth;
        public Vector3 Trigger;
        public Vector3 ThumbRest;
        public float Scale; // Modeli oyundaki boyuna getirir
        public float Tilt; // Namlunun parmaklardan yukarı bakma açısı (derece)

        // Uzun silah: dipçik omuza dayanır, sol el kundağı alttan tutar
        public bool IsLong;
        public Vector3 Butt;
        public Vector3 Support;
        public Vector3 Magazine; // Reload yaparken sol elin gittiği yer

        // Ölçüler metre verilir, modelin kendi birimine çevrilir
        public GunShape FromMetres()
        {
            GunShape shape = this;
            shape.Muzzle /= Scale;
            shape.GripTop /= Scale;
            shape.GripBottom /= Scale;
            shape.GripHalfDepth /= Scale;
            shape.GripHalfWidth /= Scale;
            shape.Trigger /= Scale;
            shape.ThumbRest /= Scale;
            shape.Butt /= Scale;
            shape.Support /= Scale;
            shape.Magazine /= Scale;
            return shape;
        }
    }

    // Oyuncunun silah prefablarının kök birimi metreye bu çarpanla döner
    private const float PrefabUnit = 0.017f;

    // Bossların elindeki pistol.fbx (oyunda 29 cm)
    private static readonly GunShape OldPistol = new GunShape
    {
        Barrel = Vector3.right,
        Top = Vector3.forward,
        Muzzle = new Vector3(0.113f, 0f, 0.023f),
        GripTop = new Vector3(0.0064f, 0f, 0.0134f),
        GripBottom = new Vector3(-0.0016f, 0f, -0.007f),
        GripHalfDepth = 0.0057f,
        GripHalfWidth = 0.0037f,
        Trigger = new Vector3(0.0225f, 0.0012f, 0.0136f),
        ThumbRest = new Vector3(0.021f, -0.0085f, 0.0185f),
        Scale = 0.29f / 0.123f,
        Tilt = 14f,
        Magazine = new Vector3(-0.0016f, 0f, -0.012f),
    };

    // Otomatik tabanca, g18.fbx (metre ölçüsünde)
    private static readonly GunShape G18 = new GunShape
    {
        Barrel = Vector3.back,
        Top = Vector3.up,
        Muzzle = new Vector3(0f, 0.118f, -0.136f),
        GripTop = new Vector3(0f, 0.085f, 0.015f),
        GripBottom = new Vector3(0f, 0.003f, 0.039f),
        GripHalfDepth = 0.025f,
        GripHalfWidth = 0.012f,
        Trigger = new Vector3(0f, 0.077f, -0.032f),
        ThumbRest = new Vector3(0.02f, 0.098f, -0.03f),
        Scale = 1.05f,
        Tilt = 14f,
        Magazine = new Vector3(0f, -0.02f, 0.044f),
    };

    // Adam'ın Senzora'daki tabancası, M1911.fbx (metre ölçüsünde, 21 cm)
    private static readonly GunShape M1911 = new GunShape
    {
        Barrel = Vector3.back,
        Top = Vector3.up,
        Muzzle = new Vector3(0f, 0.1156f, -0.1395f),
        GripTop = new Vector3(0f, 0.085f, 0.02f),
        GripBottom = new Vector3(0f, 0.003f, 0.035f),
        GripHalfDepth = 0.026f,
        GripHalfWidth = 0.0145f,
        Trigger = new Vector3(-0.002f, 0.077f, -0.0243f),
        ThumbRest = new Vector3(0.02f, 0.1f, -0.02f),
        Scale = 1.05f,
        Tilt = 14f,
        Magazine = new Vector3(0f, -0.02f, 0.04f),
    };

    // Uzun silahların ölçüleri metre; namlu -Z, üst +Y, silahın solu +X
    private static readonly GunShape Rifle = new GunShape
    {
        Barrel = Vector3.back, Top = Vector3.up, IsLong = true,
        Muzzle = new Vector3(0f, 0.09f, -0.48f),
        GripTop = new Vector3(0f, 0.02f, 0.085f),
        GripBottom = new Vector3(0f, -0.075f, 0.135f),
        GripHalfDepth = 0.024f, GripHalfWidth = 0.017f,
        Trigger = new Vector3(0f, 0f, 0.045f),
        ThumbRest = new Vector3(0.025f, 0.025f, 0.05f),
        Support = new Vector3(0f, -0.066f, -0.17f),
        Butt = new Vector3(0f, -0.04f, 0.46f),
        Magazine = new Vector3(0f, -0.09f, -0.03f),
        Scale = 75f * PrefabUnit, Tilt = 20f,
    }.FromMetres();

    private static readonly GunShape Shotgun = new GunShape
    {
        Barrel = Vector3.back, Top = Vector3.up, IsLong = true,
        Muzzle = new Vector3(-0.04f, 0.04f, -0.285f),
        GripTop = new Vector3(-0.04f, 0.005f, 0.12f),
        GripBottom = new Vector3(-0.04f, -0.05f, 0.175f),
        GripHalfDepth = 0.026f, GripHalfWidth = 0.014f,
        Trigger = new Vector3(-0.04f, -0.035f, 0.115f),
        ThumbRest = new Vector3(-0.012f, 0f, 0.09f),
        Support = new Vector3(-0.04f, 0.013f, -0.15f),
        Butt = new Vector3(-0.04f, -0.055f, 0.33f),
        Magazine = new Vector3(-0.02f, -0.05f, -0.02f),
        Scale = 120f * PrefabUnit, Tilt = 32f,
    }.FromMetres();

    private static readonly GunShape Kar98 = new GunShape
    {
        Barrel = Vector3.back, Top = Vector3.up, IsLong = true,
        Muzzle = new Vector3(0f, 0.038f, -0.845f),
        GripTop = new Vector3(0f, 0.005f, -0.035f),
        GripBottom = new Vector3(0f, -0.045f, 0.03f),
        GripHalfDepth = 0.024f, GripHalfWidth = 0.017f,
        Trigger = new Vector3(0f, -0.028f, -0.1f),
        ThumbRest = new Vector3(0.022f, 0.008f, -0.06f),
        Support = new Vector3(0f, 0f, -0.36f),
        Butt = new Vector3(0f, -0.05f, 0.23f),
        Magazine = new Vector3(0f, 0.05f, -0.15f),
        Scale = 31.7058824f * PrefabUnit, Tilt = 36f,
    }.FromMetres();

    private GunShape shape = OldPistol;

    // Parmağın yarı kalınlığı (metre)
    private const float FingerRadius = 0.0085f;

    private const float RaiseTime = 0.22f;
    private const float LowerTime = 0.4f;

    private ActorPhysicsRig rig;
    private ArmReach arms;
    private Transform gun;
    private Vector3 target;
    private bool wantsAim;
    private float weight;
    private float ready;
    private float readyUntil;
    private float recoil;
    private float recoilVelocity;

    // 9 gövde ve kol kemiği, sonra her elde 5 parmağın üçer boğumu
    private readonly Transform[] changed = new Transform[BodyBones + 30];
    private readonly Quaternion[] saved = new Quaternion[BodyBones + 30];
    private const int BodyBones = 9;

    // Parmak boğumlarının bükülmesi: başparmak, işaret (tetikte), orta, yüzük, serçe
    private static readonly float[] SupportCurl = { 8f, 12f, 15f, 42f, 55f, 30f, 46f, 58f, 30f, 50f, 60f, 32f, 54f, 62f, 34f };
    private static readonly float[] FistCurl = { 38f, 45f, 55f, 68f, 95f, 60f, 70f, 98f, 62f, 72f, 98f, 62f, 74f, 98f, 62f };
    private static readonly float[] RelaxedCurl = { 6f, 12f, 12f, 14f, 22f, 14f, 20f, 28f, 16f, 25f, 32f, 18f, 30f, 36f, 20f };
    // Sağ el parmaklarının silahı kavrarkenki dönüşleri; silah ele verilirken bir kez hesaplanır
    private readonly Quaternion[] grip = new Quaternion[15];
    private readonly Quaternion[] straightened = new Quaternion[3];
    private bool isApplied;

    public bool IsOnTarget => arms == null || gun != null && weight > 0.95f;
    public Transform Gun => gun;

    // Elindeki silahın dosyası; boss tabancasında yoktur
    public GunScriptableObject Weapon { get; private set; }
    public bool IsLong => gun != null && shape.IsLong;
    public bool IsReloading => reload < 1f;

    // Silahsız ellerin yumruk olma payı (0-1); dövüşürken EnemyMelee verir
    public float Fists { get; set; }

    private Vector3 GripCenter => gun.TransformPoint((shape.GripTop + shape.GripBottom) * 0.5f);

    public Vector3 Muzzle => gun.TransformPoint(shape.Muzzle);

    public void Initialize(ActorPhysicsRig owner, GameObject pistolModel)
    {
        rig = owner;
        arms = rig.Arms;
        if (arms == null || arms.Hand(false) == null || arms.Hand(true) == null)
        {
            arms = null;
            return;
        }

        HumanBodyBones[] bones =
        {
            HumanBodyBones.Spine,
            HumanBodyBones.Chest,
            HumanBodyBones.UpperChest,
            HumanBodyBones.LeftUpperArm,
            HumanBodyBones.LeftLowerArm,
            HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm,
            HumanBodyBones.RightLowerArm,
            HumanBodyBones.RightHand,
        };
        for (int i = 0; i < bones.Length; i++)
            changed[i] = arms.Bone(bones[i]);

        for (int side = 0; side < 2; side++)
        {
            HumanBodyBones first = side == 0 ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal;
            for (int i = 0; i < 15; i++)
                changed[BodyBones + side * 15 + i] = arms.Bone(first + i);
        }

        MeasureTips();
        for (int i = 0; i < bindFingers.Length; i++)
            if (changed[BodyBones + i] != null)
                bindFingers[i] = changed[BodyBones + i].localRotation;
        if (pistolModel != null)
            TakeGun(pistolModel);
        rig.PoseReady += Apply;
        rig.PoseRestored += Restore;
    }

    private void OnDestroy()
    {
        if (rig == null)
            return;
        rig.PoseReady -= Apply;
        rig.PoseRestored -= Restore;
    }

    private readonly Quaternion[] bindFingers = new Quaternion[30];

    // Eline silah verir; eldeki yok olur. weapon null ise silahsız kalır.
    public void Give(GunScriptableObject weapon)
    {
        if (arms == null)
            return;
        bool wasApplied = isApplied;
        if (wasApplied)
            Restore();
        if (gun != null)
        {
            gun.gameObject.SetActive(false);
            Destroy(gun.gameObject);
        }
        Drop();
        if (weapon == null || weapon.ModelPrefab == null)
            return;
        shape = ShapeOf(weapon.Type);
        PutInHand(weapon.ModelPrefab);
        Weapon = weapon;
        StripPlayerParts(gun.gameObject);
        if (gun.Find("Muzzle") is Transform muzzle && !IsKnown(weapon.Type))
            shape.Muzzle = gun.InverseTransformPoint(muzzle.position);
    }

    private static bool IsKnown(GunType type) =>
        type == GunType.G18 || type == GunType.Rifle || type == GunType.Shotgun || type == GunType.Kar98 || type == GunType.M1911;

    private static GunShape ShapeOf(GunType type)
    {
        switch (type)
        {
            case GunType.Rifle:
                return Rifle;
            case GunType.Shotgun:
                return Shotgun;
            case GunType.Kar98:
                return Kar98;
            case GunType.G18:
                return G18;
            default:
                return M1911;
        }
    }

    // Silah prefabı oyuncu için hazırlandı: sürgü düzeneği, ışık ve ses düşmanın elinde çalışmasın
    private static void StripPlayerParts(GameObject model)
    {
        GunPickup.StripModel(model);
        foreach (Light part in model.GetComponentsInChildren<Light>(true))
            part.enabled = false;
        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
            if (System.Array.IndexOf(LooseParts, part.name) >= 0)
                part.gameObject.SetActive(false);
    }

    // Reload sırasında görünen boş kovan ve fişekler
    private static readonly string[] LooseParts =
    {
        "Rifle Bullet", "Ammunition Strip", "Rifle Bullet Shell Casing", "SightDot",
    };

    // Elde hazır silah yoksa verilir; varsa eldeki kullanılır
    private void TakeGun(GameObject pistolModel)
    {
        foreach (Transform child in arms.Hand(false))
            if (child.name == "pistol")
                gun = child;
        shape = gun == null && pistolModel.name.StartsWith("M1911") ? M1911 : OldPistol;
        PutInHand(gun == null ? pistolModel : null);
    }

    private void PutInHand(GameObject model)
    {
        Transform hand = arms.Hand(false);
        // Kavrama, parmakların ilk halinden hesaplanır; o anki animasyon sonucu değiştirmesin
        for (int i = 0; i < 15; i++)
            if (changed[BodyBones + 15 + i] != null)
                changed[BodyBones + 15 + i].localRotation = bindFingers[15 + i];
        if (model != null)
        {
            gun = Instantiate(model, hand).transform;
            gun.name = "pistol";
        }

        // Kabza avuca oturur, namlu parmakların, silahın üstü başparmağın yönünde
        Transform finger = arms.Finger(false);
        Vector3 along = finger != null ? (finger.position - hand.position).normalized : hand.right;
        Vector3 palm = arms.PalmFacing(false);
        Vector3 top = Vector3.Cross(palm, along).normalized;
        float reach = finger != null ? Vector3.Distance(finger.position, hand.position) : 0.09f;
        // Parmaklar kabzaya dik sarılır, kabza da namluya eğik durur: namlu parmaklardan biraz yukarı bakar
        float tilt = shape.Tilt * Mathf.Deg2Rad;
        Vector3 barrel = (along * Mathf.Cos(tilt) + top * Mathf.Sin(tilt)).normalized;
        gun.rotation = Quaternion.LookRotation(barrel, Vector3.Cross(palm, barrel)) * Quaternion.Inverse(Quaternion.LookRotation(shape.Barrel, shape.Top));
        gun.localScale = Vector3.one * (shape.Scale / Mathf.Max(0.0001f, hand.lossyScale.x));
        Vector3 held = GripCenter - gun.position;
        // Kalın kabza avucu aynı yerde bırakır, silah parmaklara doğru kayar
        float deeper = (shape.GripHalfDepth - OldPistol.GripHalfDepth * OldPistol.Scale / shape.Scale) * shape.Scale;
        float wider = (shape.GripHalfWidth - OldPistol.GripHalfWidth * OldPistol.Scale / shape.Scale) * shape.Scale;
        // Uzun kabzada el yukarıdan, tetik korkuluğunun hemen altından tutar
        float taller = (shape.GripTop - shape.GripBottom).magnitude * shape.Scale
            - (OldPistol.GripTop - OldPistol.GripBottom).magnitude * OldPistol.Scale;
        gun.position = hand.position
            + along * (reach * 0.78f + deeper * 0.5f)
            + palm * (reach * 0.33f + wider)
            + top * (reach * 0.14f - taller * 0.35f)
            - held;
        SolveGrip();
    }

    // Orta, yüzük ve serçe parmak kabzaya değene kadar kapanır; işaret parmağı tetiğe, başparmak silahın yanına uzanır
    private void SolveGrip()
    {
        int start = BodyBones + 15;
        for (int finger = 0; finger < 5; finger++)
        {
            if (changed[start + finger * 3 + 2] == null)
                continue;
            if (finger == 0)
                Touch(start, gun.TransformPoint(shape.ThumbRest));
            else if (finger == 1)
                Touch(start + 3, gun.TransformPoint(shape.Trigger) + gun.TransformDirection(shape.Barrel) * FingerRadius);
            else
                Wrap(false, finger, FingerRadius, 1f);
        }
        for (int i = 0; i < grip.Length; i++)
            grip[i] = changed[start + i] != null ? changed[start + i].localRotation : Quaternion.identity;
    }

    // Parmağı düz uzatır, sonra her boğumu kabzaya değene kadar büker
    private void Wrap(bool left, int finger, float gap, float blend)
    {
        int start = BodyBones + (left ? 0 : 15) + finger * 3;
        if (changed[start + 2] == null)
            return;
        for (int joint = 0; joint < 3; joint++)
            straightened[joint] = changed[start + joint].localRotation;
        Vector3 palm = arms.PalmFacing(left);
        Vector3 along = Vector3.ProjectOnPlane(arms.Finger(left).position - arms.Hand(left).position, palm).normalized;
        Vector3 axis = Vector3.Cross(along, palm).normalized;
        for (int joint = 0; joint < 3; joint++)
            changed[start + joint].rotation =
                Quaternion.FromToRotation(End(start, joint) - changed[start + joint].position, along)
                * changed[start + joint].rotation;
        for (int joint = 0; joint < 3; joint++)
        {
            // Kabzanın altında boşa kalan parmak yanındakiyle birlikte kapanır
            float limit = joint == 0 ? 85f : joint == 1 ? 105f : 65f;
            if (finger > 2)
                limit = Mathf.Min(limit, wrapped[joint] + 8f);
            // Kısa kabzada sağ serçe parmak boşta kalır, yumruk gibi kapanır
            bool isFree = !left && finger == 4 && (shape.GripTop - shape.GripBottom).magnitude * shape.Scale < 0.07f;
            if (isFree)
                limit = joint == 0 ? 68f : joint == 1 ? 84f : 45f;
            float angle = 0f;
            for (; angle < limit && (isFree || !Touches(start, joint, gap)); angle += CurlStep)
                changed[start + joint].rotation = Quaternion.AngleAxis(CurlStep, axis) * changed[start + joint].rotation;
            wrapped[joint] = angle;
        }
        for (int joint = 0; joint < 3 && blend < 1f; joint++)
            changed[start + joint].localRotation = Quaternion.Slerp(straightened[joint], changed[start + joint].localRotation, blend);
    }

    private const float CurlStep = 4f;
    private readonly float[] wrapped = new float[3];

    private bool Touches(int start, int joint, float gap)
    {
        Vector3 from = changed[start + joint].position;
        Vector3 to = End(start, joint);
        Vector3 top = gun.TransformPoint(shape.GripTop);
        Vector3 bottom = gun.TransformPoint(shape.GripBottom);
        Vector3 axis = (top - bottom).normalized;
        Vector3 side = gun.TransformDirection(Vector3.Cross(shape.Top, shape.Barrel)).normalized;
        Vector3 front = Vector3.Cross(side, axis);
        float scale = gun.lossyScale.x;
        float length = Vector3.Distance(top, bottom) * 0.5f + 0.05f;
        for (int i = 1; i <= 4; i++)
        {
            Vector3 point = Vector3.Lerp(from, to, i * 0.25f) - (top + bottom) * 0.5f;
            float x = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(point, front)) - shape.GripHalfDepth * scale);
            float y = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(point, side)) - shape.GripHalfWidth * scale);
            float z = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(point, axis)) - length);
            if (x * x + y * y + z * z < gap * gap)
                return true;
        }
        return false;
    }

    // Parmak ucunu noktaya götürür; boğumlar doğal sınırlarını aşmaz
    private void Touch(int start, Vector3 point)
    {
        for (int joint = 0; joint < 3; joint++)
            straightened[joint] = changed[start + joint].localRotation;
        for (int pass = 0; pass < 14; pass++)
            for (int joint = 2; joint >= 0; joint--)
            {
                Transform bone = changed[start + joint];
                bone.rotation = Quaternion.FromToRotation(End(start, 2) - bone.position, point - bone.position) * bone.rotation;
                bone.localRotation = Quaternion.RotateTowards(straightened[joint], bone.localRotation, joint == 0 ? 50f : 60f);
            }
    }

    // Boğumun ucu; son boğumun ucunda kemik yoktur, yeri bir önceki boğumdan bulunur
    private Vector3 End(int start, int joint)
    {
        return joint < 2
            ? changed[start + joint + 1].position
            : changed[start + 2].TransformPoint(tips[(start - BodyBones) / 3]);
    }

    private readonly Vector3[] tips = new Vector3[10];

    private void MeasureTips()
    {
        for (int finger = 0; finger < tips.Length; finger++)
        {
            Transform middle = changed[BodyBones + finger * 3 + 1];
            Transform last = changed[BodyBones + finger * 3 + 2];
            if (middle != null && last != null)
                tips[finger] = last.InverseTransformPoint(last.position + (last.position - middle.position) * 0.85f);
        }
    }

    // Vücudun hangi noktaya nişan alacağı; her karede çağrılır
    public void AimAt(Vector3 point)
    {
        target = point;
        wantsAim = true;
    }

    // Koşarken silahı iki elle göğsünün önünde, namlu yere dönük taşır; koştuğu her karede çağrılır
    public void CarryReady()
    {
        readyUntil = Time.time + 0.15f;
    }

    public void Lower()
    {
        wantsAim = false;
    }

    // Silah kopan kolla birlikte gittiyse artık nişan alınmaz
    public void Drop()
    {
        gun = null;
        Weapon = null;
        wantsAim = false;
        weight = 0f;
        reload = 1f;
        throwing = 0f;
    }

    private float reload = 1f; // 0 başı, 1 bitti
    private float reloadTime = 2f;
    private float throwing; // 0 yok, 1 silah başın arkasında

    // Sol el şarjöre gider, belinden yenisini alır, takar
    public void Reload(float seconds)
    {
        reload = 0f;
        reloadTime = Mathf.Max(0.5f, seconds);
    }

    public void StopReload()
    {
        reload = 1f;
    }

    // Fırlatmadan önce silahı omzunun arkasına kaldırır; her karede çağrılır
    public void WindUpThrow(float share)
    {
        throwing = Mathf.Clamp01(share);
    }

    // Düşerken içinde kalan mermi; EnemyController verir
    public int ClipLeft { get; set; }
    public int SpareLeft { get; set; }

    // Silah elden fırlar ve yere düşer
    public GameObject LoseGun(Vector3 velocity)
    {
        if (gun == null)
            return null;
        Transform lost = gun;
        GunScriptableObject weapon = Weapon;
        Drop();
        lost.SetParent(null, true);
        BoxCollider box = lost.gameObject.AddComponent<BoxCollider>();
        Vector3 grip = (shape.GripTop + shape.GripBottom) * 0.5f;
        Vector3 back = shape.IsLong ? shape.Butt : grip;
        box.center = (shape.Muzzle + back) * 0.5f;
        box.size = Vector3.Max(Abs(shape.Muzzle - back), Vector3.one * (0.035f / shape.Scale));
        // Kemik katmanı: ne oyuncuya ne düşmana takılır, yere düşer
        lost.gameObject.layer = 10;
        Rigidbody body = lost.gameObject.AddComponent<Rigidbody>();
        body.mass = shape.IsLong ? 3f : 1f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearVelocity = velocity;
        body.angularVelocity = Random.insideUnitSphere * 12f;
        if (weapon == null)
        {
            Destroy(lost.gameObject, 40f);
            return lost.gameObject;
        }
        // Oyuncu yerden alabilir. Önce silah yazılır, mermi sayıları onun şarjörüne göre sınırlanır
        lost.name = weapon.name + " (düşen)";
        GunPickup pickup = lost.gameObject.AddComponent<GunPickup>();
        pickup.Gun = weapon;
        pickup.CurrentClipAmmo = ClipLeft;
        pickup.CurrentAmmo = SpareLeft;
        return lost.gameObject;
    }

    private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    public void Kick()
    {
        recoilVelocity = Mathf.Min(recoilVelocity + 40f, 45f);
    }

    private void Restore()
    {
        if (!isApplied)
            return;
        isApplied = false;
        for (int i = 0; i < changed.Length; i++)
            if (changed[i] != null)
                changed[i].localRotation = saved[i];
    }

    private void Apply()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        weight = Mathf.MoveTowards(weight, wantsAim ? 1f : 0f, dt / (wantsAim ? RaiseTime : LowerTime));
        // Koşudan nişana geçerken silah yerinden kalkar, önce yanına inmez
        // Uzun silah tek elde sarkmaz, hep iki elle taşınır
        bool isReady = Time.time < readyUntil || IsLong || reload < 1f || throwing > 0f || wantsAim && weight < 1f && ready > 0f;
        if (reload < 1f)
            reload = Mathf.Min(1f, reload + dt / reloadTime);
        ready = Mathf.MoveTowards(ready, isReady ? 1f : 0f, dt / (isReady ? 0.3f : LowerTime));
        for (int i = 0; i < 4; i++)
        {
            recoilVelocity += (-recoil * 260f - recoilVelocity * 24f) * dt * 0.25f;
            recoil += recoilVelocity * dt * 0.25f;
        }
        if (gun == null && Fists <= 0f)
            return;

        for (int i = 0; i < changed.Length; i++)
            if (changed[i] != null)
                saved[i] = changed[i].localRotation;
        isApplied = true;
        if (gun == null)
        {
            Curl(true, RelaxedCurl, FistCurl, Fists);
            Curl(false, RelaxedCurl, FistCurl, Fists);
            LockThumb(true);
            LockThumb(false);
            return;
        }

        float blend = Mathf.SmoothStep(0f, 1f, weight);
        float hold = Mathf.Max(blend, Mathf.SmoothStep(0f, 1f, ready));
        if (hold > 0f)
            Aim(hold, blend / hold);
        blend = hold;
        for (int i = 0; i < grip.Length; i++)
            if (changed[BodyBones + 15 + i] != null)
                changed[BodyBones + 15 + i].localRotation = grip[i];
        if (blend > 0f)
            Curl(true, RelaxedCurl, SupportCurl, blend * supportHold);
        else
            Curl(true, RelaxedCurl, FistCurl, Fists);
        // Sol elin parmakları sağ elin parmaklarının üstüne kapanır
        if (blend > 0f && supportHold > 0.6f && !shape.IsLong)
        {
            for (int finger = 1; finger < 5; finger++)
                Wrap(true, finger, FingerRadius * 2.1f, blend);
            RestLeftThumb(blend);
        }
    }

    // Sol başparmak, sağ başparmağın altından namlu boyunca ileri uzanır
    private void RestLeftThumb(float blend)
    {
        if (changed[BodyBones + 2] == null)
            return;
        Vector3 barrel = gun.TransformDirection(shape.Barrel), top = gun.TransformDirection(shape.Top);
        Vector3 left = Vector3.Cross(barrel, top);
        Touch(BodyBones, gun.TransformPoint(shape.ThumbRest) + barrel * 0.025f - top * 0.02f + left * 0.008f);
        for (int joint = 0; joint < 3; joint++)
            changed[BodyBones + joint].localRotation =
                Quaternion.Slerp(straightened[joint], changed[BodyBones + joint].localRotation, blend);
    }

    // Yumrukta başparmak boşta sarkmaz, kapanmış işaret ve orta parmağın üstüne biner
    private void LockThumb(bool left)
    {
        int start = BodyBones + (left ? 0 : 15);
        Vector3 palm = arms.PalmFacing(left);
        for (int joint = 0; joint < 9; joint++)
            if (changed[start + joint] == null)
                return;
        Vector3 index = (changed[start + 4].position + changed[start + 5].position) * 0.5f;
        Vector3 middle = (changed[start + 7].position + changed[start + 8].position) * 0.5f;
        Touch(start, Vector3.Lerp(index, middle, 0.6f) + palm * (FingerRadius * 2.2f));
        for (int joint = 0; joint < 3; joint++)
            changed[start + joint].localRotation =
                Quaternion.Slerp(straightened[joint], changed[start + joint].localRotation, Fists);
    }

    // Parmakları elin düz halinden başlayarak avuca doğru büker; alttaki klipte parmaklar nasıl olursa olsun
    private void Curl(bool left, float[] from, float[] to, float blend)
    {
        Transform hand = arms.Hand(left);
        Transform middle = arms.Finger(left);
        Vector3 palm = arms.PalmFacing(left);
        if (middle == null || palm == Vector3.zero)
            return;
        Vector3 along = Vector3.ProjectOnPlane(middle.position - hand.position, palm).normalized;
        int start = BodyBones + (left ? 0 : 15);
        for (int finger = 0; finger < 5; finger++)
        {
            Transform knuckle = changed[start + finger * 3];
            if (knuckle == null)
                continue;
            // Başparmak yandan gelir, ötekiler avuca kapanır
            Vector3 straight = along;
            if (finger == 0)
            {
                Vector3 outward = Vector3.ProjectOnPlane(knuckle.position - hand.position, palm);
                outward = Vector3.ProjectOnPlane(outward, along).normalized;
                straight = (along + outward * 0.35f + palm * 0.45f).normalized;
            }
            Vector3 axis = Vector3.Cross(straight, palm).normalized;
            float angle = 0f;
            for (int joint = 0; joint < 3; joint++)
            {
                Transform bone = changed[start + finger * 3 + joint];
                if (bone == null)
                    break;
                float bend = Mathf.Lerp(from[finger * 3 + joint], to[finger * 3 + joint], blend);
                angle += bend;
                Transform next = joint < 2 ? changed[start + finger * 3 + joint + 1] : null;
                if (next != null)
                    bone.rotation =
                        Quaternion.FromToRotation(next.position - bone.position, Quaternion.AngleAxis(angle, axis) * straight)
                        * bone.rotation;
                else
                    bone.rotation = Quaternion.AngleAxis(bend * 0.6f, axis) * bone.rotation;
            }
        }
    }

    // Reload sırasında silahın göğse çekilme payı ve sol elin kundakta kalma payı
    private float reloadPose;
    private float supportHold = 1f;

    private static float Between(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

    // blend: kolların silaha uyması, aimed: göğüs önünde taşımadan (0) nişana (1) geçiş
    private void Aim(float blend, float aimed)
    {
        Transform leftShoulder = arms.Bone(HumanBodyBones.LeftUpperArm);
        Transform rightShoulder = arms.Bone(HumanBodyBones.RightUpperArm);
        Vector3 up = transform.up;
        Vector3 toTarget = target - (leftShoulder.position + rightShoulder.position) * 0.5f;
        Vector3 flat = Vector3.ProjectOnPlane(toTarget, up);
        reloadPose = reload < 1f ? Mathf.Min(Between(0f, 0.12f, reload), 1f - Between(0.86f, 1f, reload)) : 0f;
        aimed *= 1f - reloadPose;
        if (aimed <= 0f || flat.sqrMagnitude < 0.01f)
        {
            aimed = 0f;
            toTarget = flat = transform.forward;
        }

        // Omuzlar hedefe döner, gövde silahın ağırlığına karşı hafif öne yaslanır.
        // Koşarken omuzlar adımla biraz salınır, yalnız fazlası alınır.
        // Uzun silahta gövde yan durur: sol omuz önde, dipçik sağ omuzda
        Vector3 shoulders = Vector3.ProjectOnPlane(rightShoulder.position - leftShoulder.position, up);
        float yaw = Vector3.SignedAngle(Vector3.Cross(shoulders, up), flat, up);
        if (shape.IsLong)
            yaw += Mathf.Lerp(12f, BladedStance, aimed);
        yaw = Mathf.Clamp(yaw, -65f, 65f) * Mathf.Lerp(0.6f, 1f, aimed);
        float pitch = Mathf.Clamp(Mathf.Atan2(-Vector3.Dot(toTarget, up), flat.magnitude) * Mathf.Rad2Deg, -40f, 40f);
        Vector3 side = Vector3.Cross(up, flat.normalized);
        for (int i = 0; i < 3; i++)
        {
            if (changed[i] == null)
                continue;
            changed[i].rotation =
                Quaternion.AngleAxis(yaw / 3f * blend, up)
                * Quaternion.AngleAxis((9f + pitch * 0.4f - recoil * 5f) / 3f * blend * aimed, side)
                * changed[i].rotation;
        }

        Vector3 center = (leftShoulder.position + rightShoulder.position) * 0.5f;
        Vector3 aim = aimed > 0f ? (target - center).normalized : flat.normalized;
        float unit = arms.Length / 0.44f;

        Vector3 facing = Vector3.Cross(Vector3.ProjectOnPlane(rightShoulder.position - leftShoulder.position, up), up).normalized;
        if (shape.IsLong)
            facing = Vector3.Slerp(facing, flat.normalized, 0.7f).normalized;
        Vector3 across = Vector3.Cross(up, facing);
        side = Vector3.Cross(up, aim).normalized;
        Vector3 top = Vector3.Cross(aim, side);

        Vector3 grip;
        Vector3 barrel;
        Vector3 carryGrip;
        Vector3 carryBarrel;
        if (shape.IsLong)
        {
            // Dipçik sağ omuz çukurunda, silah yanağın altında; tepme omuzdan geriye iter
            Vector3 butt = rightShoulder.position + aim * ((0.07f - recoil * 0.035f) * unit) + top * (0.005f * unit) - side * (0.055f * unit);
            barrel = Quaternion.AngleAxis(-recoil * 5f, side) * (target - butt).normalized;
            if (aimed <= 0f)
                barrel = aim;
            grip = butt + barrel * ButtToGrip() + top * (GripDrop() - 0.01f * unit);

            // Taşırken silah gövdenin önünde çapraz, namlu sola ve yere bakar
            carryBarrel = Quaternion.AngleAxis(-48f, up) * Quaternion.AngleAxis(32f, across) * facing;
            carryGrip = center + facing * (0.2f * unit) - up * (0.27f * unit) + across * (0.13f * unit);
        }
        else
        {
            // Tepme: silah geriye ve yukarıya kalkar
            grip = center
                + aim * ((0.41f - recoil * 0.05f) * unit)
                + top * ((0.03f + recoil * 0.03f) * unit)
                + side * (0.02f * unit);
            barrel = Quaternion.AngleAxis(-recoil * 13f, side) * aim;

            // Taşırken silah göğsün önünde, omuzların baktığı yönde; namlu öne ve aşağı bakar
            carryBarrel = Quaternion.AngleAxis(-12f, up) * Quaternion.AngleAxis(38f, across) * facing;
            carryGrip = center + facing * (0.29f * unit) - up * (0.2f * unit) + across * (0.03f * unit);
        }

        grip = Vector3.Lerp(carryGrip, grip, aimed);
        barrel = Vector3.Slerp(carryBarrel, barrel, aimed).normalized;
        float roll = 0f;
        if (reloadPose > 0f)
        {
            // Silah göğse çekilir, namlu biraz yukarı, şarjör yuvası sola döner; takarken sarsılır
            float push = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0.58f, 0.7f, reload)) * 0.02f;
            Vector3 near = center + facing * ((shape.IsLong ? 0.2f : 0.3f) * unit) - up * ((shape.IsLong ? 0.17f : 0.1f) * unit - push) + across * ((shape.IsLong ? 0.12f : 0.04f) * unit);
            grip = Vector3.Lerp(grip, near, reloadPose);
            barrel = Vector3.Slerp(barrel, Quaternion.AngleAxis(-22f, up) * Quaternion.AngleAxis(-14f, across) * facing, reloadPose).normalized;
            roll = -24f * reloadPose;
        }
        if (throwing > 0f)
        {
            Vector3 behind = rightShoulder.position + up * (0.2f * unit) - facing * (0.1f * unit) + across * (0.06f * unit);
            grip = Vector3.Lerp(grip, behind, throwing);
            barrel = Vector3.Slerp(barrel, (up - facing * 0.6f).normalized, throwing).normalized;
        }

        side = Vector3.Cross(up, barrel).normalized;
        top = Quaternion.AngleAxis(roll, barrel) * Vector3.Cross(barrel, side);
        side = Vector3.Cross(top, barrel);
        Transform hand = arms.Hand(false);
        Quaternion gunRotation =
            Quaternion.LookRotation(barrel, top) * Quaternion.Inverse(Quaternion.LookRotation(shape.Barrel, shape.Top));
        Quaternion handRotation = gunRotation * Quaternion.Inverse(gun.localRotation);
        Vector3 gripInHand = handRotation * (Quaternion.Inverse(hand.rotation) * (GripCenter - hand.position));
        arms.Hold(false, grip, handRotation, gripInHand, side * (shape.IsLong ? 0.9f : 0.55f) - top, blend);
        PlaceSupportHand(side, top, barrel, facing, up, unit, blend);
    }

    private const float BladedStance = 32f;

    // Dipçikten kabzaya uzaklık, namlu boyunca ve yukarı (metre)
    private float ButtToGrip() => Vector3.Dot((shape.GripTop + shape.GripBottom) * 0.5f - shape.Butt, shape.Barrel) * shape.Scale;

    private float GripDrop() => Vector3.Dot((shape.GripTop + shape.GripBottom) * 0.5f - shape.Butt, shape.Top) * shape.Scale;

    // Sol el: tabancada kabzayı alttan ve yandan kavrar, uzun silahta kundağı alttan tutar; doldururken şarjöre gider
    private void PlaceSupportHand(Vector3 side, Vector3 top, Vector3 barrel, Vector3 facing, Vector3 up, float unit, float blend)
    {
        Vector3 goal, elbow, palm;
        if (shape.IsLong)
        {
            goal = gun.TransformPoint(shape.Support) - top * (0.02f * unit);
            elbow = -side * 0.5f - top;
            palm = (top + side * 0.35f).normalized;
        }
        else
        {
            goal = GripCenter - top * (0.035f * unit) - side * (0.034f * unit + shape.GripHalfWidth * shape.Scale);
            elbow = -side * 0.55f - top;
            palm = (side + top * 0.4f).normalized;
        }

        supportHold = 1f - Between(0f, 0.6f, throwing);
        if (reload < 1f)
        {
            Transform thigh = arms.Bone(HumanBodyBones.LeftUpperLeg);
            Vector3 belt = thigh != null
                ? thigh.position + up * (0.1f * unit) + facing * (0.09f * unit) - Vector3.Cross(up, facing) * (0.07f * unit)
                : transform.position + up * 0.95f;
            Vector3 magazine = gun.TransformPoint(shape.Magazine) - side * (0.02f * unit);
            // Kundaktan şarjöre, şarjörden bele, belden şarjöre, sonra yine kundağa
            float leave = Between(0.04f, 0.16f, reload) - Between(0.78f, 0.96f, reload);
            float atBelt = Between(0.2f, 0.36f, reload) - Between(0.42f, 0.58f, reload);
            goal = Vector3.Lerp(goal, Vector3.Lerp(magazine, belt, atBelt), leave);
            palm = Vector3.Slerp(palm, Vector3.Slerp((top + side).normalized, (side - facing * 0.4f).normalized, atBelt), leave).normalized;
            elbow = Vector3.Slerp(elbow.normalized, (-side - facing * 0.4f - up * 0.4f).normalized, leave);
            supportHold = Mathf.Min(supportHold, 1f - leave * 0.6f);
        }
        arms.Reach(true, goal, elbow, palm, blend * (1f - Between(0f, 0.6f, throwing)));
    }
}
