using DotGalacticos.Melee;
using Gelibolu.Actors;
using UnityEngine;

// Düşmanın dövüş duruşunu kemiklere uygular: kollar, gövde, kafa ve gerçekten adım atan ayaklar.
// Zamanı ve hangi duruşa geçileceğini EnemyMelee söyler. Silahlı duruştan (EnemyAim) sonra, darbe
// tepkilerinden önce çalışır; böylece vurulunca gard duruşu da sarsılır.
[DisallowMultipleComponent]
public class EnemyFightPose : MonoBehaviour
{
    private const float FadeIn = 0.2f;
    private const float FadeOut = 0.14f;

    // Dururken ayakların yeri (metre, düşmanın kendi ekseninde): sol ayak önde
    private static readonly Vector3 LeftStance = new Vector3(-0.12f, 0f, 0.19f);
    private static readonly Vector3 RightStance = new Vector3(0.15f, 0f, -0.17f);

    private const float StepTime = 0.19f;
    private const float StepDistance = 0.15f;
    private const float StepTurn = 32f;
    private const float StepHeight = 0.07f;

    private struct Foot
    {
        public Vector3 Point; // Yerdeki bilek izdüşümü
        public float Yaw;
        public Vector3 From;
        public float FromYaw;
        public float Step; // 1 yerde
        public Quaternion Rest;
        public float AnkleHeight;
    }

    private struct Saved
    {
        public Transform Bone;
        public Quaternion Rotation;
    }

    private ActorPhysicsRig rig;
    private ArmReach arms;
    private Transform hips;
    private Transform[] spine;
    private Transform neck;
    private Transform head;
    private readonly Foot[] feet = new Foot[2]; // 0 sol, 1 sağ
    private Saved[] saved;
    private Vector3 savedHips;
    private bool isApplied;
    private bool areFeetPlaced;

    private FightPose from = FightPose.Guard;
    private FightPose goal = FightPose.Guard;
    private float clock = 1f;
    private float duration = 0.2f;
    private float ease = 1f;
    private Vector3 arc;
    private bool isArcRight = true;
    private Vector3 lastPosition;
    private Vector3 velocity;
    private float seed;

    public FightPose Current { get; private set; } = FightPose.Guard;
    public float Weight { get; private set; }

    // Duruş ekranda mı kalsın? Sendeleme ve düşmede kapanır
    public bool IsOn { get; set; }

    // Vuran elin (ya da ayağın) gideceği gerçek nokta
    public Vector3 StrikePoint { get; set; }
    public bool StrikesRight { get; set; } = true;

    // Clinch duruşunda iki elin StrikePoint'ten yana açıklığı (metre)
    public float HandSpread { get; set; } = 0.075f;

    // Kafanın baktığı yer
    public Vector3 LookPoint { get; set; }

    // Dengesizlik ve çırpınma: 0 sakin, 1 çok
    public float Unsteady { get; set; }

    // Judo atışında gövde ayaklarından kopup kalçasının çevresinde döner. Duruş dik gövdede hesaplanır, en sonda çevrilir.
    private float air;
    private Quaternion tumble = Quaternion.identity;
    private Vector3 tumblePoint;

    // Kalçanın son karedeki yeri
    public Vector3 HipsPoint { get; private set; }

    // hipsPoint: kalçanın dünyadaki yeri, turn: dik duruşa göre dönme, lift: ayakların yerden kesilmesi (0-1)
    public void Tumble(Vector3 hipsPoint, Quaternion turn, float lift)
    {
        tumblePoint = hipsPoint;
        tumble = turn;
        air = Mathf.Clamp01(lift);
        isTumbling = true;
    }

    // Gövde dönükken eller ve gözler yine de gerçek noktalara gitsin mi? Oyuncunun üstüne atlayan düşman kullanır
    public bool KeepsAim { get; set; }

    // Yerdeki oyuncunun üstünde diz çökme (0-1)
    public float Straddle { get; set; }

    // Dünyadaki noktanın, gövde çevrilmeden önceki yeri
    private Vector3 Upright(Vector3 point)
    {
        return isTumbling && KeepsAim ? hips.position + Quaternion.Inverse(tumble) * (point - tumblePoint) : point;
    }

    // Dik duruşa göre dönme
    public Quaternion Turn => tumble;

    private bool isTumbling;

    public void StopTumble()
    {
        isTumbling = false;
        KeepsAim = false;
        Straddle = 0f;
        air = 0f;
        tumble = Quaternion.identity;
    }

    // İnfazda kafayı oyuncunun elleri taşır: gövde kalçadan ve belden bükülerek peşinden gelir
    private float pull;
    private Vector3 pullPoint;
    private Quaternion pullTurn = Quaternion.identity;
    private Quaternion headRest = Quaternion.identity;

    // Kafatasının ortası, kafa kemiğinin dönme noktasına göre (metre; yüzün baktığı yön z)
    private static readonly Vector3 SkullCenter = new Vector3(0f, 0.09f, 0.02f);

    // Kalça, kafaya yetişmek için en çok bu kadar kayar (metre)
    private const float HipsRoom = 0.5f;

    // center: kafatasının ortasının gideceği yer, face: yüzün baktığı yön, crown: tepesinin baktığı yön
    public void PullHead(Vector3 center, Vector3 face, Vector3 crown, float weight = 1f)
    {
        pull = Mathf.Clamp01(weight);
        pullPoint = center;
        pullTurn = Quaternion.LookRotation(face, crown);
    }

    public void StopPull()
    {
        pull = 0f;
        blocks.Clear();
        HandSpread = 0.075f;
    }

    // Dövüştüğü yerdeki duvar ve tezgâh: elleri ve ayakları içine girmez
    private struct Block
    {
        public Vector3 Point;
        public Vector3 Outward;
        public float Top; // Bundan yukarısı boş (dünya yüksekliği)
    }

    private const float HandRoom = 0.06f;
    private const float FootRoom = 0.13f;
    private readonly System.Collections.Generic.List<Block> blocks = new System.Collections.Generic.List<Block>();

    // point: yüzün üstünde bir nokta, outward: yüzden dışarı yatay yön
    public void KeepOut(Vector3 point, Vector3 outward, float top = float.PositiveInfinity)
    {
        blocks.Add(new Block { Point = point, Outward = outward, Top = top });
    }

    // Eli ya en yakın yüzün önüne ya da üstüne çıkarır
    private Vector3 HandOutside(Vector3 point)
    {
        foreach (Block block in blocks)
        {
            float deep = HandRoom - Vector3.Dot(point - block.Point, block.Outward);
            float under = block.Top + HandRoom - point.y;
            if (deep <= 0f || under <= 0f)
                continue;
            if (deep < under)
                point += block.Outward * deep;
            else
                point.y += under;
        }
        return point;
    }

    private Vector3 FootOutside(Vector3 point)
    {
        foreach (Block block in blocks)
            if (float.IsPositiveInfinity(block.Top))
                point += block.Outward * Mathf.Max(0f, FootRoom - Vector3.Dot(point - block.Point, block.Outward));
        return point;
    }

    // Kafatasının ortası ve yüzün yönü, ekranda en son görünen duruşta
    public Vector3 SkullPoint { get; private set; }
    public Vector3 FaceWay { get; private set; } = Vector3.forward;

    // Yere düşerken fizik gövdesi bu duruştan başlasın: Update sırasında kemikler animasyondaki yerine dönmüş olur
    public void ApplyNow()
    {
        if (arms == null || isApplied)
            return;
        Place(0f);
        isApplied = false;
    }

    // Yumruk değdiği anda donar
    public bool IsFrozen { get; set; }

    public void Initialize(ActorPhysicsRig owner, Animator animator)
    {
        rig = owner;
        arms = rig.Arms;
        if (arms == null)
            return;
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        spine = System.Array.FindAll(
            new[]
            {
                animator.GetBoneTransform(HumanBodyBones.Spine),
                animator.GetBoneTransform(HumanBodyBones.Chest),
                animator.GetBoneTransform(HumanBodyBones.UpperChest),
            },
            bone => bone != null
        );
        neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        seed = Random.Range(0f, 100f);
        headRest = Quaternion.Inverse(head.rotation) * transform.rotation;
        SkullPoint = head.position + transform.rotation * SkullCenter;
        FaceWay = transform.forward;

        for (int i = 0; i < 2; i++)
        {
            Transform foot = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            Transform toe = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            Vector3 along = toe != null ? toe.position - foot.position : transform.forward;
            along.y = 0f;
            feet[i].Rest = Quaternion.Inverse(Quaternion.LookRotation(along.normalized)) * foot.rotation;
            feet[i].AnkleHeight = Mathf.Clamp(foot.position.y - transform.position.y, 0.05f, 0.14f);
        }

        HumanBodyBones[] limbs =
        {
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
        };
        saved = new Saved[limbs.Length + spine.Length + 3];
        int count = 0;
        saved[count++].Bone = hips;
        foreach (Transform bone in spine)
            saved[count++].Bone = bone;
        saved[count++].Bone = neck;
        saved[count++].Bone = head;
        foreach (HumanBodyBones limb in limbs)
            saved[count++].Bone = animator.GetBoneTransform(limb);
        rig.PoseReady += Apply;
    }

    private void OnDestroy()
    {
        if (rig != null)
            rig.PoseReady -= Apply;
    }

    // power: 1 yumuşak başlar ve biter, 1'den büyük sona doğru hızlanır, 1'den küçük hızlı başlar yavaşlar.
    // through: yumruğun yolunun ortasındaki sapma (sağ ele göre)
    public void MoveTo(FightPose pose, float seconds, float power = 1f, Vector3 through = default)
    {
        from = Current;
        goal = pose;
        clock = 0f;
        duration = Mathf.Max(0.01f, seconds);
        ease = power;
        arc = through;
        isArcRight = StrikesRight;
    }

    public void Snap(FightPose pose)
    {
        from = goal = Current = pose;
        clock = 1f;
    }

    // EnemyAim kendi duruşunu geri almadan önce çağrılır
    public void Restore()
    {
        if (!isApplied)
            return;
        isApplied = false;
        hips.localPosition = savedHips;
        foreach (Saved bone in saved)
            if (bone.Bone != null)
                bone.Bone.localRotation = bone.Rotation;
    }

    private void Apply() => Place(Mathf.Min(Time.deltaTime, 0.05f));

    private void Place(float deltaTime)
    {
        Weight = Mathf.MoveTowards(Weight, IsOn ? 1f : 0f, deltaTime / (IsOn ? FadeIn : FadeOut));
        if (!IsFrozen)
            Advance(deltaTime);
        HipsPoint = hips.position;
        if (Weight <= 0f)
        {
            See();
            areFeetPlaced = false;
            lastPosition = transform.position;
            velocity = Vector3.zero;
            return;
        }

        isApplied = true;
        savedHips = hips.localPosition;
        for (int i = 0; i < saved.Length; i++)
            if (saved[i].Bone != null)
                saved[i].Rotation = saved[i].Bone.localRotation;

        if (deltaTime > 0f)
            velocity = Vector3.Lerp(velocity, (transform.position - lastPosition) / deltaTime, 1f - Mathf.Exp(-12f * deltaTime));
        lastPosition = transform.position;
        WalkFeet(deltaTime);

        float blend = Mathf.SmoothStep(0f, 1f, Weight);
        PlaceTrunk(blend);
        PlaceHead(blend * (1f - pull));
        if (pull > 0f)
            FollowPull(Mathf.SmoothStep(0f, 1f, pull) * blend);
        PlaceLeg(true, blend);
        PlaceLeg(false, blend);
        PlaceArm(true, blend);
        PlaceArm(false, blend);
        if (isTumbling)
        {
            hips.position = tumblePoint;
            hips.rotation = tumble * hips.rotation;
        }
        HipsPoint = hips.position;
        See();
    }

    private void See()
    {
        Quaternion turn = head.rotation * headRest;
        SkullPoint = head.position + turn * SkullCenter;
        FaceWay = turn * Vector3.forward;
    }

    private void Advance(float deltaTime)
    {
        clock = Mathf.Min(1f, clock + deltaTime / duration);
        float t = Mathf.Abs(ease - 1f) < 0.01f ? Mathf.SmoothStep(0f, 1f, clock)
            : ease > 1f ? Mathf.Pow(clock, ease)
            : 1f - Mathf.Pow(1f - clock, 1f / ease);
        FightPose pose = FightPose.Lerp(from, goal, t);
        Vector3 bend = arc * Mathf.Sin(Mathf.PI * t);
        if (isArcRight)
            pose.Right.Fist += bend;
        else
            pose.Left.Fist += new Vector3(-bend.x, bend.y, bend.z);
        Current = pose;
    }

    private float Noise(float speed, float offset)
    {
        return Mathf.Sin((Time.time + seed) * speed + offset) * 0.6f + Mathf.Sin((Time.time + seed) * speed * 1.73f + offset * 2f) * 0.4f;
    }

    #region Gövde

    private void PlaceTrunk(float blend)
    {
        Vector3 up = Vector3.up;
        Vector3 facing = transform.forward;
        Vector3 side = transform.right;
        // Ayakta duran insan hiç durmaz: nefes ve ağırlık değiştirme
        float breath = Noise(2.3f, 0f);
        Vector3 shift = Current.Hips + up * 0.025f + new Vector3(Noise(1.6f, 1f) * 0.012f, breath * 0.006f, 0f);
        shift += new Vector3(Noise(3.4f, 2f), -Mathf.Abs(Noise(2.7f, 3f)) * 0.6f, Noise(2.9f, 4f)) * (0.05f * Unsteady);
        // Kalça, ağırlığı taşıyan ayakların ortasında kalır
        Vector3 middle = (feet[0].Point + feet[1].Point) * 0.5f - transform.position;
        middle.y = 0f;
        Vector3 hipsNow = hips.position - transform.position;
        hipsNow.y = 0f;
        Vector3 center = Vector3.ClampMagnitude(middle * (Current.Kick > 0.5f ? 0.2f : 0.6f), 0.14f) - hipsNow;
        hips.position += (center + side * shift.x + up * shift.y + facing * shift.z) * blend;

        // Kalça gövdeyle birlikte biraz döner
        hips.rotation = Quaternion.AngleAxis(Current.Yaw * 0.35f * blend, up) * hips.rotation;
        float lean = Current.Lean + breath * 1.2f + Noise(2.4f, 5f) * 9f * Unsteady;
        float tilt = Current.Tilt + Noise(2.1f, 6f) * 8f * Unsteady;
        foreach (Transform bone in spine)
            bone.rotation =
                Quaternion.AngleAxis(Current.Yaw * 0.65f / spine.Length * blend, up)
                * Quaternion.AngleAxis(lean / spine.Length * blend, side)
                * Quaternion.AngleAxis(-tilt / spine.Length * blend, facing)
                * bone.rotation;
    }

    private void PlaceHead(float blend)
    {
        // Gövde ne yaparsa yapsın gözler oyuncuda; sersemken baş sallanır
        Vector3 look = Upright(LookPoint) - head.position;
        Vector3 flat = Vector3.ProjectOnPlane(look, Vector3.up);
        float pitch = flat.sqrMagnitude > 0.01f ? -Mathf.Atan2(look.y, flat.magnitude) * Mathf.Rad2Deg : 0f;
        float spineYaw = Current.Yaw;
        float yaw = spineYaw + Current.HeadYaw + Noise(2.2f, 7f) * 14f * Unsteady;
        // HeadYaw gövdenin dönüşünü geri alır; animasyondaki baş zaten ileri bakıyordu
        Quaternion turn =
            Quaternion.AngleAxis((yaw - spineYaw) * blend, Vector3.up)
            * Quaternion.AngleAxis(
                (Current.HeadPitch - Current.Lean * 0.6f + Mathf.Clamp(pitch, -25f, 25f) * 0.5f * (1f - Unsteady)) * blend,
                transform.right
            );
        if (neck != null)
            neck.rotation = Quaternion.Slerp(Quaternion.identity, turn, 0.45f) * neck.rotation;
        head.rotation = Quaternion.Slerp(Quaternion.identity, turn, neck != null ? 0.55f : 1f) * head.rotation;
    }

    // Kafa, ellerin götürdüğü yere gelsin diye önce kalça kayar, sonra kalça ve bel birlikte bükülür
    private void FollowPull(float weight)
    {
        Quaternion headTurn = pullTurn * Quaternion.Inverse(headRest);
        Quaternion shown = Quaternion.Slerp(head.rotation, headTurn, weight);
        Vector3 goal = Vector3.Lerp(head.position, pullPoint - pullTurn * SkullCenter, weight);

        float length = 0f;
        Vector3 last = hips.position;
        foreach (Transform bone in spine)
        {
            length += Vector3.Distance(last, bone.position);
            last = bone.position;
        }
        if (neck != null)
        {
            length += Vector3.Distance(last, neck.position);
            last = neck.position;
        }
        length += Vector3.Distance(last, head.position);

        // Uzak kalırsa kalça yaklaşır, çok yaklaşırsa geri kaçar; aşağıya da çöker
        Vector3 way = goal - hips.position;
        float reach = Mathf.Clamp(way.magnitude, length * 0.92f, length * 0.97f);
        hips.position += Vector3.ClampMagnitude(way - way.normalized * reach, HipsRoom);

        for (int pass = 0; pass < 8; pass++)
        {
            // Boyun, gövdeyle kafanın dönüşünün arasında kalır
            if (neck != null)
                neck.rotation = Quaternion.Slerp(Quaternion.identity, shown * Quaternion.Inverse(head.rotation), 0.3f) * neck.rotation;
            Swing(hips, goal, 0.75f);
            foreach (Transform bone in spine)
                Swing(bone, goal, 0.45f);
        }
        foreach (Transform bone in spine)
            Swing(bone, goal, 1f);
        if (neck != null)
            Swing(neck, goal, 1f);
        // Bükülmenin kapatamadığı birkaç santimi kalça kapatır; eller kafadan ayrılmaz
        hips.position += Vector3.ClampMagnitude(goal - head.position, 0.15f);
        head.rotation = shown;
    }

    // Kemiği, kafa hedefe yaklaşacak yöne çevirir
    private void Swing(Transform bone, Vector3 goal, float share)
    {
        Quaternion turn = Quaternion.FromToRotation(head.position - bone.position, goal - bone.position);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, share) * bone.rotation;
    }

    private void PlaceArm(bool left, float blend)
    {
        FightArm arm = left ? Current.Left : Current.Right;
        Transform leftShoulder = arms.Bone(HumanBodyBones.LeftUpperArm);
        Transform rightShoulder = arms.Bone(HumanBodyBones.RightUpperArm);
        Vector3 center = (leftShoulder.position + rightShoulder.position) * 0.5f;
        float unit = arms.Length / 0.44f;
        Quaternion facing = transform.rotation;

        Vector3 fist = arm.Fist;
        fist += new Vector3(Noise(2.6f, left ? 8f : 9f), Noise(3.1f, left ? 10f : 11f), Noise(2.2f, left ? 12f : 13f)) * (0.008f + 0.04f * Unsteady);
        Vector3 point = center + facing * (fist * unit);
        bool isStriking = left != StrikesRight && Current.Kick < 0.5f;
        if (isStriking && Current.Reach > 0f)
        {
            // Yazılan yerden çok uzaklaşmaz, yoksa kol kopuk görünür
            Vector3 miss = Vector3.ClampMagnitude(Upright(StrikePoint) - point, 0.34f);
            point += miss * Current.Reach;
        }
        if (Current.Clinch > 0f)
        {
            Vector3 grip = Upright(StrikePoint) + facing * new Vector3(left ? -HandSpread : HandSpread, 0f, 0f);
            point += Vector3.ClampMagnitude(grip - point, 0.4f) * Current.Clinch;
        }
        if (blocks.Count > 0)
            point = HandOutside(point);
        arms.Reach(left, point, facing * arm.Elbow, (facing * arm.Palm).normalized, blend, true);
    }

    #endregion

    #region Ayaklar

    private void WalkFeet(float deltaTime)
    {
        float yaw = transform.eulerAngles.y;
        if (!areFeetPlaced)
        {
            areFeetPlaced = true;
            for (int i = 0; i < 2; i++)
            {
                feet[i].Point = Ground(transform.position + transform.rotation * (i == 0 ? LeftStance : RightStance));
                feet[i].Yaw = StanceYaw(i, yaw);
                feet[i].Step = 1f;
            }
        }

        // Geride kalan ayak önce kalkar; ikisi birden havada olmaz
        int next = -1;
        float worst = 1f;
        bool isStepping = feet[0].Step < 1f || feet[1].Step < 1f;
        for (int i = 0; i < 2; i++)
        {
            Vector3 want = Wanted(i);
            if (feet[i].Step < 1f)
            {
                float speed = Mathf.Lerp(1f, 1.5f, velocity.magnitude / 3f);
                feet[i].Step = Mathf.Min(1f, feet[i].Step + deltaTime * speed / StepTime);
                float s = Mathf.SmoothStep(0f, 1f, feet[i].Step);
                Vector3 landing = Ground(want + velocity * (StepTime * 0.5f));
                feet[i].Point = Vector3.Lerp(feet[i].From, landing, s);
                feet[i].Yaw = Mathf.LerpAngle(feet[i].FromYaw, StanceYaw(i, yaw), s);
                continue;
            }
            if (isStepping || i == 1 && Current.Kick > 0.1f)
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

    private Vector3 Wanted(int foot)
    {
        Vector3 stance = foot == 0 ? LeftStance : RightStance;
        // Yumruğa yüklenirken ön ayak hedefe basar
        if (foot == 0)
            stance.z += Mathf.Max(0f, Current.Hips.z) * 0.8f;
        return transform.position + transform.rotation * stance;
    }

    private static float StanceYaw(int foot, float yaw) => yaw + (foot == 0 ? 6f : 38f);

    private Vector3 Ground(Vector3 point)
    {
        point.y = transform.position.y;
        if (
            Physics.Raycast(
                point + Vector3.up * 0.4f,
                Vector3.down,
                out RaycastHit hit,
                0.8f,
                WorldMask,
                QueryTriggerInteraction.Ignore
            )
        )
            point.y = hit.point.y;
        return point;
    }

    // Default, Obstacle, Ground, Probs
    private const int WorldMask = (1 << 0) | (1 << 7) | (1 << 8) | (1 << 16);

    private void PlaceLeg(bool left, float blend)
    {
        int i = left ? 0 : 1;
        Foot foot = feet[i];
        float lift = Mathf.Sin(Mathf.PI * foot.Step) * StepHeight;
        Vector3 ankle = (blocks.Count > 0 ? FootOutside(foot.Point) : foot.Point) + Vector3.up * (foot.AnkleHeight + lift);
        Quaternion rotation = Quaternion.Euler(lift * 160f, foot.Yaw, 0f);
        Vector3 knee = Quaternion.Euler(0f, foot.Yaw, 0f) * Vector3.forward;

        if (!left && Current.Kick > 0f)
        {
            float kick = Mathf.SmoothStep(0f, 1f, Current.Kick);
            Vector3 raised = transform.position + transform.rotation * Current.Ankle;
            if (Current.Reach > 0f)
                raised += Vector3.ClampMagnitude(StrikePoint - raised, 0.35f) * Current.Reach;
            ankle = Vector3.Lerp(ankle, raised, kick);
            Vector3 toes = transform.rotation * Current.Toes;
            rotation = Quaternion.Slerp(rotation, Quaternion.LookRotation(toes, transform.rotation * Current.Knee), kick);
            knee = Vector3.Slerp(knee, transform.rotation * Current.Knee, kick);
        }
        if (air > 0f)
        {
            // Havada bacaklar geride kalır ve çırpınır; ikisi aynı durmaz
            float swing = Mathf.Sin((Time.time + seed) * 13f + i * 2.4f) * 0.05f;
            Vector3 loose = left ? new Vector3(-0.14f, 0.16f, -0.30f + swing) : new Vector3(0.17f, 0.34f, -0.06f - swing);
            ankle = Vector3.Lerp(ankle, transform.position + transform.rotation * loose, air);
            rotation = Quaternion.Slerp(rotation, transform.rotation * Quaternion.Euler(48f, left ? -4f : 10f, 0f), air);
            knee = Vector3.Slerp(knee, transform.forward, air);
        }
        if (Straddle > 0f)
        {
            // Gövde sonradan öne yattığı için ayaklar burada kalçanın altına toplanır; yatınca diz ve ayak ucu yere gelir
            Vector3 kneeling = hips.position + transform.rotation * new Vector3(left ? -0.19f : 0.19f, -0.5f * arms.Length / 0.52f, 0.02f);
            ankle = Vector3.Lerp(ankle, kneeling, Straddle);
            rotation = Quaternion.Slerp(rotation, transform.rotation * Quaternion.Euler(78f, left ? -8f : 8f, 0f), Straddle);
            knee = Vector3.Slerp(knee, transform.rotation * new Vector3(left ? -0.25f : 0.25f, 0f, 1f).normalized, Straddle);
        }
        arms.Step(left, ankle, knee, rotation * foot.Rest, blend);
    }

    #endregion
}
