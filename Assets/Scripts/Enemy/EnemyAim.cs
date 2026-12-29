using Gelibolu.Actors;
using UnityEngine;

// Düşmanın silahını oyuncuya doğrultur ve her atışta tepme verir.
// Hazır ateş animasyonu başka bir duruş için çekildiğinden kollar göğe bakıyor, atışlarla da eş gitmiyordu;
// burada iki el silahta, namlu hedefte durur. Nişan almadığı sürece silah, yürüyüşle salınan sağ elde taşınır.
// EnemyReactions gövdeyi kurunca ekler.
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

    // 9 gövde ve kol kemiği, sonra her elde 5 parmağın üçer boğumu
    private readonly Transform[] changed = new Transform[BodyBones + 30];
    private readonly Quaternion[] saved = new Quaternion[BodyBones + 30];
    private const int BodyBones = 9;

    // Parmak boğumlarının bükülmesi: başparmak, işaret (tetikte), orta, yüzük, serçe
    private static readonly float[] GripCurl = { 12f, 20f, 25f, 28f, 48f, 30f, 72f, 95f, 55f, 76f, 97f, 55f, 80f, 98f, 55f };
    private static readonly float[] SupportCurl = { 8f, 12f, 15f, 42f, 55f, 30f, 46f, 58f, 30f, 50f, 60f, 32f, 54f, 62f, 34f };
    private static readonly float[] RelaxedCurl = { 6f, 12f, 12f, 14f, 22f, 14f, 20f, 28f, 16f, 25f, 32f, 18f, 30f, 36f, 20f };
    private bool isApplied;

    public bool IsOnTarget => arms == null || gun != null && weight > 0.95f;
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

        for (int side = 0; side < 2; side++)
        {
            HumanBodyBones first = side == 0 ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal;
            for (int i = 0; i < 15; i++)
                changed[BodyBones + side * 15 + i] = arms.Bone(first + i);
        }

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
        gun.position = hand.position + along * (reach * 0.6f) + palm * (reach * 0.3f) + top * (reach * 0.12f);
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

    // Silah kopan kolla birlikte gittiyse artık nişan alınmaz
    public void Drop()
    {
        gun = null;
        wantsAim = false;
        weight = 0f;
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
        if (gun == null)
            return;

        for (int i = 0; i < changed.Length; i++)
            if (changed[i] != null)
                saved[i] = changed[i].localRotation;
        isApplied = true;

        float blend = Mathf.SmoothStep(0f, 1f, weight);
        if (weight > 0f)
            Aim(blend);
        Curl(false, GripCurl, GripCurl, 0f);
        Curl(true, RelaxedCurl, SupportCurl, blend);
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

    private void Aim(float blend)
    {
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
