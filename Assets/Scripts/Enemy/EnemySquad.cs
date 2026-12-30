using System.Collections.Generic;
using DotGalacticos.Guns;
using DotGalacticos.Guns.Demo;
using UnityEngine;
using UnityEngine.AI;

// Düşmanların ortak aklı: kim ateş ediyor, kim kuşatıyor, hangi siper dolu, oyuncu en son nerede görüldü,
// ve silah sesini kim duyar. Herkes aynı anda ateş ederse oyuncunun başını kaldıracak anı kalmaz.
public static class EnemySquad
{
    // Aynı anda ateş edebilenler
    private const int MaxShooters = 2;
    private const float TurnGap = 0.25f;

    // Bağıran düşmanı duyanlar (metre, yürüyerek)
    private const float CallRange = 14f;

    // Aynı odadakiler birbirini bu mesafeye kadar fark eder (metre)
    private const float RoomRange = 14f;

    public static readonly List<EnemyTactics> Members = new List<EnemyTactics>();
    private static readonly Dictionary<EnemyTactics, float> shooters = new Dictionary<EnemyTactics, float>();
    private static readonly List<EnemyTactics> expired = new List<EnemyTactics>();
    private static float nextTurn;

    public static EnemyTactics Flanker { get; private set; }

    private static PlayerGunSelector guns;
    private static GunScriptableObject lastGun;
    private static int lastShots;
    private static int lastFrame = -1;
    private static float nextNoise;

    // Oyuncunun son atışı; siperde olmayan düşman üstüne ateş açılınca kaçar
    public static float PlayerShotAt { get; private set; } = float.NegativeInfinity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Clear()
    {
        Members.Clear();
        shooters.Clear();
        nextTurn = nextNoise = 0f;
        Flanker = null;
        guns = null;
        lastGun = null;
        lastFrame = -1;
        PlayerShotAt = float.NegativeInfinity;
    }

    public static void Join(EnemyTactics member)
    {
        if (!Members.Contains(member))
            Members.Add(member);
    }

    public static void Leave(EnemyTactics member)
    {
        Members.Remove(member);
        shooters.Remove(member);
        if (Flanker == member)
            Flanker = null;
    }

    // Karede bir kez: oyuncu ateş etti mi?
    public static void Listen(Transform player)
    {
        if (Time.frameCount == lastFrame || player == null)
            return;
        lastFrame = Time.frameCount;
        if (guns == null && !player.TryGetComponent(out guns))
            return;
        GunScriptableObject gun = guns.ActiveGun;
        int shots = gun != null ? gun.ShotCount : 0;
        bool hasFired = gun == lastGun && shots > lastShots;
        lastGun = gun;
        lastShots = shots;
        if (!hasFired)
            return;
        PlayerShotAt = Time.time;
        if (Time.time < nextNoise)
            return;
        nextNoise = Time.time + 0.4f;
        MakeNoise(player.position, 1f, null);
    }

    // loudness: 1 silah sesi. Ses duvardan değil, yürünebilen yoldan gider: üst kat ya da kapalı oda duymaz
    public static void MakeNoise(Vector3 position, float loudness, EnemyTactics source)
    {
        for (int i = 0; i < Members.Count; i++)
        {
            EnemyTactics member = Members[i];
            if (member == source || member.IsAware)
                continue;
            float range = member.HearingRange * loudness;
            // Kendi odasında patlayan silahı, kulağı ne kadar az duyarsa duysun duyar
            if (loudness >= 1f && IsSameRoom(position, member.transform.position)
                || WalkDistance(position, member.transform.position, range) <= range)
                member.Hear(position);
        }
    }

    // Oyuncuyu gören, yakındakilere haber verir
    public static void Call(EnemyTactics caller, Vector3 position)
    {
        for (int i = 0; i < Members.Count; i++)
        {
            EnemyTactics member = Members[i];
            if (member == caller)
                continue;
            float range = Mathf.Min(CallRange, member.HearingRange);
            if (WalkDistance(caller.transform.position, member.transform.position, range) <= range)
                member.BeTold(position);
        }
    }

    // Aynı odada, oyuncuyla uğraşan bir arkadaşı var mı? Duyma mesafesine bakmaz: aralarında duvar yoksa haberi olur.
    // Eşya duvar sayılmasın diye başların biraz üstünden de bakılır; kapı boşlukları 2,4 m
    public static bool HasAlarmedFriend(EnemyTactics member)
    {
        foreach (EnemyTactics other in Members)
            if (other != member && other.IsFacingPlayer && IsSameRoom(member.transform.position, other.transform.position))
                return true;
        return false;
    }

    private static bool IsSameRoom(Vector3 from, Vector3 to)
    {
        return Mathf.Abs(to.y - from.y) < 1.5f
            && (to - from).sqrMagnitude < RoomRange * RoomRange
            && (IsOpen(from, to, 1.55f) || IsOpen(from, to, 2.1f));
    }

    private static bool IsOpen(Vector3 from, Vector3 to, float height)
    {
        Vector3 up = Vector3.up * height;
        return !Physics.Linecast(from + up, to + up, EnemyCover.SolidMask, QueryTriggerInteraction.Ignore);
    }

    private static NavMeshPath path;

    // Yürüme yolu; range'den uzaksa hesaplamadan sonsuz döner
    public static float WalkDistance(Vector3 from, Vector3 to, float range)
    {
        if ((from - to).sqrMagnitude > range * range)
            return float.PositiveInfinity;
        if (path == null)
            path = new NavMeshPath();
        if (!NavMesh.SamplePosition(from, out NavMeshHit start, 2f, NavMesh.AllAreas)
            || !NavMesh.SamplePosition(to, out NavMeshHit end, 2f, NavMesh.AllAreas)
            || !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path)
            || path.status != NavMeshPathStatus.PathComplete)
            return float.PositiveInfinity;
        return Length(path);
    }

    public static float Length(NavMeshPath walk)
    {
        Vector3[] corners = walk.corners;
        float length = 0f;
        for (int i = 1; i < corners.Length; i++)
            length += Vector3.Distance(corners[i - 1], corners[i]);
        return length;
    }

    // Ateş sırası; seconds sonra kendiliğinden biter
    public static bool TryShoot(EnemyTactics member, float seconds)
    {
        expired.Clear();
        foreach (KeyValuePair<EnemyTactics, float> shooter in shooters)
            if (shooter.Key == null || Time.time > shooter.Value)
                expired.Add(shooter.Key);
        foreach (EnemyTactics old in expired)
            shooters.Remove(old);

        if (!shooters.ContainsKey(member))
        {
            // Yanı başında dövüşülen oyuncuya uzaktan tek kişi sıkar
            int most = DotGalacticos.Melee.MeleeRing.IsBusy ? 1 : ShooterLimit();
            if (shooters.Count >= most || Time.time < nextTurn)
                return false;
            nextTurn = Time.time + TurnGap;
        }
        shooters[member] = Time.time + seconds;
        return true;
    }

    public static void StopShooting(EnemyTactics member)
    {
        shooters.Remove(member);
    }

    public static bool TryFlank(EnemyTactics member)
    {
        if (Flanker != null && Flanker != member && Flanker.IsFlanking)
            return false;
        Flanker = member;
        return true;
    }

    // Saklanan oyuncunun üstüne sırayla gidilir: biri köşeye sokulurken ötekiler nişanda bekler
    public static bool TryPush(EnemyTactics member)
    {
        int aware = 0;
        int pushing = 0;
        foreach (EnemyTactics other in Members)
        {
            if (!other.IsAware)
                continue;
            aware++;
            if (other != member && other.IsPushing)
                pushing++;
        }
        return pushing < Mathf.Max(1, aware / 2);
    }

    // Dört kişiden kalabalıksa üçüncüsü de ateş eder
    private static int ShooterLimit()
    {
        int aware = 0;
        foreach (EnemyTactics member in Members)
            if (member.IsAware)
                aware++;
        return aware >= 4 ? MaxShooters + 1 : MaxShooters;
    }

    // Başkasının siperi ya da gittiği yer
    public static bool IsTaken(Vector3 position, EnemyTactics asker)
    {
        foreach (EnemyTactics member in Members)
            if (member != asker && (member.Goal - position).sqrMagnitude < 1.7f * 1.7f)
                return true;
        return false;
    }

    // Atış yolunda başka düşman var mı?
    public static bool IsAllyInLine(EnemyTactics shooter, Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        float length = way.magnitude;
        way /= Mathf.Max(0.01f, length);
        foreach (EnemyTactics member in Members)
        {
            if (member == shooter)
                continue;
            Vector3 body = member.transform.position + Vector3.up * 1.1f - from;
            float along = Vector3.Dot(body, way);
            if (along < 0.4f || along > length)
                continue;
            Vector3 aside = body - way * along;
            aside.y *= 0.5f;
            if (aside.sqrMagnitude < 0.45f * 0.45f)
                return true;
        }
        return false;
    }
}
