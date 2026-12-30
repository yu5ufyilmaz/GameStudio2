using System.Collections.Generic;
using DotGalacticos.Guns.Demo;
using UnityEngine;
using UnityEngine.AI;

public enum EnemyTactic
{
    [InspectorName("Rastgele (silahına göre)")]
    Random,

    [InspectorName("Siperci: siperden ateş eder, yer değiştirir")]
    Cover,

    [InspectorName("Saldırgan: üstüne yürüyerek ateş eder")]
    Rusher,

    [InspectorName("Kuşatan: yandan ve arkadan dolanır")]
    Flanker,

    [InspectorName("Nöbetçi: yerinden uzaklaşmaz")]
    Guard,
}

// Silahlı düşmanın aklı: görür, duyar, arkadaşına haber verir, siper alır, sırayla ateş eder, kuşatır, kaybettiği
// oyuncuyu arar; mermisi bitince silahını fırlatıp üstüne koşar. EnemyController her karede Think'i çağırır;
// yumruk mesafesinde sıra EnemyMelee'dedir. Bosslarda yoktur.
[DisallowMultipleComponent]
public class EnemyTactics : MonoBehaviour
{
    private enum Mood
    {
        Calm,
        Searching,
        Combat,
    }

    private enum Act
    {
        Decide,
        RunToCover,
        Hide,
        Peek,
        Fire,
        StandFire,
        Advance,
        Flank,
        Hold,
        Reload,
        Throw,
        Charge,
        FetchGun,
    }

    private const float SightAngle = 65f;
    private const float AwareSight = 45f;
    private const float FootstepRange = 3f;
    private const float EyeHeight = 1.52f;

    // Kaybettiği oyuncuya bu kadar yolu kalınca koşmayı bırakır, silahı doğrultup adım adım girer (metre)
    private const float StalkRange = 6f;
    private const float SenseInterval = 0.08f;
    private const float FetchRange = 7f;

    private EnemyController controller;
    private EnemyAim aim;
    private EnemyStance stance;
    private NavMeshAgent agent;
    private Transform player;
    private PlayerHealth playerHealth;

    private Mood mood;
    private Act act;
    private float actSince;
    private float actUntil;
    private EnemyTactic tactic;

    private float notice;
    private float nextSense;
    private bool sees;
    private float seenSince;
    private float lastSeen = float.NegativeInfinity;
    private float lastHurt = float.NegativeInfinity;
    private float alertUntil;
    private Vector3 lastKnown;
    private float callAt;

    // Oyuncuyu en son kendisi ne zaman gördü ya da ondan darbe yedi; başkasından duyduğu sayılmaz
    private float metAt = float.NegativeInfinity;

    // Odadaki arkadaşının hali gözüne çarptı; bu anda dönüp dövüşe katılır
    private float joinAt;
    private Vector3 joinPlace;

    private CoverSpot cover;
    private bool hasCover;
    private int peeks;
    private int blindPeeks;
    private float nextCoverSearch;
    private float nextCheck;

    private int shotsLeft;
    private bool isLineBlocked;
    private float nextShot;
    private float restUntil;
    private bool isReloading;
    private float reloadEnd;

    private float lastDodge;
    private Vector3 strafeGoal;
    private float nextStrafe;
    private GunPickup wanted;

    private readonly List<Vector3> searchPoints = new List<Vector3>();
    private float lookUntil;
    private float searchFrom;
    private float lookTurn;
    private bool isLooking;

    // Oyuncunun orada olduğunu biliyor
    public bool IsAware => mood == Mood.Combat;
    public bool IsCalm => mood == Mood.Calm;

    // Oyuncuyla kendisi uğraşıyor. Yalnızca haber almış olan yaymaz; yoksa iki düşman birbirini sonsuza dek uyarır
    public bool IsFacingPlayer =>
        IsAware && CanAct && (Time.time - metAt < 1f || controller.Melee != null && controller.Melee.IsEngaged);
    public bool IsFlanking => mood == Mood.Combat && act == Act.Flank && isActiveAndEnabled;
    public bool IsPushing => IsAware && act == Act.Advance && isActiveAndEnabled;
    public bool SeesPlayer => sees;
    public string StateName => mood == Mood.Combat ? act.ToString() : mood.ToString();
    public EnemyTactic Tactic => tactic;
    public float ShoulderHeight => Mathf.Lerp(1.4f, 0.95f, stance.Crouch);

    // Gittiği ya da durduğu yer; başkası aynı siperi seçmesin
    public Vector3 Goal { get; private set; }
    public float HearingRange => controller.HearingRange;

    private EnemyWeaponUse Weapon => controller.Weapon;
    private bool HasGun => Weapon != null && aim.Gun != null;
    private bool IsGuard => tactic == EnemyTactic.Guard;
    private float Distance => Flat(player.position - transform.position).magnitude;

    public void Initialize(EnemyController owner, EnemyAim gunAim, EnemyStance body)
    {
        controller = owner;
        aim = gunAim;
        stance = body;
        agent = GetComponent<NavMeshAgent>();
        Goal = transform.position;
    }

    private void OnEnable()
    {
        EnemySquad.Join(this);
    }

    private void OnDisable()
    {
        EnemySquad.Leave(this);
    }

    private void Start()
    {
        ChooseTactic();
        if (TryGetComponent(out EnemyHealth health))
            health.OnTakeDamage += OnHurt;
    }

    // Kendi seçilmediyse silahına yakışanı alır
    public void ChooseTactic()
    {
        tactic = controller.Tactic;
        if (tactic != EnemyTactic.Random)
            return;
        float roll = Random.value;
        GunType type = Weapon != null ? Weapon.Gun.Type : GunType.M1911;
        switch (type)
        {
            case GunType.Shotgun:
                tactic = roll < 0.7f ? EnemyTactic.Rusher : EnemyTactic.Flanker;
                break;
            case GunType.Kar98:
                tactic = EnemyTactic.Cover;
                break;
            case GunType.Rifle:
                tactic = roll < 0.65f ? EnemyTactic.Cover : EnemyTactic.Flanker;
                break;
            default:
                tactic = roll < 0.5f ? EnemyTactic.Cover : roll < 0.78f ? EnemyTactic.Flanker : EnemyTactic.Rusher;
                break;
        }
    }

    #region Duyular

    // Silah sesi: nereden geldiğini kabaca bilir, oyuncunun yerini bilmez
    public void Hear(Vector3 position)
    {
        if (mood == Mood.Combat || !CanAct)
            return;
        alertUntil = Time.time + 20f;
        // Zaten oraya bakıyor; her mermide aramaya baştan başlarsa yerinden kıpırdayamaz
        if (mood == Mood.Searching && Flat(position - lastKnown).magnitude < 4f)
            return;
        Vector2 miss = Random.insideUnitCircle * 1.5f;
        BeginSearch(position + new Vector3(miss.x, 0f, miss.y), Random.Range(0.4f, 1.4f), 1);
    }

    // Arkadaşı oyuncuyu gördü
    public void BeTold(Vector3 position)
    {
        if (mood == Mood.Combat)
        {
            if (!sees && Time.time - lastSeen > 1f)
                lastKnown = position;
            return;
        }
        if (!CanAct)
            return;
        lastKnown = position;
        lastSeen = Time.time;
        EnterCombat();
        restUntil = Time.time + Random.Range(0.4f, 1.2f);
    }

    // Bir olay oyuncunun yerini söyledi
    public void Alert(Transform target)
    {
        Meet(target);
        if (!CanAct)
            return;
        lastKnown = player.position;
        lastSeen = metAt = Time.time;
        if (mood != Mood.Combat)
        {
            if (mood == Mood.Searching)
                LetGo();
            EnterCombat();
        }
    }

    // Silahına bakmadan üstüne koşar: oyuncunun üstüne atlayacak düşman
    public bool IsRushing { get; set; }

    private void Meet(Transform target)
    {
        if (player == target)
            return;
        player = target;
        playerHealth = target != null ? target.GetComponent<PlayerHealth>() : null;
    }

    // Oyuncu görünür kaldıkça nişanın oturması (saniye)
    private float SettleTime => 1.4f * controller.Slowness;
    private float AimTime => Weapon.AimTime * controller.Slowness;

    private float RestTime()
    {
        return Random.Range(Weapon.RestMin, Weapon.RestMax) * controller.Slowness;
    }

    private bool CanAct => player != null && !controller.IsPassive && !controller.isDie && isActiveAndEnabled;

    private void OnHurt(int damage)
    {
        lastHurt = Time.time;
        if (!CanAct)
            return;
        // Vurulunca nişanı bozulur
        seenSince = Mathf.Max(seenSince, Time.time - SettleTime * 0.4f);
        lastKnown = player.position;
        metAt = Time.time;
        if (mood != Mood.Combat)
        {
            lastSeen = Time.time;
            EnterCombat();
        }
    }

    // Oyuncunun göğsü ya da başı görünüyor mu?
    private bool HasLine()
    {
        seesOnlyHead = false;
        Vector3 eye = transform.position + Vector3.up * Mathf.Lerp(EyeHeight, 1.02f, stance.Crouch);
        aimOffset = controller.PlayerChestPoint - player.position;
        if (IsClear(eye, controller.PlayerChestPoint))
            return true;
        // Göğsü siperde, başı dışarıda: başına nişan alır
        seesOnlyHead = IsClear(eye, controller.PlayerHeadPoint);
        if (seesOnlyHead)
            aimOffset = controller.PlayerHeadPoint - player.position;
        return seesOnlyHead;
    }

    // Oyuncunun ayağından görünen yerine
    private Vector3 aimOffset = Vector3.up * 1.12f;
    private bool seesOnlyHead;

    private static bool IsClear(Vector3 from, Vector3 to)
    {
        return !Physics.Linecast(from, to, EnemyCover.SolidMask, QueryTriggerInteraction.Ignore);
    }

    private void Sense(float distance)
    {
        if (Time.time < nextSense)
            return;
        float passed = SenseInterval;
        nextSense = Time.time + SenseInterval;
        bool wasSeen = sees;
        bool isAlive = playerHealth == null || playerHealth.CurrentHealth > 0;
        float range = mood == Mood.Combat ? AwareSight : controller.DetectionRange;
        float angle = Vector3.Angle(transform.forward, Flat(player.position - transform.position));
        bool isInView = mood == Mood.Combat || angle < SightAngle;
        sees = isAlive && distance < range && isInView && HasLine();

        if (mood == Mood.Combat)
        {
            if (sees)
            {
                if (!wasSeen && Time.time - lastSeen > 0.6f)
                    seenSince = Time.time;
                lastSeen = metAt = Time.time;
                lastKnown = player.position;
            }
            // Ateş eden oyuncunun yeri bellidir
            else if (Time.time - EnemySquad.PlayerShotAt < 0.2f && distance < HearingRange)
                lastKnown = player.position;
            if (!isAlive)
                EndCombat();
            return;
        }
        if (isAlive && HasJoined())
            return;

        // Arkasından koşarak yaklaşanı duyar
        bool isHeard = isAlive && distance < FootstepRange && controller.PlayerSpeed > 2.5f && HasLine();
        if (!sees && !isHeard)
        {
            notice = Mathf.MoveTowards(notice, 0f, passed * 0.7f);
            return;
        }
        float time = Mathf.Lerp(0.1f, 0.85f, distance / range) * (angle > 35f ? 1.7f : 1f);
        if (Time.time < alertUntil || mood == Mood.Searching)
            time *= 0.5f;
        notice += passed / time;
        if (notice < 1f)
            return;
        lastKnown = player.position;
        lastSeen = seenSince = metAt = Time.time;
        callAt = Time.time + Random.Range(0.35f, 0.7f);
        EnterCombat();
    }

    // Aynı odadaki arkadaşı oyuncuyla uğraşıyorsa arkası dönük olan da kısa süre sonra öğrenir
    private bool HasJoined()
    {
        if (EnemySquad.HasAlarmedFriend(this))
        {
            joinPlace = player.position;
            if (joinAt <= 0f)
                joinAt = Time.time + Random.Range(0.5f, 1.1f);
        }
        if (joinAt <= 0f || Time.time < joinAt)
            return false;
        joinAt = 0f;
        BeTold(joinPlace);
        return mood == Mood.Combat;
    }

    #endregion

    #region Akış

    // Düşmanı yönetiyorsa true döner; false ise EnemyController devriyeyi sürdürür
    public bool Think(Transform target, float distance)
    {
        Meet(target);
        if (player == null || agent == null || !agent.enabled || !agent.isOnNavMesh)
            return mood != Mood.Calm;

        EnemySquad.Listen(player);
        Sense(distance);
        if (callAt > 0f && Time.time >= callAt)
        {
            callAt = 0f;
            EnemySquad.Call(this, lastKnown);
        }
        FinishReload();

        switch (mood)
        {
            case Mood.Searching:
                Search();
                return mood != Mood.Calm;
            case Mood.Combat:
                Fight();
                return true;
            default:
                return false;
        }
    }

    private void EnterCombat()
    {
        if (mood == Mood.Combat)
            return;
        mood = Mood.Combat;
        joinAt = 0f;
        notice = 1f;
        hasCover = false;
        peeks = blindPeeks = 0;
        restUntil = Time.time + (HasGun ? AimTime : 0f);
        Begin(Act.Decide);
    }

    private void EndCombat()
    {
        LetGo();
        alertUntil = Time.time + 25f;
        mood = Mood.Calm;
        notice = 0f;
        controller.ReturnToDuty();
    }

    // Yumruk yumruğa dövüş başladı ya da vuruldu: elindeki işi bırakır
    public void LetGo()
    {
        if (stance != null)
            stance.Reset();
        aim.Lower();
        aim.WindUpThrow(0f);
        if (isReloading)
        {
            isReloading = false;
            aim.StopReload();
        }
        EnemySquad.StopShooting(this);
        hasCover = false;
        controller.FeetAreStepped = false;
        if (agent != null)
            agent.updateRotation = true;
        act = Act.Decide;
        actSince = Time.time;
    }

    // Tepkisi bitti; oyuncunun nerede olduğunu artık bilir
    public void Resume()
    {
        LetGo();
        if (player == null)
            return;
        lastKnown = player.position;
        lastSeen = metAt = Time.time;
        nextCoverSearch = 0f;
        if (mood != Mood.Combat)
            EnterCombat();
    }

    public void BeCalm()
    {
        if (mood == Mood.Calm)
            return;
        LetGo();
        mood = Mood.Calm;
        notice = joinAt = 0f;
    }

    private void Begin(Act next, float seconds = float.PositiveInfinity)
    {
        act = next;
        actSince = Time.time;
        actUntil = Time.time + seconds;
        nextCheck = Time.time + 0.3f;
    }

    private void Fight()
    {
        if (!HasGun && act != Act.Charge && act != Act.FetchGun)
        {
            LetGo();
            BeginUnarmed();
        }
        else if (HasGun && act != Act.Throw)
        {
            bool isRush = IsRushing || !Weapon.IsOut && WantsFists;
            if (isRush && act != Act.Charge)
            {
                LetGo();
                Begin(Act.Charge);
            }
            else if (!isRush && Weapon.IsOut)
            {
                LetGo();
                Begin(Act.Throw, 3f);
            }
            // Oyuncu eline silah aldı: o da silahına döner
            else if (!isRush && act == Act.Charge)
                Begin(Act.Decide);
        }

        switch (act)
        {
            case Act.Decide:
                Decide();
                break;
            case Act.RunToCover:
                RunToCover();
                break;
            case Act.Hide:
                Hide();
                break;
            case Act.Peek:
                Peek();
                break;
            case Act.Fire:
                FireFromCover();
                break;
            case Act.StandFire:
                StandFire();
                break;
            case Act.Advance:
                Advance();
                break;
            case Act.Flank:
                Flank();
                break;
            case Act.Hold:
                Hold();
                break;
            case Act.Reload:
                ReloadInOpen();
                break;
            case Act.Throw:
                ThrowGun();
                break;
            case Act.Charge:
                Charge();
                break;
            case Act.FetchGun:
                FetchGun();
                break;
        }
    }

    // Tabancalı kavgacı, eli boş oyuncuya yumruklarıyla gelir; uzun silahlı ateş etmeyi sürdürür
    private bool WantsFists => controller.Melee != null && !aim.IsLong && !IsGuard && controller.Melee.WantsFistFight(player);

    private void Decide()
    {
        bool isLost = !sees && Time.time - lastSeen > 1.2f;
        if (isLost && Time.time - lastSeen > 14f)
        {
            BeginSearch(lastKnown, 0f, 3);
            return;
        }

        bool isHurt = Time.time - lastHurt < 4f;
        bool likesCover = tactic == EnemyTactic.Cover || IsGuard || isHurt && Random.value < 0.7f || Weapon.NeedsReload;
        if (tactic == EnemyTactic.Flanker && !Weapon.NeedsReload && !isHurt && EnemyCover.IsReady && EnemySquad.TryFlank(this))
        {
            if (EnemyCover.FindFlank(this, lastKnown, Weapon.Ideal, out Vector3 side))
            {
                Go(side, controller.ChaseSpeed, false);
                Begin(Act.Flank, 9f);
                return;
            }
            likesCover = true;
        }
        if ((likesCover || tactic == EnemyTactic.Flanker) && TryTakeCover())
            return;

        if (Weapon.NeedsReload)
            BeginReload(Act.Reload);
        else if (sees && Distance < Weapon.Farthest)
            BeginStandFire();
        else if (IsGuard)
            Begin(Act.Hold, Random.Range(3f, 5f));
        else
            BeginAdvance();
    }

    #endregion

    #region Siper

    // leaves: şimdiki siperinden başka bir yer arar
    private bool TryTakeCover(bool leaves = false)
    {
        if (Time.time < nextCoverSearch || !EnemyCover.IsReady)
            return false;
        nextCoverSearch = Time.time + Random.Range(1.2f, 2f);
        Vector3 center = IsGuard ? controller.Post : transform.position;
        float radius = IsGuard ? controller.PostRadius : 20f;
        if (!EnemyCover.Find(this, lastKnown, Weapon.Ideal, Mathf.Max(3f, Weapon.Closest * 0.7f), center, radius, leaves, out cover))
            return false;
        hasCover = true;
        peeks = blindPeeks = 0;
        aim.Lower();
        Go(cover.Position, controller.ChaseSpeed, false);
        Begin(Act.RunToCover, 7f);
        return true;
    }

    private bool IsCoverSpoiled()
    {
        if (Time.time < nextCheck)
            return false;
        nextCheck = Time.time + 0.35f;
        return !hasCover || !EnemyCover.Hides(cover, lastKnown) || Flat(lastKnown - cover.Position).magnitude < 2.6f;
    }

    private void RunToCover()
    {
        // Diz çökmeye varmadan başlar
        float left = Flat(cover.Position - transform.position).magnitude;
        if (left < 0.35f || left < 0.9f && !agent.pathPending && agent.velocity.magnitude < 0.2f && Time.time - actSince > 0.5f)
        {
            BeginHide(Random.Range(0.35f, 1f));
            return;
        }
        if (Time.time > actUntil || IsCoverSpoiled())
            Leave();
    }

    private void Leave()
    {
        LetGo();
        nextCoverSearch = Mathf.Min(nextCoverSearch, Time.time + 0.2f);
        if (sees && HasGun && !Weapon.NeedsReload)
            BeginStandFire();
    }

    private void BeginHide(float seconds)
    {
        aim.Lower();
        EnemySquad.StopShooting(this);
        stance.Crouch = cover.IsLow ? 1f : 0f;
        stance.IsHiding = true;
        stance.IsStrafing = false;
        if (Flat(cover.Position - transform.position).sqrMagnitude > 0.04f)
            Go(cover.Position, 1.7f, true);
        else
            Stop();
        Begin(Act.Hide, seconds);
        if (Weapon.CanReload && Weapon.Clip <= Mathf.Max(1, Weapon.ClipSize / 3))
            StartReload();
    }

    private void Hide()
    {
        Face(lastKnown, 300f);
        if (!agent.isStopped && Flat(cover.Position - transform.position).sqrMagnitude < 0.03f)
            Stop();
        if (IsCoverSpoiled())
        {
            // Etrafından dolanıldı: dönüp ateş eder ya da başka yere kaçar
            Leave();
            return;
        }
        if (isReloading || Time.time < actUntil || Time.time < restUntil)
            return;
        // Üstüne ateş açılıyorsa başını çıkarmaz, ama sonsuza kadar da beklemez
        if (Time.time - EnemySquad.PlayerShotAt < 0.35f && IsAimedAt(9f) && Time.time - actUntil < 2.2f)
            return;
        if (peeks >= (IsGuard ? 6 : 3) || blindPeeks >= 2)
        {
            MoveOn();
            return;
        }
        if (!EnemySquad.TryShoot(this, 3.5f))
            return;
        peeks++;
        stance.IsHiding = false;
        stance.Crouch = cover.IsLow ? 0.12f : 0f;
        if (!cover.IsLow)
        {
            Go(cover.Peek, 1.9f, true);
            stance.Lean = Vector3.Dot(cover.Peek - cover.Position, transform.right) > 0f ? 0.6f : -0.6f;
        }
        Begin(Act.Peek, AimTime + 1.6f);
    }

    // Aynı siperde kök salmaz
    private void MoveOn()
    {
        bool isBlind = blindPeeks >= 2;
        blindPeeks = 0;
        peeks = 0;
        if (isBlind && !IsGuard)
        {
            if (!EnemySquad.TryPush(this))
            {
                // Sırası gelene kadar siperinden kollar
                BeginHide(Random.Range(0.6f, 1.2f));
                blindPeeks = 1;
                return;
            }
            LetGo();
            BeginAdvance();
            return;
        }
        nextCoverSearch = 0f;
        if (Random.value < 0.75f && TryTakeCover(true))
        {
            stance.Reset();
            return;
        }
        BeginHide(Random.Range(0.4f, 1f));
    }

    private void Peek()
    {
        AimAtPlayer();
        bool isOut = cover.IsLow || Flat(cover.Peek - transform.position).sqrMagnitude < 0.04f;
        if (isOut && !cover.IsLow)
            Stop();
        if (isOut && aim.IsOnTarget && Time.time - actSince > AimTime + 0.15f)
        {
            // Görmüyorsa bile az önce orada olan oyuncunun başını kaldırtmaz
            bool suppresses = !sees && Time.time - lastSeen < 5f && Weapon.BurstMax > 2 && Weapon.Clip > Weapon.ClipSize / 3;
            if (sees || suppresses)
            {
                blindPeeks = sees ? 0 : blindPeeks + 1;
                BeginBurst();
                Begin(Act.Fire, 4f);
                return;
            }
        }
        if (Time.time < actUntil && !(IsJustHurt && Time.time - actSince > 0.2f))
            return;
        if (!sees)
            blindPeeks++;
        BeginHide(Random.Range(0.6f, 1.4f));
    }

    private bool IsJustHurt => Time.time - lastHurt < 0.25f;

    private void FireFromCover()
    {
        AimAtPlayer();
        bool isDone = !RunBurst();
        if (!isDone && Time.time < actUntil && !IsJustHurt)
            return;
        restUntil = Time.time + RestTime();
        BeginHide(Random.Range(0.7f, 1.7f));
        // Önünde arkadaşı var: buradan hiç ateş edemez, yer değiştirir
        if (isLineBlocked)
            blindPeeks = 2;
    }

    #endregion

    #region Açıkta

    private void BeginStandFire()
    {
        aim.StopReload();
        Stop();
        nextStrafe = Time.time + Random.Range(0.1f, 0.5f);
        shotsLeft = 0;
        Begin(Act.StandFire, Random.Range(3.5f, 6f));
    }

    private void StandFire()
    {
        AimAtPlayer();
        if (sees)
            Strafe();
        else if (Time.time - lastSeen > 0.7f)
        {
            EnemySquad.StopShooting(this);
            Begin(Act.Hold, IsGuard ? Random.Range(3f, 6f) : tactic == EnemyTactic.Rusher ? 0.5f : Random.Range(1.2f, 2.8f));
            Stop();
            return;
        }

        if (shotsLeft > 0)
        {
            if (!RunBurst())
            {
                EnemySquad.StopShooting(this);
                restUntil = Time.time + RestTime();
            }
        }
        else if (Weapon.NeedsReload)
        {
            EnemySquad.StopShooting(this);
            nextCoverSearch = 0f;
            Begin(Act.Decide);
            return;
        }
        else if (sees && Time.time >= restUntil && Time.time - seenSince > AimTime && aim.IsOnTarget && EnemySquad.TryShoot(this, 2.5f))
            BeginBurst();

        // Açıkta üstüne nişan alınmış bekleyen siper arar
        bool isPressed = tactic != EnemyTactic.Rusher && (IsJustHurt || Time.time - EnemySquad.PlayerShotAt < 0.2f && IsAimedAt(7f));
        if (shotsLeft == 0 && (Time.time > actUntil || isPressed) && Time.time >= nextCoverSearch)
        {
            stance.IsStrafing = false;
            Begin(Act.Decide);
        }
    }

    // Ateş ederken durduğu yerde beklemez: yana kayar, silahının sevdiği mesafeyi korur
    private void Strafe()
    {
        if (!agent.isStopped && Flat(strafeGoal - transform.position).sqrMagnitude < 0.06f)
            Stop();
        // Nişangahın altında beklemez
        if (Time.time - lastDodge > 1.1f * controller.Slowness && IsAimedAt(4f))
        {
            lastDodge = Time.time;
            nextStrafe = Mathf.Min(nextStrafe, Time.time + Random.Range(0.1f, 0.3f));
        }
        if (Time.time < nextStrafe)
            return;
        nextStrafe = Time.time + Random.Range(0.9f, 2.1f);
        float distance = Distance;
        Vector3 forward = Flat(player.position - transform.position).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, forward) * (Random.value < 0.5f ? -1f : 1f);
        Vector3 step = side * Random.Range(0.8f, 1.8f);
        bool isCrowded = EnemySquad.IsAllyInLine(this, transform.position + Vector3.up * 1.4f, player.position + aimOffset);
        if (distance < Weapon.Closest)
            step = step * 0.5f - forward * 1.8f;
        else if (distance > Weapon.Ideal * 1.25f || tactic == EnemyTactic.Rusher && distance > Weapon.Closest + 1f)
            step = step * 0.5f + forward * 1.8f;
        else if (!isCrowded && Random.value < 0.35f)
            return;
        if (!TryStep(step) && !TryStep(-side * 1.2f))
            return;
        Go(strafeGoal, tactic == EnemyTactic.Rusher ? 2f : 1.6f, true);
    }

    private bool TryStep(Vector3 step)
    {
        Vector3 goal = transform.position + step;
        if (IsGuard && Flat(goal - controller.Post).magnitude > controller.PostRadius)
            return false;
        if (NavMesh.Raycast(transform.position, goal, out NavMeshHit edge, NavMesh.AllAreas))
            goal = edge.position - step.normalized * 0.15f;
        if (!NavMesh.SamplePosition(goal, out NavMeshHit ground, 0.4f, NavMesh.AllAreas)
            || Flat(ground.position - transform.position).sqrMagnitude < 0.16f)
            return false;
        strafeGoal = ground.position;
        return true;
    }

    private void BeginAdvance()
    {
        Go(lastKnown, controller.ChaseSpeed, false);
        Begin(Act.Advance, 12f);
    }

    private void Advance()
    {
        if (IsGuard)
        {
            Begin(Act.Hold, 3f);
            return;
        }
        // Köşeyi silahı doğrulmuş döner: görür görmez ateş eder
        bool stalks = !sees && Time.time - lastSeen > 0.8f && !agent.pathPending && agent.hasPath && agent.remainingDistance < StalkRange;
        if (stalks)
            AimAlongPath();
        else if (sees && stance.IsStrafing)
        {
            seenSince = Mathf.Min(seenSince, Time.time - AimTime * 0.6f);
            BeginStandFire();
            return;
        }
        float reach = tactic == EnemyTactic.Rusher ? Weapon.Ideal : Weapon.Ideal * 1.3f;
        if (sees && Distance < reach || sees && tactic == EnemyTactic.Cover && Distance < Weapon.Farthest)
        {
            Begin(Act.Decide);
            if (tactic == EnemyTactic.Rusher || Time.time < nextCoverSearch)
                BeginStandFire();
            return;
        }
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.4f;
            Go(lastKnown, stalks ? 1.7f : controller.ChaseSpeed, stalks);
        }
        // Oyuncunun son görüldüğü yere vardı, orada yok
        if (!sees && (Flat(lastKnown - transform.position).magnitude < 1.2f || Time.time > actUntil || HasStopped))
            BeginSearch(lastKnown, 0f, 3);
    }

    // Son bildiği yere bakar; araya duvar giriyorsa yolunun döndüğü köşeye
    private void AimAlongPath()
    {
        Vector3 target = lastKnown + aimOffset;
        if (!IsClear(transform.position + Vector3.up * EyeHeight, target) && Flat(agent.steeringTarget - transform.position).magnitude > 1f)
            target = agent.steeringTarget + aimOffset;
        Face(target, 260f);
        aim.AimAt(target);
        controller.AimPoint = target;
    }

    private bool HasStopped => Time.time - actSince > 1f && !agent.pathPending && (!agent.hasPath || agent.remainingDistance < 0.5f);

    private void Flank()
    {
        if (sees && Distance < Weapon.Closest + 1.5f || sees && Time.time - seenSince > 1f && Distance < Weapon.Ideal || HasStopped || Time.time > actUntil)
        {
            if (sees)
                BeginStandFire();
            else
                Begin(Act.Hold, Random.Range(0.6f, 1.4f));
        }
    }

    // Kaybolduğu yere nişan alıp bekler
    private void Hold()
    {
        if (agent.isStopped == false)
            Stop();
        AimAtPlayer();
        if (sees)
        {
            BeginStandFire();
            return;
        }
        if (Time.time < actUntil)
            return;
        aim.Lower();
        if (IsGuard && Time.time - lastSeen < 14f)
        {
            Begin(Act.Hold, Random.Range(3f, 5f));
            return;
        }
        if (IsGuard)
            BeginSearch(lastKnown, 0f, 1);
        else if (!EnemySquad.TryPush(this))
            Begin(Act.Hold, Random.Range(0.8f, 1.6f));
        else if (tactic == EnemyTactic.Cover && Random.value < 0.25f || Time.time - lastSeen < 6f && tactic == EnemyTactic.Flanker)
            Begin(Act.Decide);
        else
            BeginAdvance();
    }

    private void BeginReload(Act next)
    {
        StartReload();
        nextStrafe = 0f;
        Begin(next, Weapon.ReloadTime + 0.5f);
    }

    // Siper yoksa geri geri giderek doldurur
    private void ReloadInOpen()
    {
        Face(lastKnown, 260f);
        aim.Lower();
        if (Time.time >= nextStrafe)
        {
            nextStrafe = Time.time + 1f;
            Vector3 away = -Flat(lastKnown - transform.position).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, away) * (Random.value < 0.5f ? -1f : 1f);
            if (TryStep(away * 1.6f + side) || TryStep(side * 1.6f) || TryStep(-side * 1.6f))
                Go(strafeGoal, 1.7f, true);
        }
        if (!isReloading)
            Begin(Act.Decide);
    }

    #endregion

    #region Ateş ve reload

    private void StartReload()
    {
        if (isReloading)
            return;
        isReloading = true;
        reloadEnd = Time.time + Weapon.ReloadTime;
        aim.Reload(Weapon.ReloadTime);
        controller.PlayReloadSound();
    }

    private void FinishReload()
    {
        if (!isReloading || Time.time < reloadEnd)
            return;
        isReloading = false;
        if (Weapon == null)
            return;
        Weapon.Reloaded();
        controller.SyncAmmo();
    }

    private void AimAtPlayer()
    {
        // Hedefi gövdesiyle izler; gövde dönmeye yetişemezse silah da şaşar
        Vector3 target = (sees ? player.position : lastKnown) + aimOffset;
        Face(target, 260f);
        aim.AimAt(target);
        controller.AimPoint = target;
    }

    private void BeginBurst()
    {
        shotsLeft = Mathf.Min(Weapon.Clip, Random.Range(Weapon.BurstMin, Weapon.BurstMax + 1));
        // Yakında tetiğe asılır
        if (Weapon.BurstMax > 2 && Distance < 6f)
            shotsLeft = Mathf.Min(Weapon.Clip, shotsLeft + 2);
        nextShot = Time.time;
        isLineBlocked = false;
    }

    // Seri bitince false döner
    private bool RunBurst()
    {
        if (shotsLeft <= 0 || Weapon.Clip <= 0)
        {
            shotsLeft = 0;
            return false;
        }
        if (Time.time < nextShot || !controller.CanPullTrigger)
            return true;
        bool isFacing = Vector3.Angle(transform.forward, Flat(controller.AimPoint - transform.position)) < 50f;
        if (!isFacing || !aim.IsOnTarget)
            return true;
        if (EnemySquad.IsAllyInLine(this, aim.Muzzle, controller.AimPoint))
        {
            // Arkadaşı önüne geçti: seriyi keser, yana kayar
            shotsLeft = 0;
            nextStrafe = 0f;
            isLineBlocked = true;
            return false;
        }

        // İlk mermiler ıskalar, oyuncu görünür kaldıkça nişan oturur
        float settled = Mathf.Clamp01((Time.time - seenSince) / SettleTime);
        float error = sees ? Mathf.Lerp(1.9f, 0.9f, settled) : 2.4f;
        if (seesOnlyHead)
            error *= 0.8f;
        if (stance.IsStrafing)
            error *= 1.35f;
        controller.Shoot(error);
        shotsLeft--;
        nextShot = Time.time + Weapon.Interval * Random.Range(0.92f, 1.15f);
        return shotsLeft > 0;
    }

    // Oyuncunun nişangahı bu düşmanın üstünde mi?
    private bool IsAimedAt(float degrees)
    {
        return Vector3.Angle(Flat(player.forward), Flat(transform.position - player.position)) < degrees;
    }

    #endregion

    #region Mermisi bitince

    private void BeginUnarmed()
    {
        wanted = null;
        // Baştan silahsız konan düşman silaha koşmaz, yumruklarıyla gelir
        if (IsRushing || controller.IsUnarmed)
        {
            Begin(Act.Charge);
            return;
        }
        float nearest = FetchRange;
        foreach (GunPickup gun in GunPickup.All)
        {
            // Dibindeki oyuncuya sırtını dönüp silaha koşmaz
            if (gun == null || gun.Gun == null || gun.Gun.ModelPrefab == null || gun.IsEmpty || !gun.TryGetComponent(out Rigidbody _))
                continue;
            float away = Flat(gun.transform.position - transform.position).magnitude;
            if (away < nearest && Flat(gun.transform.position - player.position).magnitude > 3f && Distance > 4f)
            {
                nearest = away;
                wanted = gun;
            }
        }
        if (wanted == null)
        {
            Begin(Act.Charge);
            return;
        }
        Go(wanted.transform.position, controller.ChaseSpeed, false);
        Begin(Act.FetchGun, 4f);
    }

    private void FetchGun()
    {
        if (wanted == null || Time.time > actUntil || Distance < 2.5f)
        {
            Begin(Act.Charge);
            return;
        }
        if (Flat(wanted.transform.position - transform.position).magnitude > 0.8f)
            return;
        controller.TakeLoose(wanted);
        wanted = null;
        ChooseTactic();
        restUntil = Time.time + 0.8f;
        Begin(Act.Decide);
    }

    private const float ThrowWindup = 0.42f;
    private float windUp;

    // Boş silahını oyuncunun yüzüne fırlatır; göremiyorsa ya da dibindeyse yere bırakır
    private void ThrowGun()
    {
        if (Time.time - actSince < 0.02f)
            windUp = 0f;
        Stop();
        Face(lastKnown, 420f);
        float distance = Distance;
        bool canThrow = sees && distance > 2f && distance < 13f;
        if (canThrow)
            windUp += Time.deltaTime / ThrowWindup;
        aim.WindUpThrow(Mathf.SmoothStep(0f, 1f, windUp));
        if (windUp < 1f && Time.time < actUntil && (canThrow || Time.time - actSince < 0.6f))
            return;
        aim.WindUpThrow(0f);
        Vector3 target = player.position + Vector3.up * 1.3f;
        if (windUp >= 1f)
            controller.ThrowWeapon(target);
        else
            controller.DropWeapon(transform.forward * 0.8f + Vector3.up * 0.6f);
        Begin(Act.Charge);
    }

    // Üstüne koşar; yumruk mesafesine girince EnemyMelee devralır
    private void Charge()
    {
        if (!sees && Time.time - lastSeen > 4f && Flat(lastKnown - transform.position).magnitude < 1.2f)
        {
            BeginSearch(lastKnown, 0f, 3);
            return;
        }
        if (Time.time < nextCheck && Time.time - actSince > 0.05f)
            return;
        nextCheck = Time.time + 0.2f;
        Go(sees ? player.position : lastKnown, controller.ChaseSpeed * 1.2f, false);
    }

    #endregion

    #region Arama

    // after: kaç saniye sonra yola çıkar, extra: çevrede kaç yere daha bakar
    private void BeginSearch(Vector3 position, float after, int extra)
    {
        LetGo();
        mood = Mood.Searching;
        notice = Mathf.Min(notice, 0.4f);
        searchFrom = Time.time + after;
        searchPoints.Clear();
        isLooking = false;
        lastKnown = position;
        bool isTooFar = IsGuard && Flat(position - controller.Post).magnitude > controller.PostRadius;
        if (!isTooFar)
        {
            AddSearchPoint(position, 2.5f);
            for (int i = 0; i < extra * 3 && searchPoints.Count < extra + 1; i++)
            {
                Vector2 aside = Random.insideUnitCircle.normalized * Random.Range(3f, 7f);
                AddSearchPoint(position + new Vector3(aside.x, 0f, aside.y), 1f);
            }
        }
        Stop();
        lookUntil = searchFrom + (isTooFar ? 4f : 0f);
    }

    private void AddSearchPoint(Vector3 position, float reach)
    {
        if (!NavMesh.SamplePosition(position, out NavMeshHit ground, reach, NavMesh.AllAreas))
            return;
        if (IsGuard && Flat(ground.position - controller.Post).magnitude > controller.PostRadius)
            return;
        if (EnemySquad.WalkDistance(transform.position, ground.position, 40f) < 40f)
            searchPoints.Add(ground.position);
    }

    private void Search()
    {
        aim.CarryReady();
        if (Time.time < searchFrom || Time.time < lookUntil)
        {
            // Durup sesin geldiği yana, sonra sağa sola bakar
            float sweep = isLooking ? Mathf.Sin((Time.time + lookTurn) * 1.9f) * 55f : 0f;
            Vector3 way = isLooking ? lookWay : Flat(lastKnown - transform.position);
            if (way.sqrMagnitude > 0.01f)
                Face(transform.position + Quaternion.Euler(0f, sweep, 0f) * way.normalized * 5f, 150f);
            return;
        }
        if (isLooking || searchPoints.Count == 0)
        {
            isLooking = false;
            if (searchPoints.Count == 0)
            {
                alertUntil = Time.time + 25f;
                BeCalm();
                controller.ReturnToDuty();
                return;
            }
        }

        if (agent.isStopped)
        {
            Go(searchPoints[0], Mathf.Max(controller.PatrolSpeed * 1.5f, 2f), false);
            Begin(Act.Decide, 12f);
            return;
        }
        if (agent.pathPending || agent.remainingDistance > 0.6f && Time.time < actUntil)
            return;
        searchPoints.RemoveAt(0);
        Stop();
        isLooking = true;
        lookWay = transform.forward;
        lookTurn = Random.value * 6f;
        lookUntil = Time.time + Random.Range(1.4f, 2.6f);
    }

    private Vector3 lookWay = Vector3.forward;

    #endregion

    #region Hareket

    // steps: yüzü oyuncudayken adım adım; değilse gittiği yöne dönüp koşar
    private void Go(Vector3 goal, float speed, bool steps)
    {
        Goal = goal;
        agent.isStopped = false;
        agent.speed = controller.Limited(speed);
        agent.updateRotation = !steps;
        stance.IsStrafing = steps;
        controller.FeetAreStepped = steps;
        if (!steps)
        {
            stance.Crouch = 0f;
            stance.IsHiding = false;
            stance.Lean = 0f;
        }
        agent.SetDestination(goal);
    }

    private void Stop()
    {
        Goal = transform.position;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        agent.updateRotation = false;
        stance.IsStrafing = mood == Mood.Combat;
        controller.FeetAreStepped = stance.IsStrafing;
    }

    private void Face(Vector3 point, float speed)
    {
        Vector3 way = Flat(point - transform.position);
        if (agent.updateRotation || way.sqrMagnitude < 0.01f)
            return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(way), speed * Time.deltaTime);
    }

    private static Vector3 Flat(Vector3 vector)
    {
        vector.y = 0f;
        return vector;
    }

    #endregion
}
