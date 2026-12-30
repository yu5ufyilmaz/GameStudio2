using DotGalacticos.Sound;
using DotGalacticos.Melee;
using UnityEngine;
using UnityEngine.AI;

namespace DotGalacticos.Melee
{
    public enum MeleeStyle
    {
        [InspectorName("Rastgele")]
        Random,

        [InspectorName("Acemi: tek tek vurur, az bloklar, silahı varsa geri kaçar")]
        Rookie,

        [InspectorName("Kavgacı: seri atar, bloklar, savuşturur")]
        Brawler,

        [InspectorName("İri: yavaş ve ağır; dengesi bozulmadan yakalanmaz")]
        Heavy,
    }
}

// Düşmanın yakın dövüş aklı: yaklaşır, etrafında döner, sırası gelince vuruşunu göstererek kurup atar, bloklar.
// Oyuncuyla aynı vuruş dosyalarını (MeleeMove) ve aynı denge kurallarını kullanır. EnemyReactions ekler,
// EnemyController her karede Think'i çağırır.
[DisallowMultipleComponent]
public class EnemyMelee : MonoBehaviour
{
    private enum Phase
    {
        Stalk,
        Windup,
        Strike,
        Contact,
        Recover,

        // Oyuncunun yakasına yapıştı
        Grip,
    }

    // Bir düşman tipinin dövüş karakteri
    private struct Character
    {
        public float Windup; // Vuruşu göstererek kurma süresi (saniye); yönün okunması için 0.45'in altına inmez
        public float RestMin;
        public float RestMax;
        public float Block; // Bloklama olasılığı
        public float Parry; // Blokladığında savuşturma olasılığı
        public float Damage;
        public float Balance;
        public float Health;
        public float Speed;
        public Hit[][] Combos;
    }

    private struct Hit
    {
        public StrikeKind Kind;
        public bool IsRight;

        public Hit(StrikeKind kind, bool right)
        {
            Kind = kind;
            IsRight = right;
        }
    }

    // Vuruşun dışarıdan görünen hali; sağ el için yazılır
    private struct Swing
    {
        public FightPose Windup;
        public FightPose Contact;
        public FightPose Through;
        public Vector3 Arc;
        public float ExtraWindup;
        public float Strike;
        public float Recover;
        public float Range; // Oyuncunun ortasına en uzak mesafe (metre)
        public Vector3 Aim; // Oyuncunun gözünden vurulacak yere: x vuran elin tarafına, z düşmana doğru
    }

    private static readonly Swing Straight = new Swing
    {
        Windup = FightPose.StraightWindup, Contact = FightPose.StraightHit, Through = FightPose.StraightHit,
        Strike = 0.11f, Recover = 0.42f, Range = 1.35f, Aim = new Vector3(0.03f, -0.07f, 0.23f),
    };
    private static readonly Swing Hook = new Swing
    {
        Windup = FightPose.HookWindup, Contact = FightPose.HookHit, Through = FightPose.HookThrough,
        Arc = new Vector3(0.16f, 0.02f, 0.06f), ExtraWindup = 0.04f, Strike = 0.15f, Recover = 0.55f, Range = 1.25f,
        Aim = new Vector3(0.13f, -0.05f, 0.17f),
    };
    private static readonly Swing Uppercut = new Swing
    {
        Windup = FightPose.UppercutWindup, Contact = FightPose.UppercutHit, Through = FightPose.UppercutThrough,
        Arc = new Vector3(0f, -0.08f, 0.08f), ExtraWindup = 0.06f, Strike = 0.15f, Recover = 0.6f, Range = 1.2f,
        Aim = new Vector3(0.02f, -0.24f, 0.2f),
    };
    private static readonly Swing Kick = new Swing
    {
        Windup = FightPose.KickWindup, Contact = FightPose.KickHit, Through = FightPose.KickWindup,
        ExtraWindup = 0.1f, Strike = 0.17f, Recover = 0.62f, Range = 1.5f, Aim = new Vector3(0.16f, -0.62f, 0.2f),
    };

    private static readonly Swing Shove = new Swing
    {
        Windup = FightPose.ShoveWindup, Contact = FightPose.ShoveHit, Through = FightPose.ShoveHit,
        Strike = 0.13f, Recover = 0.5f, Range = 1.3f, Aim = new Vector3(0f, -0.33f, 0.16f),
    };
    private static readonly Swing Grab = new Swing
    {
        Windup = FightPose.GrabWindup, Contact = FightPose.GrabHit, Through = FightPose.GrabMiss,
        ExtraWindup = 0.12f, Strike = 0.17f, Recover = 0.75f, Range = 1.25f, Aim = new Vector3(0f, -0.27f, 0.12f),
    };

    private static readonly Hit LS = new Hit(StrikeKind.Straight, false);
    private static readonly Hit RS = new Hit(StrikeKind.Straight, true);
    private static readonly Hit LH = new Hit(StrikeKind.Hook, false);
    private static readonly Hit RH = new Hit(StrikeKind.Hook, true);
    private static readonly Hit UC = new Hit(StrikeKind.Uppercut, true);
    private static readonly Hit KK = new Hit(StrikeKind.Kick, true);
    private static readonly Hit SV = new Hit(StrikeKind.Shove, true);
    private static readonly Hit GR = new Hit(StrikeKind.Grab, true);

    private static readonly Character Rookie = new Character
    {
        Windup = 0.55f, RestMin = 1.5f, RestMax = 2.7f, Block = 0.16f, Parry = 0f, Damage = 0.8f,
        Balance = 85f, Health = 1f, Speed = 1.5f,
        Combos = new[] { new[] { LS }, new[] { RS }, new[] { RH }, new[] { LS, RS }, new[] { SV } },
    };
    private static readonly Character Brawler = new Character
    {
        Windup = 0.46f, RestMin = 0.6f, RestMax = 1.4f, Block = 0.42f, Parry = 0.25f, Damage = 1f,
        Balance = 110f, Health = 1.15f, Speed = 2f,
        Combos = new[]
        {
            new[] { LS, RS, LH }, new[] { RH, LH }, new[] { LS, KK }, new[] { LS, UC }, new[] { RS, LH, KK }, new[] { LS, RS },
            new[] { LS, GR }, new[] { GR }, new[] { LS, SV, KK },
        },
    };
    private static readonly Character Heavy = new Character
    {
        Windup = 0.62f, RestMin = 1.1f, RestMax = 2f, Block = 0.28f, Parry = 0f, Damage = 1.25f,
        Balance = 170f, Health = 1.5f, Speed = 1.35f,
        Combos = new[] { new[] { RH }, new[] { KK }, new[] { UC }, new[] { LH, RH }, new[] { RS, UC }, new[] { GR }, new[] { SV, RH } },
    };

    private const float EngageRange = 2.8f;
    private const float LeaveRange = 4.8f;

    // Uzun silahlı düşman dibine girilene kadar ateş eder
    private const float LongGunRange = 1.6f;
    private const float FistLeaveRange = 9f;
    private const float AttackDistance = 1.2f;
    private const float WaitDistance = 2.3f;
    private const float ClosestDistance = 0.92f;

    // Yakaladığı oyuncuyu tuttuğu mesafe (metre), diz attığı ve ittiği an (saniye)
    private const float GripDistance = 0.8f;
    private const float GripKneeAt = 0.55f;
    private const float GripShoveAt = 1.15f;
    private const float GripWindup = 0.2f;

    // Bloğun arkasına saklanan oyuncuyu yakalamayı ya da itmeyi deneme olasılığı
    private const float OpenGuard = 0.55f;

    // Blok kolu bu kadar sürede yerine gelir; daha geç kalırsa vuruş geçer (saniye)
    private const float BlockRaise = 0.06f;

    // Görüş çizgisi: Default, Obstacle, Ground, Probs
    private const int WallMask = (1 << 0) | (1 << 7) | (1 << 8) | (1 << 16);

    private EnemyController controller;
    private EnemyReactions reactions;
    private EnemyAim aim;
    private EnemyFightPose pose;
    private NavMeshAgent agent;
    private Fighter fighter;
    private Character character;

    private Transform player;
    private PlayerMelee opponent;
    private Phase phase;
    private float phaseEnd;
    private Hit[] combo;
    private int comboIndex;
    private Hit hit;
    private Swing swing;
    private BlowResult lastResult;
    private float nextAttack;
    private float gripSince;
    private bool isKneeing;
    private bool hasKneed;
    private bool isPushing;
    private float engageAgain;
    private float retreatUntil;
    private float circleSide = 1f;
    private float nextCircle;

    private BlockSide block;
    private float blockedSince;
    private float blockUntil;
    private bool willParry;
    private StrikeKind lastSeenKind;
    private bool lastSeenRight;
    private int repeats;
    private int hitsInRow;
    private float lastHitTime;

    public MeleeStyle Style { get; private set; }

    // Eğitimdeki düşman (LessonStep): bloklamaz, tutuştan sıyrılmaz. Receive: vurmaz, dibinde durup dayak yer.
    // Attack: ağır ağır, tek tek vurur ki blok ve savuşturma denenebilsin.
    public enum Lesson
    {
        None,
        Receive,
        Attack,
    }

    private static readonly Hit[][] LessonCombos = { new[] { LS }, new[] { RS }, new[] { RH }, new[] { LH } };
    private const float LessonWindup = 0.75f;
    private const float LessonRest = 0.9f;
    private const float LessonDistance = 1.5f;

    private Lesson lesson;

    public void Teach(Lesson part)
    {
        if (lesson == part)
            return;
        lesson = part;
        nextAttack = Time.time + (part == Lesson.Attack ? 1f : 0.4f);
    }
    public bool IsEngaged { get; private set; }
    public bool HasGun => aim != null && aim.Gun != null;
    public bool IsGripping => phase == Phase.Grip && IsEngaged && isActiveAndEnabled;

    // Oyuncunun kurtulmak için Q'ya kaç kez basması gerekir
    public int GripStrength => Style == MeleeStyle.Heavy ? 5 : 3;
    public Vector3 FacePoint => reactions.HeadPoint;

    // Bir vuruş yolda mı? isOnRight: oyuncunun sağına geliyor, timeLeft: değmesine kalan süre (saniye)
    public bool IsStriking(out StrikeKind kind, out bool isOnRight, out float timeLeft)
    {
        kind = hit.Kind;
        isOnRight = !hit.IsRight;
        timeLeft = phaseEnd - Time.time + (phase == Phase.Windup ? swing.Strike : 0f);
        return IsEngaged && IsAttacking;
    }

    private bool IsAttacking => phase == Phase.Windup || phase == Phase.Strike;
    private MeleeSettings Settings => MeleeSettings.Current;

    public void Initialize(EnemyController owner, EnemyReactions body, EnemyAim gunAim, EnemyFightPose fightPose, Fighter core)
    {
        controller = owner;
        reactions = body;
        aim = gunAim;
        pose = fightPose;
        fighter = core;
        agent = GetComponent<NavMeshAgent>();
        circleSide = Random.value < 0.5f ? -1f : 1f;
    }

    private void Start()
    {
        Style = controller.Style;
        if (Style == MeleeStyle.Random)
        {
            float roll = Random.value;
            Style = roll < 0.45f ? MeleeStyle.Rookie : roll < 0.8f ? MeleeStyle.Brawler : MeleeStyle.Heavy;
        }
        character = Style == MeleeStyle.Heavy ? Heavy : Style == MeleeStyle.Brawler ? Brawler : Rookie;
        fighter.SetMaxBalance(character.Balance);
        EnemyHealth health = GetComponent<EnemyHealth>();
        if (character.Health > 1f && health.CurrentHealth == health.MaxHealth)
        {
            health.MaxHealth = Mathf.RoundToInt(health.MaxHealth * character.Health);
            health.CurrentHealth = health.MaxHealth;
        }
    }

    private void OnDisable()
    {
        MeleeRing.Release(this);
    }

    // Uzaktan ateş etmek yerine dövüşmeye mi gelir?
    public bool WantsFistFight(Transform target)
    {
        if (!HasGun)
            return true;
        Meet(target);
        return Style != MeleeStyle.Rookie && opponent != null && opponent.IsUnarmed;
    }

    private void Meet(Transform target)
    {
        if (player == target)
            return;
        player = target;
        opponent = target != null ? target.GetComponent<PlayerMelee>() : null;
    }

    // Dövüş sürerken true döner; EnemyController o karede başka bir şey yapmaz
    public bool Think(Transform target, float distance)
    {
        Meet(target);
        if (opponent == null || !opponent.IsAlive || agent == null || !agent.enabled || !agent.isOnNavMesh)
        {
            Disengage();
            return false;
        }

        if (!IsEngaged)
        {
            if (distance > (aim.IsLong ? LongGunRange : EngageRange) || Time.time < engageAgain || !CanSee())
                return false;
            IsEngaged = true;
            // Tüfekle yumruklaşılmaz: yere atar, ellerini kullanır
            if (aim.IsLong)
                aim.LoseGun(transform.right * 1.2f + Vector3.up * 0.5f);
            agent.updateRotation = false;
            phase = Phase.Stalk;
            pose.MoveTo(FightPose.Guard, 0.25f);
            nextAttack = Mathf.Max(nextAttack, Time.time + Random.Range(0.35f, 0.9f));
        }
        else if (!IsAttacking && distance > (HasGun ? LeaveRange : FistLeaveRange))
        {
            Disengage();
            return false;
        }

        MeleeRing.Touch();
        controller.Remember(player.position);
        switch (phase)
        {
            case Phase.Stalk:
                Stalk();
                break;
            case Phase.Windup:
                WindUp();
                break;
            case Phase.Strike:
                Strike();
                break;
            case Phase.Contact:
                if (Time.time >= phaseEnd)
                    Recover();
                break;
            case Phase.Recover:
                Face(120f);
                if (Time.time >= phaseEnd)
                    NextHit();
                break;
            case Phase.Grip:
                Grip();
                break;
        }
        return true;
    }

    private void Update()
    {
        if (reactions == null || !reactions.IsReady)
            return;
        pose.IsOn = (IsEngaged || reactions.IsDazed || reactions.IsHeld || reactions.IsLeaping) && reactions.CanPose;
        // Sıçrarken duruşu, bakışı ve parmakları EnemyPounce yönetir
        if (reactions.IsLeaping)
        {
            pose.Unsteady = 0f;
            block = BlockSide.None;
            return;
        }
        pose.Unsteady = Mathf.MoveTowards(pose.Unsteady, reactions.IsDazed ? 1f : reactions.IsHeld ? 0.6f : 0f, 3f * Time.deltaTime);
        // Tutan ve iten el yumruk değildir
        bool isOpenHanded = (IsAttacking || phase == Phase.Contact) && IsTwoHanded(hit.Kind);
        float fists = !pose.IsOn || reactions.IsDazed || isOpenHanded && phase != Phase.Grip ? 0f : phase == Phase.Grip ? 0.75f : 1f;
        aim.Fists = Mathf.MoveTowards(aim.Fists, fists, 7f * Time.deltaTime);
        if (opponent != null)
            pose.LookPoint = opponent.EyePosition;
        else
            pose.LookPoint = transform.position + transform.forward * 3f + Vector3.up * 1.55f;

        // Kapanan blok gard duruşuna döner
        if (block != BlockSide.None && Time.time >= blockUntil)
        {
            block = BlockSide.None;
            if (!reactions.IsDazed && !reactions.IsHeld && !IsAttacking)
                pose.MoveTo(FightPose.Guard, 0.16f);
        }
        if (Time.time - lastHitTime > 1.4f)
            hitsInRow = 0;
    }

    private bool CanSee()
    {
        return !Physics.Linecast(
            reactions.ChestPoint, opponent.EyePosition, WallMask, QueryTriggerInteraction.Ignore);
    }

    // Dövüşü bırakır; EnemyController düşman edilgen olunca da çağırır
    public void Disengage()
    {
        if (!IsEngaged)
            return;
        IsEngaged = false;
        phase = Phase.Stalk;
        if (agent != null)
            agent.updateRotation = true;
        pose.IsFrozen = false;
        MeleeRing.Release(this);
    }

    #region Hareket

    private Vector3 ToPlayer
    {
        get
        {
            Vector3 way = player.position - transform.position;
            way.y = 0f;
            return way;
        }
    }

    private void Face(float speed)
    {
        Vector3 way = ToPlayer;
        if (way.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.LookRotation(way), speed * Time.deltaTime);
    }

    private Vector3 moving;

    private void Walk(Vector3 velocity)
    {
        moving = Vector3.Lerp(moving, velocity, 1f - Mathf.Exp(-9f * Time.deltaTime));
        if (moving.sqrMagnitude > 0.0004f)
            agent.Move(moving * Time.deltaTime);
    }

    // Vuruş mesafesinin dışında dolaşır, sırası gelince yaklaşır
    private void Stalk()
    {
        Face(260f);
        float distance = ToPlayer.magnitude;
        Vector3 forward = ToPlayer.normalized;
        Vector3 side = Vector3.Cross(Vector3.up, forward);

        bool isRetreating = Time.time < retreatUntil;
        bool hasTurn = !isRetreating && lesson != Lesson.Receive && Time.time >= nextAttack && (MeleeRing.HasTurn(this) || MeleeRing.TryTake(this));
        if (Time.time >= nextCircle)
        {
            nextCircle = Time.time + Random.Range(1.2f, 3f);
            circleSide = Random.value < 0.25f ? 0f : Random.value < 0.5f ? -1f : 1f;
        }

        float want = isRetreating ? LeaveRange + 1f : hasTurn ? AttackDistance : lesson != Lesson.None ? LessonDistance : WaitDistance;
        float gap = distance - want;
        float speed = character.Speed * (isRetreating ? 1.2f : hasTurn && gap > 1.2f ? 1.5f : 1f);
        Vector3 velocity = forward * Mathf.Clamp(gap * 3f, -speed, speed);
        if (!hasTurn && !isRetreating)
            velocity += side * (circleSide * 0.55f);
        velocity += KeepApart();
        // Blok tutarken yerinde durur
        Walk(block != BlockSide.None ? Vector3.zero : velocity);

        if (hasTurn && block == BlockSide.None && gap < 0.2f && Vector3.Angle(transform.forward, forward) < 25f && !opponent.IsUntouchable)
        {
            combo = character.Combos[Random.Range(0, character.Combos.Length)];
            if (opponent.IsBlocking && Style != MeleeStyle.Rookie && Random.value < OpenGuard)
                combo = Random.value < 0.6f ? GuardGrab : GuardShove;
            if (lesson != Lesson.None)
                combo = LessonCombos[Random.Range(0, LessonCombos.Length)];
            comboIndex = 0;
            BeginHit();
        }
    }

    private static readonly Hit[] GuardGrab = { GR };
    private static readonly Hit[] GuardShove = { SV, RS };

    private static readonly Collider[] near = new Collider[16];

    // Bekleyenler üst üste binmez
    private Vector3 KeepApart()
    {
        Vector3 push = Vector3.zero;
        int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, 1.3f, near, 1 << 9, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (near[i].transform == transform || !near[i].TryGetComponent(out EnemyController _))
                continue;
            Vector3 away = transform.position - near[i].transform.position;
            away.y = 0f;
            push += away.normalized * Mathf.Max(0f, 1.3f - away.magnitude);
        }
        return Vector3.ClampMagnitude(push * 1.6f, 1.2f);
    }

    #endregion

    #region Vuruş

    private static bool IsTwoHanded(StrikeKind kind) => kind == StrikeKind.Shove || kind == StrikeKind.Grab;

    private static Swing SwingOf(StrikeKind kind)
    {
        switch (kind)
        {
            case StrikeKind.Shove:
                return Shove;
            case StrikeKind.Grab:
                return Grab;
            case StrikeKind.Hook:
                return Hook;
            case StrikeKind.Uppercut:
                return Uppercut;
            case StrikeKind.Kick:
                return Kick;
            default:
                return Straight;
        }
    }

    private FightPose Side(FightPose right) => hit.IsRight ? right : right.Mirror();

    private void BeginHit()
    {
        hit = combo[comboIndex];
        swing = SwingOf(hit.Kind);
        phase = Phase.Windup;
        float windup = Mathf.Max(0.45f, character.Windup * (comboIndex > 0 ? 0.85f : 1f)) + swing.ExtraWindup;
        if (lesson != Lesson.None)
            windup = LessonWindup;
        windup *= Settings.EnemyWindup;
        phaseEnd = Time.time + windup;
        fighter.State = FighterState.Windup;
        pose.StrikesRight = hit.IsRight;
        // Kol önce hızla kurulur, kalan sürede geride bekler: oyuncu yönü okur
        pose.MoveTo(Side(swing.Windup), windup * 0.6f, 0.7f);
    }

    private void WindUp()
    {
        Face(240f);
        Lunge(Mathf.Max(0.05f, phaseEnd - Time.time) + swing.Strike, 1.3f);
        AimStrike();
        if (Time.time < phaseEnd)
            return;
        phase = Phase.Strike;
        phaseEnd = Time.time + swing.Strike;
        fighter.State = FighterState.Strike;
        pose.MoveTo(Side(swing.Contact), swing.Strike, 1.7f, swing.Arc);
        float weight = Settings.Get(hit.Kind, hit.IsRight).Weight;
        Play(Settings.Whoosh, 0.5f, 1.05f - 0.12f * weight);
    }

    private void Strike()
    {
        // Vuruş çıktıktan sonra artık oyuncuyu izlemez: kenara çekilen kurtulur
        Lunge(Mathf.Max(0.02f, phaseEnd - Time.time), 3.4f);
        AimStrike();
        if (Time.time < phaseEnd)
            return;
        LandHit();
    }

    // Vuruşun değeceği an oyuncunun dibinde olacak kadar ilerler
    private void Lunge(float timeLeft, float maxSpeed)
    {
        float gap = ToPlayer.magnitude - ClosestDistance;
        if (gap <= 0f)
        {
            moving = Vector3.zero;
            return;
        }
        moving = transform.forward * Mathf.Min(gap / timeLeft, maxSpeed);
        agent.Move(moving * Time.deltaTime);
    }

    private void AimStrike()
    {
        Vector3 back = -ToPlayer.normalized;
        // Düşmanın sağı oyuncuya göre soldur; ikisi de aynı dünya yönü
        Vector3 side = transform.right * (hit.IsRight ? 1f : -1f);
        // Blokta yumruk kollarda durur, yüze girmez
        float cover = opponent.IsBlocking && !IsTwoHanded(hit.Kind) ? 0.14f : 0f;
        pose.StrikePoint = opponent.EyePosition + side * swing.Aim.x + Vector3.up * swing.Aim.y + back * (swing.Aim.z + cover);
    }

    private void LandHit()
    {
        Vector3 way = ToPlayer;
        bool isInReach = way.magnitude <= swing.Range && Vector3.Angle(transform.forward, way) < 42f && CanSee();
        lastResult = BlowResult.Missed;
        MeleeMove move = Settings.Get(hit.Kind, hit.IsRight);
        if (hit.Kind == StrikeKind.Grab)
        {
            if (isInReach)
                lastResult = opponent.ReceiveGrab(this);
            if (lastResult == BlowResult.Body)
            {
                BeginGrip();
                return;
            }
        }
        else if (isInReach)
        {
            Vector3 side = transform.right * (hit.IsRight ? 1f : -1f);
            Vector3 direction =
                hit.Kind == StrikeKind.Hook || hit.Kind == StrikeKind.Kick ? -side * 0.9f + transform.forward * 0.45f
                : hit.Kind == StrikeKind.Uppercut ? Vector3.up + transform.forward * 0.6f
                : transform.forward;
            int before = controller.PlayerHealthNow;
            lastResult = opponent.ReceiveBlow(
                new IncomingBlow
                {
                    Move = move,
                    Kind = hit.Kind,
                    // Karşı karşıya durduklarından düşmanın sağı oyuncunun soludur
                    IsOnRight = !hit.IsRight,
                    Damage = move.Damage * character.Damage * Settings.EnemyDamage,
                    Direction = direction.normalized,
                    Point = pose.StrikePoint,
                    IsGun = HasGun && hit.IsRight && hit.Kind != StrikeKind.Kick && !IsTwoHanded(hit.Kind),
                    Attacker = this,
                }
            );
            controller.ReportHurt(before);
        }

        if (lastResult == BlowResult.Parried)
        {
            Deflect();
            return;
        }
        phase = Phase.Contact;
        fighter.State = FighterState.Contact;
        bool isStopped = lastResult != BlowResult.Missed;
        pose.IsFrozen = isStopped;
        phaseEnd = Time.time + (isStopped ? move.Freeze * Settings.Freeze : 0f);
        if (lastResult == BlowResult.Blocked)
            fighter.LoseBalance(8f);
    }

    private void Recover()
    {
        phase = Phase.Recover;
        fighter.State = FighterState.Recovery;
        pose.IsFrozen = false;
        bool goesOn = comboIndex + 1 < combo.Length && ToPlayer.magnitude < 1.8f;
        float time = goesOn ? 0.14f
            : swing.Recover * (lastResult == BlowResult.Missed ? 1.35f : lastResult == BlowResult.Blocked ? 1.15f : 1f);
        phaseEnd = Time.time + time;
        if (lastResult == BlowResult.Blocked)
            pose.MoveTo(FightPose.Guard, Mathf.Min(time, 0.35f), 0.6f);
        else
            pose.MoveTo(Side(swing.Through), Mathf.Min(0.13f, time), 0.6f);
    }

    private void NextHit()
    {
        if (comboIndex + 1 < combo.Length && ToPlayer.magnitude < 1.8f && !opponent.IsUntouchable)
        {
            comboIndex++;
            BeginHit();
            return;
        }
        phase = Phase.Stalk;
        fighter.State = FighterState.Ready;
        pose.MoveTo(FightPose.Guard, 0.3f);
        moving = Vector3.zero;
        nextAttack = Time.time + (lesson != Lesson.None ? LessonRest : Random.Range(character.RestMin, character.RestMax) * Settings.EnemyRest);
        MeleeRing.Release(this);
        // Acemi, silahı varsa dövüşü uzatmaz: geri çekilip ateş eder
        if (Style == MeleeStyle.Rookie && HasGun && Random.value < 0.35f)
        {
            retreatUntil = Time.time + 2.2f;
            engageAgain = Time.time + 3.5f;
        }
    }

    // Yumruğu savuşturuldu: kol yana savrulur, göğüs açık kalır
    private void Deflect()
    {
        StopAttack();
        pose.StrikesRight = hit.IsRight;
        pose.MoveTo(hit.Kind == StrikeKind.Kick || IsTwoHanded(hit.Kind) ? FightPose.Deflected : Side(FightPose.Deflected), 0.12f, 0.5f);
        if (HasGun && hit.IsRight && hit.Kind != StrikeKind.Kick && Random.value < 0.5f)
            aim.LoseGun(transform.right * 2.2f + Vector3.up * 1.6f);
        if (fighter.LoseBalance(Settings.ParryBalance))
            reactions.Daze();
        else
            reactions.Stagger(Settings.ParryStagger);
    }

    #region Yakalama

    private void BeginGrip()
    {
        phase = Phase.Grip;
        fighter.State = FighterState.Grabbing;
        gripSince = Time.time;
        isKneeing = hasKneed = isPushing = false;
        moving = Vector3.zero;
        pose.MoveTo(FightPose.Gripping, 0.14f, 0.6f);
    }

    // Sarsar, karnına diz atar, sonra iki eliyle geriye fırlatır. Oyuncu kurtulursa LoseGrip çağrılır.
    private void Grip()
    {
        if (!opponent.IsGrabbedBy(this))
        {
            StopAttack();
            ReturnToGuard(0.25f);
            return;
        }
        float time = Time.time - gripSince;
        Face(420f);
        float gap = ToPlayer.magnitude - GripDistance;
        agent.Move(ToPlayer.normalized * (gap * Mathf.Min(1f, 14f * Time.deltaTime)));
        pose.StrikePoint = opponent.CollarPoint;

        if (!hasKneed && time >= GripKneeAt - GripWindup && !isKneeing)
        {
            isKneeing = true;
            pose.MoveTo(FightPose.GripKnee, GripWindup, 1.7f);
        }
        if (!hasKneed && time >= GripKneeAt)
        {
            hasKneed = true;
            int before = controller.PlayerHealthNow;
            opponent.TakeGripKnee(Mathf.RoundToInt(8f * character.Damage * Settings.EnemyDamage), opponent.CollarPoint + Vector3.down * 0.35f);
            controller.ReportHurt(before);
            pose.MoveTo(FightPose.Gripping, 0.3f, 0.7f);
        }
        if (!isPushing && time >= GripShoveAt - GripWindup)
        {
            // İtmeden önce kendine çeker
            isPushing = true;
            pose.MoveTo(FightPose.GripPull, GripWindup, 0.7f);
        }
        if (time < GripShoveAt)
            return;
        opponent.ThrowBack(transform.forward, Style == MeleeStyle.Heavy ? 8f : 6.4f, 0.55f);
        phase = Phase.Recover;
        fighter.State = FighterState.Recovery;
        // Yakaladıktan sonra seriyi sürdürmez, oyuncu toparlanır
        comboIndex = combo.Length;
        phaseEnd = Time.time + 0.45f;
        pose.MoveTo(FightPose.ShoveHit, 0.09f, 0.6f);
        Play(Settings.Whoosh, 0.7f, 0.8f);
    }

    // Oyuncu kollarını açıp kurtuldu
    public void LoseGrip()
    {
        StopAttack();
        pose.StrikesRight = true;
        pose.MoveTo(FightPose.Deflected, 0.12f, 0.5f);
        if (fighter.LoseBalance(30f))
            reactions.Daze();
        else
            reactions.Stagger(0.95f);
    }

    #endregion

    // Savrulma ya da yakalanma saldırıyı keser
    public void StopAttack()
    {
        phase = Phase.Stalk;
        block = BlockSide.None;
        moving = Vector3.zero;
        pose.IsFrozen = false;
        nextAttack = Mathf.Max(nextAttack, Time.time + 0.25f);
        MeleeRing.Release(this);
    }

    public void ReturnToGuard(float time)
    {
        pose.MoveTo(FightPose.Guard, time);
    }

    #endregion

    #region Savunma

    // Oyuncu bir vuruşa başladı. Düşman görür, belki kolunu kaldırır; aynı vuruş tekrarlandıkça daha iyi okur.
    public void SeeStrike(StrikeKind kind, bool isRight, float timeToContact)
    {
        bool isSame = kind == lastSeenKind && (isRight == lastSeenRight || kind == StrikeKind.Uppercut);
        repeats = isSame ? repeats + 1 : Mathf.Max(0, repeats - 2);
        lastSeenKind = kind;
        lastSeenRight = isRight;

        if (lesson != Lesson.None || !IsEngaged || IsAttacking || phase == Phase.Contact || phase == Phase.Grip || reactions.IsDazed || reactions.IsHeld || !reactions.CanPose)
            return;
        // Üst üste darbe yerken ancak birkaç vuruş sonra kendini toplar
        if (controller.IsReacting && hitsInRow < 2)
            return;
        float chance = character.Block + 0.17f * repeats + (hitsInRow >= 3 ? 0.2f : 0f);
        chance = Mathf.Min(chance * Settings.EnemyBlock, 0.88f);
        if (kind == StrikeKind.Kick || kind == StrikeKind.Shove || Random.value > chance)
            return;

        // Oyuncunun sağ kroşesi düşmanın soluna gelir
        block = Fighter.Needed(kind, !isRight);
        // Acemi bazen yanlış yanı kapatır
        if (Style == MeleeStyle.Rookie && Random.value < 0.25f)
            block = block == BlockSide.Front ? BlockSide.Right : BlockSide.Front;
        willParry = Random.value < character.Parry;
        blockedSince = Time.time;
        blockUntil = Time.time + timeToContact + 0.4f;
        phase = Phase.Stalk;
        FightPose shown =
            block == BlockSide.Front ? FightPose.BlockFront
            : block == BlockSide.Right ? FightPose.BlockRight
            : FightPose.BlockRight.Mirror();
        pose.MoveTo(shown, 0.09f, 0.6f);
    }

    // Gelen darbeyi blok karşılıyor mu?
    public BlowResult Defend(Blow blow)
    {
        lastHitTime = Time.time;
        bool isUp = block != BlockSide.None && Time.time < blockUntil && Time.time - blockedSince >= BlockRaise;
        if (!isUp || blow.BreaksGuard || blow.Kind == StrikeKind.Kick || block != Fighter.Needed(blow.Kind, !blow.IsRight))
        {
            hitsInRow++;
            block = BlockSide.None;
            return BlowResult.Body;
        }
        hitsInRow = 0;
        if (!willParry)
        {
            blockUntil = Time.time + 0.35f;
            // Bloktan sonra karşılık vermek ister
            nextAttack = Mathf.Min(nextAttack, Time.time + (Style == MeleeStyle.Brawler ? 0.2f : 0.5f));
            return BlowResult.Blocked;
        }
        blockUntil = Time.time + 0.2f;
        nextAttack = Time.time + 0.1f;
        return BlowResult.Parried;
    }

    // Ağır düşman hafif yumrukla vuruşundan vazgeçmez
    public bool ShrugsOff(float weight)
    {
        return Style == MeleeStyle.Heavy && IsAttacking && weight < 1.3f;
    }

    // Oyuncu yakasına uzandı. Direkt ya da tekme atarken yakalanmaz; kroşe savururken, bloklarken, kendisi
    // yakalamaya uzanırken ve boş dururken yakalanır. İri, dengesi yarıya inmeden sıyrılır.
    public bool SlipsGrab()
    {
        if (lesson != Lesson.None || reactions.IsDazed || controller.IsReacting || block != BlockSide.None)
            return false;
        if (Style == MeleeStyle.Heavy && fighter.Share > 0.45f)
            return true;
        return IsAttacking && hit.Kind != StrikeKind.Hook && !IsTwoHanded(hit.Kind);
    }

    #endregion

    public void Play(AudioClip[] clips, float volume, float pitch)
    {
        CombatSounds.Melee(clips, reactions.ChestPoint, volume, pitch, false);
    }
}
