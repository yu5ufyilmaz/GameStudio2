using UnityEngine;
using UnityEngine.AI;

// Yerdeki kan damlaları: oyuncunun önünden hedefe giden yürüme yolunu gösterir (BloodDebt kurar).
// Damlaların yeri hedefe olan uzaklıktan hesaplanır; oyuncu yürürken yerlerinde dururlar.
public class BloodTrail : MonoBehaviour
{
    private const int Count = 26;
    private const float Spacing = 0.55f;
    private const float FirstDrop = 1.3f;
    private const float RefreshTime = 0.35f;

    // Obstacle, Ground
    private const int FloorMask = (1 << 7) | (1 << 8);

    private readonly Transform[] drops = new Transform[Count];
    private BloodDebt debt;
    private Transform player;
    private NavMeshPath path;
    private float nextRefresh;

    public void Begin(BloodDebt owner, Transform walker, Material material)
    {
        debt = owner;
        player = walker;
        path = new NavMeshPath();
        for (int i = 0; i < Count; i++)
        {
            GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            drop.name = "Drop";
            var box = drop.GetComponent<Collider>();
            box.enabled = false;
            Destroy(box);
            var shape = drop.GetComponent<MeshRenderer>();
            shape.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (material != null)
                shape.sharedMaterial = material;
            drops[i] = drop.transform;
            drops[i].SetParent(transform, false);
            drop.SetActive(false);
        }
    }

    private void Update()
    {
        if (debt == null || Time.time < nextRefresh)
            return;
        nextRefresh = Time.time + RefreshTime;

        int shown = 0;
        if (
            debt.TryGetGoal(out Vector3 goal)
            && NavMesh.SamplePosition(player.position, out NavMeshHit from, 1.5f, NavMesh.AllAreas)
            && NavMesh.SamplePosition(goal, out NavMeshHit to, 2.5f, NavMesh.AllAreas)
            && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path)
        )
            shown = Lay(path.corners);
        for (int i = shown; i < Count; i++)
            drops[i].gameObject.SetActive(false);
    }

    private int Lay(Vector3[] corners)
    {
        float length = 0f;
        for (int i = 1; i < corners.Length; i++)
            length += Vector3.Distance(corners[i - 1], corners[i]);

        int shown = 0;
        // Hedeften geriye sayılan damla numarası; oyuncuya en yakınından başlar
        int number = Mathf.FloorToInt((length - FirstDrop) / Spacing);
        for (; number > 0 && shown < Count; number--)
        {
            float along = length - number * Spacing;
            Vector3 point = At(corners, along, out Vector3 way);
            if (!Physics.Raycast(point + Vector3.up * 0.6f, Vector3.down, out RaycastHit floor, 1.6f, FloorMask, QueryTriggerInteraction.Ignore))
                continue;
            Transform drop = drops[shown++];
            // Her damla kendi numarasına göre biraz farklı durur
            float side = Mathf.Sin(number * 12.9f) * 0.09f;
            float size = 0.75f + 0.45f * Mathf.Abs(Mathf.Sin(number * 7.3f));
            Vector3 along2D = Vector3.ProjectOnPlane(way, floor.normal).normalized;
            if (along2D == Vector3.zero)
                along2D = Vector3.forward;
            Quaternion facing = Quaternion.LookRotation(along2D, floor.normal);
            drop.SetPositionAndRotation(floor.point + floor.normal * 0.006f + facing * Vector3.right * side, facing);
            drop.localScale = new Vector3(0.09f * size, 0.008f, 0.2f * size);
            drop.gameObject.SetActive(true);
        }
        return shown;
    }

    private static Vector3 At(Vector3[] corners, float distance, out Vector3 way)
    {
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 leg = corners[i] - corners[i - 1];
            float length = leg.magnitude;
            if (distance <= length || i == corners.Length - 1)
            {
                way = leg;
                return corners[i - 1] + leg * Mathf.Clamp01(distance / Mathf.Max(length, 0.001f));
            }
            distance -= length;
        }
        way = Vector3.forward;
        return corners[0];
    }
}
