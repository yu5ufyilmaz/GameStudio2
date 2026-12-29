using UnityEngine;

// Yumruk yiyen düşmanın gövdesi: kafa vuruşun yönüne savrulur, omuzlar döner, karna gelen darbede öne kapanır.
// Mermi tepkilerinden (StandingHitPose) ayrıdır ve onların üstüne biner. Temasta küçük bir sıçrama yapıp donar,
// donma bitince asıl savrulma gelir.
[DefaultExecutionOrder(560)]
[DisallowMultipleComponent]
public class BlowPose : MonoBehaviour
{
    // Temas karesinde görünen pay; gerisi donma bitince gelir
    private const float Jolt = 0.28f;
    private const float HeadSpring = 15f;
    private const float BodySpring = 9.5f;
    private const float Damping = 0.42f;
    private const float MaxHead = 62f;
    private const float MaxBody = 34f;

    private Animator animator;
    private Transform[] spine;
    private Transform neck;
    private Transform head;

    // Düşmanın kendi uzayında dönme vektörleri (eksen × derece)
    private Vector3 headTurn;
    private Vector3 headSpeed;
    private Vector3 bodyTurn;
    private Vector3 bodySpeed;
    private Vector3 headPending;
    private Vector3 bodyPending;
    private bool isFrozen;

    public void Initialize(Animator owner)
    {
        animator = owner;
        spine = System.Array.FindAll(
            new[]
            {
                owner.GetBoneTransform(HumanBodyBones.Spine),
                owner.GetBoneTransform(HumanBodyBones.Chest),
                owner.GetBoneTransform(HumanBodyBones.UpperChest),
            },
            bone => bone != null
        );
        neck = owner.GetBoneTransform(HumanBodyBones.Neck);
        head = owner.GetBoneTransform(HumanBodyBones.Head);
        enabled = false;
    }

    // height: 1 kafa, 0.5 göğüs, 0 karın
    public void Strike(Vector3 point, Vector3 direction, float height, float weight)
    {
        Vector3 way = transform.InverseTransformDirection(direction.normalized);
        Vector3 arm = transform.InverseTransformDirection(point - head.position);

        // Üst taraf darbenin yönüne devrilir; yandan gelen kısım başı döndürür
        Vector3 tilt = Vector3.Cross(Vector3.up, way);
        // Alttan gelen vuruş çeneyi kaldırır, baş arkaya devrilir
        tilt += Vector3.left * (Mathf.Max(0f, way.y) * 1.25f);
        float twist = Mathf.Clamp(Vector3.Cross(arm, way).y / 0.09f, -1f, 1f) - way.x * way.z * 0.8f;

        if (height > 0.75f)
        {
            headPending = (tilt * 30f + Vector3.up * (twist * 26f)) * weight;
            bodyPending = (tilt * 11f + Vector3.up * (twist * 13f)) * weight;
        }
        else if (height > 0.25f)
        {
            // Göğüs geriye gider, kafa geride kalıp öne düşer
            headPending = tilt * (-16f * weight);
            bodyPending = (tilt * 13f + Vector3.up * (twist * 15f)) * weight;
        }
        else
        {
            headPending = tilt * (-14f * weight);
            bodyPending = tilt * (-24f * weight);
        }
        headTurn = Vector3.ClampMagnitude(headTurn + headPending * Jolt, MaxHead);
        bodyTurn = Vector3.ClampMagnitude(bodyTurn + bodyPending * Jolt, MaxBody);
        isFrozen = true;
        enabled = true;
    }

    public void Release()
    {
        // Yay, verilen hızla istenen açıya kadar gider
        headSpeed = headPending * (HeadSpring * 1.55f);
        bodySpeed = bodyPending * (BodySpring * 1.55f);
        isFrozen = false;
    }

    private void LateUpdate()
    {
        // Yere düşen gövdeyi fizik taşır
        if (!animator.enabled)
        {
            headTurn = bodyTurn = headSpeed = bodySpeed = Vector3.zero;
            enabled = false;
            return;
        }

        if (!isFrozen)
        {
            float deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime / 0.005f));
            for (int i = 0; i < steps; i++)
            {
                Spring(ref headTurn, ref headSpeed, HeadSpring, deltaTime / steps);
                Spring(ref bodyTurn, ref bodySpeed, BodySpring, deltaTime / steps);
            }
            headTurn = Vector3.ClampMagnitude(headTurn, MaxHead);
            bodyTurn = Vector3.ClampMagnitude(bodyTurn, MaxBody);
            if (headTurn.sqrMagnitude + bodyTurn.sqrMagnitude < 0.02f && headSpeed.sqrMagnitude + bodySpeed.sqrMagnitude < 4f)
            {
                enabled = false;
                return;
            }
        }

        foreach (Transform bone in spine)
            Turn(bone, bodyTurn / spine.Length);
        if (neck != null)
            Turn(neck, headTurn * 0.4f);
        Turn(head, headTurn * (neck != null ? 0.6f : 1f));
    }

    private static void Spring(ref Vector3 value, ref Vector3 speed, float frequency, float step)
    {
        speed += (value * (-frequency * frequency) - speed * (2f * Damping * frequency)) * step;
        value += speed * step;
    }

    private void Turn(Transform bone, Vector3 turn)
    {
        float angle = turn.magnitude;
        if (angle > 0.01f)
            bone.rotation = Quaternion.AngleAxis(angle, transform.TransformDirection(turn / angle)) * bone.rotation;
    }
}
