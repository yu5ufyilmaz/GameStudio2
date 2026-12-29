using Gelibolu.Actors;
using UnityEngine;

// Düşmanın silahını oyuncuya doğrultur ve her atışta tepme verir.
// Hazır ateş animasyonu başka bir duruş için çekildiğinden kollar göğe bakıyor, atışlarla da eş gitmiyordu;
// burada iki el silahta, namlu hedefte durur. EnemyReactions gövdeyi kurunca ekler.
[DisallowMultipleComponent]
public class EnemyAim : MonoBehaviour
{
    // pistol.fbx: namlu +x, üst +z, kabza başlangıç noktasında
    private static readonly Vector3 BarrelAxis = Vector3.right;
    private static readonly Vector3 TopAxis = Vector3.forward;
    private static readonly Vector3 MuzzlePoint = new Vector3(0.113f, 0f, 0.023f);
    private const float ModelLength = 0.123f;

    // Oyundaki tabancanın boyu (metre)
    private const float PistolLength = 0.23f;

    private const float RaiseTime = 0.22f;
    private const float LowerTime = 0.4f;

    private ActorPhysicsRig rig;
    private ArmReach arms;
    private Transform gun;
    private Vector3 target;
    private bool wantsAim;
    private float weight;
    private float recoil;
    private float recoilVelocity;

    private readonly Transform[] changed = new Transform[9];
    private readonly Quaternion[] saved = new Quaternion[9];
    private bool isApplied;

    public bool IsOnTarget => arms == null || weight > 0.95f;
    public Transform Gun => gun;

    public Vector3 Muzzle => gun.TransformPoint(MuzzlePoint);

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

    // Elde hazır silah yoksa verilir; varsa eldeki kullanılır
    private void TakeGun(GameObject pistolModel)
    {
        Transform hand = arms.Hand(false);
        foreach (Transform child in hand)
            if (child.name == "pistol")
                gun = child;
        if (gun == null && pistolModel != null)
        {
            gun = Instantiate(pistolModel, hand).transform;
            gun.name = "pistol";
        }
        if (gun == null)
            return;

        // Kabza avuca oturur, namlu parmakların, silahın üstü başparmağın yönünde
        Transform finger = arms.Finger(false);
        Vector3 along = finger != null ? (finger.position - hand.position).normalized : hand.right;
        Vector3 palm = arms.PalmFacing(false);
        Vector3 top = Vector3.Cross(palm, along).normalized;
        float reach = finger != null ? Vector3.Distance(finger.position, hand.position) : 0.09f;
        gun.rotation = Quaternion.LookRotation(along, top) * Quaternion.Inverse(Quaternion.LookRotation(BarrelAxis, TopAxis));
        gun.position = hand.position + along * (reach * 0.72f) + palm * (reach * 0.3f) + top * (reach * 0.12f);
        gun.localScale = Vector3.one * (PistolLength / ModelLength / Mathf.Max(0.0001f, hand.lossyScale.x));
    }

    // Vücudun hangi noktaya nişan alacağı; her karede çağrılır
    public void AimAt(Vector3 point)
    {
        target = point;
        wantsAim = true;
    }

    public void Lower()
    {
        wantsAim = false;
    }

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
        for (int i = 0; i < 4; i++)
        {
            recoilVelocity += (-recoil * 260f - recoilVelocity * 24f) * dt * 0.25f;
            recoil += recoilVelocity * dt * 0.25f;
        }
        if (weight <= 0f || gun == null)
            return;

        for (int i = 0; i < changed.Length; i++)
            if (changed[i] != null)
                saved[i] = changed[i].localRotation;
        isApplied = true;

        float blend = Mathf.SmoothStep(0f, 1f, weight);
        Transform leftShoulder = arms.Bone(HumanBodyBones.LeftUpperArm);
        Transform rightShoulder = arms.Bone(HumanBodyBones.RightUpperArm);
        Vector3 up = transform.up;
        Vector3 toTarget = target - (leftShoulder.position + rightShoulder.position) * 0.5f;
        Vector3 flat = Vector3.ProjectOnPlane(toTarget, up);
        if (flat.sqrMagnitude < 0.01f)
            return;

        // Omuzlar hedefe döner, gövde silahın ağırlığına karşı hafif öne yaslanır
        Vector3 shoulders = Vector3.ProjectOnPlane(rightShoulder.position - leftShoulder.position, up);
        float yaw = Mathf.Clamp(Vector3.SignedAngle(Vector3.Cross(shoulders, up), flat, up), -55f, 55f);
        float pitch = Mathf.Clamp(Mathf.Atan2(-Vector3.Dot(toTarget, up), flat.magnitude) * Mathf.Rad2Deg, -40f, 40f);
        Vector3 side = Vector3.Cross(up, flat.normalized);
        for (int i = 0; i < 3; i++)
        {
            if (changed[i] == null)
                continue;
            changed[i].rotation =
                Quaternion.AngleAxis(yaw / 3f * blend, up)
                * Quaternion.AngleAxis((9f + pitch * 0.4f - recoil * 5f) / 3f * blend, side)
                * changed[i].rotation;
        }

        Vector3 center = (leftShoulder.position + rightShoulder.position) * 0.5f;
        Vector3 aim = (target - center).normalized;
        side = Vector3.Cross(up, aim).normalized;
        Vector3 top = Vector3.Cross(aim, side);
        float unit = arms.Length / 0.44f;

        // Tepme: silah geriye ve yukarıya kalkar
        Vector3 grip = center
            + aim * ((0.41f - recoil * 0.05f) * unit)
            + top * ((0.03f + recoil * 0.03f) * unit)
            + side * (0.02f * unit);
        Vector3 barrel = Quaternion.AngleAxis(-recoil * 13f, side) * aim;
        Transform hand = arms.Hand(false);
        Quaternion gunRotation =
            Quaternion.LookRotation(barrel, top) * Quaternion.Inverse(Quaternion.LookRotation(BarrelAxis, TopAxis));
        Quaternion handRotation = gunRotation * Quaternion.Inverse(gun.localRotation);
        Vector3 gripInHand = handRotation * (Quaternion.Inverse(hand.rotation) * (gun.position - hand.position));
        arms.Hold(false, grip, handRotation, gripInHand, side * 0.55f - top, blend);

        // Sol el kabzayı alttan ve yandan kavrar
        arms.Reach(true, gun.position - top * (0.035f * unit) - side * (0.03f * unit), -side * 0.55f - top, (side + top * 0.4f).normalized, blend);
    }
}
