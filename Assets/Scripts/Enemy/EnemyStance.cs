using Gelibolu.Actors;
using UnityEngine;

// Silahlı düşmanın alt gövdesi: siperde diz çöker ve kapanır, oyuncuya bakarken yana ve geriye gerçekten adım
// atar, köşeden yana eğilir. Ne yapacağını EnemyTactics söyler. EnemyAim'den önce çalışır ki silah,
// alçalan omuzlara göre doğrulsun.
[DisallowMultipleComponent]
public class EnemyStance : MonoBehaviour
{
    private struct Foot
    {
        public Vector3 Point;
        public float Yaw;
        public Vector3 From;
        public float FromYaw;
        public float Step; // 1 yerde
        public Quaternion Rest;
        public float AnkleHeight;
    }

    // Diz çökünce kalçanın alçalması, bacak boyuna oranla
    private const float KneelDrop = 0.5f;
    private const float HideLean = 48f;
    private const float StepTime = 0.24f;
    private const float StepDistance = 0.2f;
    private const float StepTurn = 35f;
    private const float StepHeight = 0.08f;
    private const float PeekLean = 16f;

    // Default, Obstacle, Ground, Probs
    private const int WorldMask = (1 << 0) | (1 << 7) | (1 << 8) | (1 << 16);

    // Ayakların yeri: 0 sol önde, 1 sağ arkada (metre). Çömelince açılır, sağ topuk kalkar
    private static readonly Vector3[] Standing = { new Vector3(-0.11f, 0f, 0.12f), new Vector3(0.13f, 0f, -0.14f) };
    private static readonly Vector3[] Kneeling = { new Vector3(-0.13f, 0f, 0.27f), new Vector3(0.15f, 0f, -0.3f) };

    private ActorPhysicsRig rig;
    private ArmReach arms;
    private Transform hips;
    private Transform[] spine;
    private Transform head;
    private readonly Transform[] bones = new Transform[12];
    private readonly Quaternion[] saved = new Quaternion[12];
    private Vector3 savedHips;
    private readonly Foot[] feet = new Foot[2];
    private float legLength;
    private bool isApplied;
    private bool areFeetPlaced;
    private float crouch;
    private float crouchSpeed;
    private float hide;
    private float lean;
    private float planted;
    private Vector3 lastPosition;
    private Vector3 velocity;

    // 0 ayakta, 1 diz çökmüş
    public float Crouch { get; set; }

    // Siperin arkasında öne kapanır, başını eğer
    public bool IsHiding { get; set; }

    // -1 sola, 1 sağa eğilir
    public float Lean { get; set; }

    // Ayaklar animasyonla değil adım adım yürür: nişan alırken yana ve geriye giderken
    public bool IsStrafing { get; set; }

    // Sendelerken, düşerken ve yumruklaşırken kapanır
    public bool IsOn { get; set; } = true;

    public bool IsActive => crouch > 0.02f || planted > 0.02f || Mathf.Abs(lean) > 0.02f;

    public void Initialize(ActorPhysicsRig owner, Animator animator)
    {
        rig = owner;
        arms = rig.Arms;
        if (arms == null)
            return;
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        spine = System.Array.FindAll(
            new[]
            {
                animator.GetBoneTransform(HumanBodyBones.Spine),
                animator.GetBoneTransform(HumanBodyBones.Chest),
                animator.GetBoneTransform(HumanBodyBones.UpperChest),
            },
            bone => bone != null
        );
        int count = 0;
        bones[count++] = hips;
        foreach (Transform bone in spine)
            bones[count++] = bone;
        bones[count++] = head;
        foreach (HumanBodyBones limb in new[]
        {
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
        })
            bones[count++] = animator.GetBoneTransform(limb);

        legLength =
            Vector3.Distance(
                animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position,
                animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position
            )
            + Vector3.Distance(
                animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position,
                animator.GetBoneTransform(HumanBodyBones.LeftFoot).position
            );
        for (int i = 0; i < 2; i++)
        {
            Transform foot = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            Transform toe = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            Vector3 along = toe != null ? toe.position - foot.position : transform.forward;
            along.y = 0f;
            feet[i].Rest = Quaternion.Inverse(Quaternion.LookRotation(along.normalized)) * foot.rotation;
            feet[i].AnkleHeight = Mathf.Clamp(foot.position.y - transform.position.y, 0.05f, 0.14f);
        }
        rig.PoseReady += Apply;
    }

    private void OnDestroy()
    {
        if (rig == null)
            return;
        rig.PoseReady -= Apply;
        rig.PoseRestored -= Restore;
    }

    // Bırakılan duruşa hemen döner
    public void Reset()
    {
        Crouch = 0f;
        Lean = 0f;
        IsHiding = false;
        IsStrafing = false;
    }

    public void Restore()
    {
        if (!isApplied)
            return;
        isApplied = false;
        hips.localPosition = savedHips;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i] != null)
                bones[i].localRotation = saved[i];
    }

    private void Apply()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        crouch = Mathf.SmoothDamp(crouch, IsOn ? Crouch : 0f, ref crouchSpeed, IsOn ? 0.13f : 0.08f, 6f, Mathf.Max(dt, 0.0001f));
        hide = Mathf.MoveTowards(hide, IsOn && IsHiding ? 1f : 0f, dt / 0.25f);
        lean = Mathf.MoveTowards(lean, IsOn ? Lean : 0f, dt / 0.22f);
        bool plants = IsOn && (IsStrafing || Crouch > 0.6f);
        planted = Mathf.MoveTowards(planted, plants ? 1f : 0f, dt / 0.16f);
        if (dt > 0f)
            velocity = Vector3.Lerp(velocity, (transform.position - lastPosition) / dt, 1f - Mathf.Exp(-12f * dt));
        lastPosition = transform.position;
        if (planted <= 0f)
            areFeetPlaced = false;
        if (!IsActive)
            return;

        isApplied = true;
        savedHips = hips.localPosition;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i] != null)
                saved[i] = bones[i].localRotation;

        // Ayaklar gövde alçalmadan önceki yerlerinde kalır
        Vector3 leftAnkle = arms.Bone(HumanBodyBones.LeftFoot).position;
        Vector3 rightAnkle = arms.Bone(HumanBodyBones.RightFoot).position;
        Quaternion leftFoot = arms.Bone(HumanBodyBones.LeftFoot).rotation;
        Quaternion rightFoot = arms.Bone(HumanBodyBones.RightFoot).rotation;
        if (planted > 0f)
            WalkFeet(dt);

        float down = Mathf.Clamp01(crouch);
        Vector3 shift = Vector3.down * (KneelDrop * legLength * down + 0.03f * planted);
        shift += transform.right * (lean * 0.12f);
        if (planted > 0f)
        {
            // Kalça iki ayağın ortasında kalır
            Vector3 middle = (feet[0].Point + feet[1].Point) * 0.5f - hips.position;
            middle.y = 0f;
            shift += Vector3.ClampMagnitude(middle, 0.16f) * (0.7f * planted);
        }
        hips.position += shift;

        float bend = down * Mathf.Lerp(8f, HideLean, hide);
        foreach (Transform bone in spine)
            bone.rotation =
                Quaternion.AngleAxis(-lean * PeekLean / spine.Length, transform.forward)
                * Quaternion.AngleAxis(bend / spine.Length, transform.right)
                * bone.rotation;
        // Siperde baş içeri çekilir, ateş ederken karşıya bakar
        head.rotation = Quaternion.AngleAxis(down * Mathf.Lerp(-6f, 8f, hide), transform.right) * head.rotation;

        PlaceLeg(true, leftAnkle, leftFoot, down);
        PlaceLeg(false, rightAnkle, rightFoot, down);
    }

    private void PlaceLeg(bool left, Vector3 ankle, Quaternion rotation, float down)
    {
        int i = left ? 0 : 1;
        Vector3 knee = transform.forward;
        Quaternion rest = feet[i].Rest;
        Quaternion turned = rotation * Quaternion.Inverse(rest);
        if (planted > 0f)
        {
            Foot foot = feet[i];
            float lift = Mathf.Sin(Mathf.PI * foot.Step) * StepHeight;
            // Arkadaki ayağın topuğu kalkar, parmak ucuna basar
            float heel = left ? 0f : Between(0.4f, 1f, down);
            Vector3 point = foot.Point + Vector3.up * (foot.AnkleHeight + lift + heel * 0.07f);
            Quaternion flat = Quaternion.Euler(lift * 150f + heel * 48f, foot.Yaw, 0f);
            float blend = Mathf.SmoothStep(0f, 1f, planted);
            ankle = Vector3.Lerp(ankle, point, blend);
            turned = Quaternion.Slerp(turned, flat, blend);
            Vector3 way = Quaternion.Euler(0f, foot.Yaw, 0f) * Vector3.forward;
            // Arka diz yere iner
            knee = Vector3.Slerp(knee, way + Vector3.down * (left ? 0f : 0.7f * down), blend).normalized;
        }
        arms.Step(left, ankle, knee, turned * rest, 1f);
    }

    private static float Between(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

    private static float StanceYaw(int foot, float yaw) => yaw + (foot == 0 ? 4f : 30f);

    private Vector3 Wanted(int foot)
    {
        Vector3 stance = Vector3.Lerp(Standing[foot], Kneeling[foot], Mathf.Clamp01(Crouch));
        return transform.position + transform.rotation * stance;
    }

    private void WalkFeet(float dt)
    {
        float yaw = transform.eulerAngles.y;
        if (!areFeetPlaced)
        {
            areFeetPlaced = true;
            for (int i = 0; i < 2; i++)
            {
                feet[i].Point = Ground(Wanted(i));
                feet[i].Yaw = StanceYaw(i, yaw);
                feet[i].Step = 1f;
            }
        }

        int next = -1;
        float worst = 1f;
        bool isStepping = feet[0].Step < 1f || feet[1].Step < 1f;
        for (int i = 0; i < 2; i++)
        {
            Vector3 want = Wanted(i);
            if (feet[i].Step < 1f)
            {
                feet[i].Step = Mathf.Min(1f, feet[i].Step + dt * Mathf.Lerp(1f, 1.6f, velocity.magnitude / 2.5f) / StepTime);
                float s = Mathf.SmoothStep(0f, 1f, feet[i].Step);
                feet[i].Point = Vector3.Lerp(feet[i].From, Ground(want + velocity * (StepTime * 0.55f)), s);
                feet[i].Yaw = Mathf.LerpAngle(feet[i].FromYaw, StanceYaw(i, yaw), s);
                continue;
            }
            if (isStepping)
                continue;
            Vector3 away = want - feet[i].Point;
            away.y = 0f;
            float error = Mathf.Max(
                away.magnitude / StepDistance,
                Mathf.Abs(Mathf.DeltaAngle(feet[i].Yaw, StanceYaw(i, yaw))) / StepTurn
            );
            if (error <= worst)
                continue;
            worst = error;
            next = i;
        }
        if (next < 0)
            return;
        feet[next].Step = 0f;
        feet[next].From = feet[next].Point;
        feet[next].FromYaw = feet[next].Yaw;
    }

    private Vector3 Ground(Vector3 point)
    {
        point.y = transform.position.y;
        if (Physics.Raycast(point + Vector3.up * 0.4f, Vector3.down, out RaycastHit hit, 0.8f, WorldMask, QueryTriggerInteraction.Ignore))
            point.y = hit.point.y;
        return point;
    }
}
