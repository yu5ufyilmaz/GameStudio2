using UnityEngine;
using UnityEngine.AI;

// Bir siper: arkasında saklanılan yer ve ateş etmek için çıkılan yer
public struct CoverSpot
{
    public Vector3 Position;

    // Alçak siperde aynı yerdir, ayağa kalkılır; yüksek siperde bir adım yanıdır
    public Vector3 Peek;
    public bool IsLow;
}

// Siperi haritadan kendisi bulur, işaret koymak gerekmez: çevresinde yürünebilen yerleri dener, oyuncuyla
// arasında katı bir şey olan ve bir adımla ateş edilebilen en iyi yeri seçer.
public static class EnemyCover
{
    // Default, Obstacle, Ground, Probs
    public const int SolidMask = (1 << 0) | (1 << 7) | (1 << 8) | (1 << 16);

    // Çömelen düşmanın göğsü ve başı, ayaktakinin göğsü, namlusu (metre)
    private const float LowChest = 0.55f;
    private const float LowHead = 0.88f;
    private const float StandingChest = 1.4f;
    private const float Muzzle = 1.38f;
    private const float PlayerChest = 1.1f;
    private const float PlayerEye = 1.6f;

    private const float WallGap = 0.6f;
    private const float WallReach = 2.2f;
    private const int Directions = 14;
    private static readonly float[] Rings = { 0f, 2f, 4f, 6.5f, 9.5f };
    private static readonly float[] SideSteps = { 0.75f, 1.05f };

    private struct Candidate
    {
        public CoverSpot Spot;
        public float Score;
    }

    private static readonly Candidate[] best = new Candidate[5];
    private static NavMeshPath path;
    private static int lastFrame = -1;

    // Aynı karede birden çok düşman aramasın
    public static bool IsReady => Time.frameCount != lastFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Clear()
    {
        lastFrame = -1;
    }

    private static bool IsBlocked(Vector3 from, Vector3 to) => Physics.Linecast(from, to, SolidMask, QueryTriggerInteraction.Ignore);

    // Oyuncu bu noktadaki çömelmiş (ya da ayaktaki) düşmanı göremiyor mu?
    public static bool Hides(CoverSpot spot, Vector3 player)
    {
        Vector3 eye = player + Vector3.up * PlayerEye;
        if (spot.IsLow)
            return IsBlocked(eye, spot.Position + Vector3.up * LowChest) && IsBlocked(eye, spot.Position + Vector3.up * LowHead);
        return IsBlocked(eye, spot.Position + Vector3.up * StandingChest) && IsBlocked(eye, spot.Position + Vector3.up * LowChest);
    }

    public static bool CanShootFrom(Vector3 position, Vector3 player) =>
        !IsBlocked(position + Vector3.up * Muzzle, player + Vector3.up * PlayerChest);

    // center, radius: buradan uzaklaşmaz (nöbet yeri). ideal: silahın sevdiği mesafe. leaves: durduğu yeri yeniden seçmez
    public static bool Find(EnemyTactics seeker, Vector3 player, float ideal, float closest, Vector3 center, float radius, bool leaves, out CoverSpot found)
    {
        lastFrame = Time.frameCount;
        found = default;
        int count = 0;
        Vector3 start = seeker.transform.position;
        float turn = Random.value * 360f;
        for (int ring = 0; ring < Rings.Length; ring++)
        {
            int steps = ring == 0 ? 1 : Directions;
            for (int i = 0; i < steps; i++)
            {
                Vector3 point = start + Quaternion.Euler(0f, turn + ring * 11f + i * 360f / Directions, 0f) * Vector3.forward * Rings[ring];
                if (!TrySpot(point, player, out CoverSpot spot))
                    continue;
                float distance = Flat(player - spot.Position).magnitude;
                if (distance < closest || Flat(spot.Position - center).magnitude > radius || EnemySquad.IsTaken(spot.Position, seeker))
                    continue;
                float travel = Flat(spot.Position - start).magnitude;
                // Önünde arkadaşı duran siperden ateş edilemez
                if (leaves && travel < 1.5f
                    || EnemySquad.IsAllyInLine(seeker, spot.Peek + Vector3.up * Muzzle, player + Vector3.up * PlayerChest))
                    continue;
                float score = travel + Mathf.Abs(distance - ideal) * 0.7f + (spot.IsLow ? 0f : 0.8f) + Random.value * 1.5f;
                Keep(ref count, new Candidate { Spot = spot, Score = score });
            }
        }

        if (path == null)
            path = new NavMeshPath();
        for (int i = 0; i < count; i++)
        {
            // Yolu çok dolaşan ya da oyuncunun dibinden geçen siper işe yaramaz
            CoverSpot spot = best[i].Spot;
            if (!NavMesh.CalculatePath(start, spot.Position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                continue;
            float straight = Flat(spot.Position - start).magnitude;
            if (EnemySquad.Length(path) > straight * 1.8f + 2f || PassesBy(path.corners, player, Mathf.Min(closest, 3f)))
                continue;
            found = spot;
            return true;
        }
        return false;
    }

    private static void Keep(ref int count, Candidate candidate)
    {
        int place = count;
        while (place > 0 && best[place - 1].Score > candidate.Score)
            place--;
        if (place >= best.Length)
            return;
        for (int i = Mathf.Min(count, best.Length - 1); i > place; i--)
            best[i] = best[i - 1];
        best[place] = candidate;
        count = Mathf.Min(count + 1, best.Length);
    }

    private static bool TrySpot(Vector3 point, Vector3 player, out CoverSpot spot)
    {
        spot = default;
        if (!NavMesh.SamplePosition(point, out NavMeshHit ground, 1f, NavMesh.AllAreas))
            return false;
        Vector3 toPlayer = Flat(player - ground.position);
        if (toPlayer.sqrMagnitude < 4f)
            return false;
        toPlayer.Normalize();

        // Oyuncu yönündeki engelin dibine sokulur
        if (!Physics.Raycast(ground.position + Vector3.up * LowChest, toPlayer, out RaycastHit wall, WallReach, SolidMask, QueryTriggerInteraction.Ignore))
            return false;
        Vector3 near = wall.point - toPlayer * WallGap;
        near.y = ground.position.y;
        if (!NavMesh.SamplePosition(near, out ground, 0.6f, NavMesh.AllAreas))
            return false;

        spot.Position = spot.Peek = ground.position;
        spot.IsLow = !IsBlocked(player + Vector3.up * PlayerEye, ground.position + Vector3.up * StandingChest);
        if (!Hides(spot, player))
            return false;
        if (spot.IsLow)
            return CanShootFrom(spot.Position, player);

        Vector3 side = Vector3.Cross(Vector3.up, toPlayer);
        int first = Random.value < 0.5f ? -1 : 1;
        foreach (float step in SideSteps)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3 aside = spot.Position + side * (step * sign * first);
                if (!NavMesh.SamplePosition(aside, out NavMeshHit open, 0.3f, NavMesh.AllAreas)
                    || NavMesh.Raycast(spot.Position, open.position, out _, NavMesh.AllAreas)
                    || !CanShootFrom(open.position, player))
                    continue;
                spot.Peek = open.position;
                return true;
            }
        return false;
    }

    private static bool PassesBy(Vector3[] corners, Vector3 player, float distance)
    {
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 way = Flat(corners[i] - corners[i - 1]);
            Vector3 toPlayer = Flat(player - corners[i - 1]);
            float along = way.sqrMagnitude > 0.001f ? Mathf.Clamp01(Vector3.Dot(toPlayer, way) / way.sqrMagnitude) : 0f;
            if ((toPlayer - way * along).magnitude < distance)
                return true;
        }
        return false;
    }

    // Oyuncunun yanına ya da arkasına düşen, ona ateş edebileceği bir yer
    public static bool FindFlank(EnemyTactics seeker, Vector3 player, float ideal, out Vector3 found)
    {
        lastFrame = Time.frameCount;
        found = default;
        Vector3 from = Flat(seeker.transform.position - player).normalized;
        int first = Random.value < 0.5f ? -1 : 1;
        float bestLength = float.PositiveInfinity;
        if (path == null)
            path = new NavMeshPath();
        for (int i = 0; i < 6; i++)
        {
            float angle = (75f + 25f * (i / 2)) * (i % 2 == 0 ? first : -first);
            Vector3 point = player + Quaternion.Euler(0f, angle, 0f) * from * Mathf.Clamp(ideal, 4f, 10f);
            if (!NavMesh.SamplePosition(point, out NavMeshHit ground, 1.5f, NavMesh.AllAreas)
                || EnemySquad.IsTaken(ground.position, seeker)
                || !CanShootFrom(ground.position, player)
                || !NavMesh.CalculatePath(seeker.transform.position, ground.position, NavMesh.AllAreas, path)
                || path.status != NavMeshPathStatus.PathComplete
                || PassesBy(path.corners, player, 3f))
                continue;
            float length = EnemySquad.Length(path);
            if (length > 32f || length >= bestLength)
                continue;
            bestLength = length;
            found = ground.position;
        }
        return bestLength < float.PositiveInfinity;
    }

    private static Vector3 Flat(Vector3 vector)
    {
        vector.y = 0f;
        return vector;
    }
}
