using DotGalacticos.Sound;
using System.Collections.Generic;
using DotGalacticos;
using DotGalacticos.Melee;
using Gelibolu.Actors;
using Gelibolu.Combat;
using UnityEngine;
using UnityEngine.AI;

// Düşmanın vurulma, sendeleme, düşme ve ayağa kalkma tepkileri (Gelibolu projesinden).
// Can ve ölüm kararı EnemyHealth'te, yapay zeka EnemyController'da kalır. Bu bileşen vuruşu bölgeye
// göre hesaplar, tepki sürerken yapay zekayı durdurur ve bitince yerinden devam ettirir.
// Fizik gövdesi oyun başlarken kurulur; prefabdaki eski ragdoll parçaları onun yerini alır.
[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
public class EnemyReactions : MonoBehaviour
{
    [SerializeField]
    private InjuryProfile Injuries;

    [SerializeField]
    private ReactionProfile Reaction;

    [SerializeField]
    private ActorMobilityProfile Mobility;

    [Tooltip("Kapalıysa ölene kadar sadece sarsılır, sendelemez ve yere düşmez.")]
    [SerializeField]
    private bool CanBeKnockedDown = true;

    [Tooltip("Ölmeden yere düşünce ayağa kalkmayı denemeden önce yerde kaldığı süre (saniye).")]
    [SerializeField]
    private float DownTime = 2f;

    [Tooltip("Ölümcül vuruştan sonra bilincini kaybetmeden önce geçen süre. Kafadan vurulunca beklemez.")]
    [SerializeField]
    private float DyingTime = 2.6f;

    [Header("Vurulan yere göre")]
    [Tooltip("Kafa vuruşu her silahla öldürür. Bosslarda kapalı.")]
    [SerializeField]
    private bool HeadshotKills = true;

    [Tooltip("Bir bacağın çökmesi için gereken hasar (canın oranı). Çöken düşman düşer, kalkarsa topallar.")]
    [SerializeField]
    private float LegBreak = 0.24f;

    [Tooltip("Silah kolunun işe yaramaz olması için gereken hasar (canın oranı)")]
    [SerializeField]
    private float ArmBreak = 0.2f;

    [Tooltip("Bir bacağı çöken düşmanın hız çarpanı")]
    [SerializeField]
    private float LimpSpeed = 0.4f;

    [Tooltip("İki bacağı da çöken ya da göğsü dağılan düşman kalkamaz; bu süre sonunda kan kaybından ölür (saniye).")]
    [SerializeField]
    private float CrippledLifetime = 14f;

    [Header("Kopma")]
    [Tooltip("Tek atışta aynı uzva gelen hasar canın bu oranını geçerse uzuv kopar ve düşman ölür. 0 kapatır.")]
    [SerializeField]
    private float SeverBurst = 0.6f;

    [Tooltip("Ölen ya da ölmüş düşmanda, aynı uzva toplam bu kadar hasar gelmişse uzuv kopar (canın oranı)")]
    [SerializeField]
    private float SeverTotal = 0.36f;

    // Her isabette: düşman, bölge, verilen hasar, kalan can. Test sahnesinin göstergesi dinler.
    public static event System.Action<EnemyReactions, BodyRegion, int, int> HitLanded;

    private const int EnemyLayer = 9;
    private const int BoneLayer = 10;
    private const int PlayerLayer = 6;

    // Aynı atışın saçmaları tek vuruş sayılır (saniye)
    private const float BurstWindow = 0.05f;

    private EnemyHealth health;
    private EnemyController controller;
    private Animator animator;
    private NavMeshAgent agent;

    private DamageReceiver receiver;
    private ActorPhysicsRig rig;
    private PhysicalReactionController reactions;
    private ActorLocomotion locomotion;
    private EnemyAim aim;
    private EnemyGore gore;
    private EnemyStance stance;
    private EnemyTactics tactics;
    private readonly float[] regionDamage = new float[BodyRegions.Count];
    private readonly float[] regionBurst = new float[BodyRegions.Count];
    private bool isLegSevered;

    private BodyRegion hitRegion = BodyRegion.Torso;
    private float burstDamage;
    private float lastHitTime = float.NegativeInfinity;
    private float deathTime;

    private float leftLegDamage;
    private float rightLegDamage;
    private float gunArmDamage;
    private bool isGunArmBroken;
    private float crippledTime;
    private float bleedUntil;
    private float nextDrip;
    private bool hasPool;
    private Transform hips;

    private bool isReacting;
    private AnimatorCullingMode normalCulling;
    private Vector3 lastNavPosition;

    // Gövde kuruldu; kuruluncaya kadar ya da model Humanoid değilse eski ragdoll kullanılır
    public bool IsReady { get; private set; }

    // Son nefesini verdi; üstü aranabilir
    public bool IsLifeless => receiver != null && receiver.IsDead;

    private void Awake()
    {
        health = GetComponent<EnemyHealth>();
        controller = GetComponent<EnemyController>();
        animator = GetComponent<Animator>();
        agent = GetComponent<NavMeshAgent>();

        if (Injuries == null || Reaction == null || Mobility == null || !ActorRigBuilder.Supports(animator))
        {
            Debug.LogWarning($"{name}: vurulma tepkileri kurulamadı, eski ragdoll kullanılacak.", this);
            // Silahlar artık kemik katmanına bakıyor; bu düşman yine de vurulabilsin
            gameObject.layer = BoneLayer;
            return;
        }

        if (TryGetComponent(out RagdollEnabler oldRagdoll))
            oldRagdoll.enabled = false;
        gameObject.layer = EnemyLayer;

        // Görüş alanı dışındayken Animator kemikleri oynatmaz, ölçüler için oynatması gerekir
        normalCulling = animator.cullingMode;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        receiver = gameObject.AddComponent<DamageReceiver>();
        receiver.ExternalVitality = true;
        receiver.Profile = Injuries;
        rig = gameObject.AddComponent<ActorPhysicsRig>();
        rig.Animator = animator;
        rig.RootCollider = GetComponent<CharacterController>();
        reactions = gameObject.AddComponent<PhysicalReactionController>();
        reactions.Profile = Reaction;
        gameObject.AddComponent<BodyFallSound>().Follow(this, reactions);
        locomotion = gameObject.AddComponent<ActorLocomotion>();
        locomotion.Profile = Mobility;
        locomotion.RestTime = DownTime;
        locomotion.BodyScale = ActorRigBuilder.LegLength(animator) / Mobility.ReferenceLegLength;

        rig.Configure(Reaction);
        rig.Bones = ActorRigBuilder.Build(
            animator,
            receiver,
            BoneLayer,
            (1 << PlayerLayer) | (1 << EnemyLayer)
        );
        rig.Initialize();
        // Dövüş duruşu silahlı duruşun üstüne kurulur, geri alınırken önce o kalkar
        fightPose = gameObject.AddComponent<EnemyFightPose>();
        rig.PoseRestored += fightPose.Restore;
        // Alt gövde silahtan önce yerleşir, geri alınırken en son kalkar
        bool isBoss = controller is BossController;
        if (!isBoss && rig.Arms != null)
        {
            stance = gameObject.AddComponent<EnemyStance>();
            stance.Initialize(rig, animator);
        }
        aim = gameObject.AddComponent<EnemyAim>();
        aim.Initialize(rig, isBoss ? controller.PistolModel : null);
        if (stance != null)
            rig.PoseRestored += stance.Restore;
        controller.Aim = aim;
        if (!isBoss)
            controller.ArmAtStart();
        gore = gameObject.AddComponent<EnemyGore>();
        gore.Initialize(animator);
        fighter = gameObject.AddComponent<Fighter>();
        blowPose = gameObject.AddComponent<BlowPose>();
        blowPose.Initialize(animator);
        fightPose.Initialize(rig, animator);
        // Bosslar yumruk yumruğa dövüşmez
        if (CanBeKnockedDown && !(controller is BossController) && rig.Arms != null)
        {
            melee = gameObject.AddComponent<EnemyMelee>();
            melee.Initialize(controller, this, aim, fightPose, fighter);
            controller.Melee = melee;
        }
        if (stance != null)
        {
            tactics = gameObject.AddComponent<EnemyTactics>();
            tactics.Initialize(controller, aim, stance);
            controller.Tactics = tactics;
        }
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        chest = animator.GetBoneTransform(HumanBodyBones.UpperChest)
            ?? animator.GetBoneTransform(HumanBodyBones.Chest)
            ?? animator.GetBoneTransform(HumanBodyBones.Spine);

        animator.cullingMode = normalCulling;
        lastNavPosition = transform.position;
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        SimplifyFarModel();
        points = gameObject.AddComponent<BodyPoints>();
        points.Initialize(rig, head, chest, hips);
        Shape = gameObject.AddComponent<DotGalacticos.Melee.BodyShape>();
        Shape.Initialize(animator);
        IsReady = true;
    }

    private const float SmallGunPart = 0.07f; // metre

    // Düğme gibi çok ince işlenmiş parçalar ve silahın vidası, tetiği gibi küçük parçaları gölge düşürmez ve uzaktan çizilmez
    private void SimplifyFarModel()
    {
        List<Renderer> parts = new List<Renderer>(GetComponentsInChildren<SkinnedMeshRenderer>());
        if (aim.Gun != null)
            parts.AddRange(aim.Gun.GetComponentsInChildren<MeshRenderer>());
        Renderer[] all = parts.ToArray();
        Renderer[] plain = System.Array.FindAll(all, r => r is SkinnedMeshRenderer skin
            ? !EnemyGore.IsDetail(skin.sharedMesh)
            : r.bounds.size.magnitude > SmallGunPart);
        if (plain.Length == all.Length || plain.Length == 0)
            return;
        foreach (Renderer detail in all)
            if (System.Array.IndexOf(plain, detail) < 0)
                detail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        LODGroup lods = gameObject.AddComponent<LODGroup>();
        lods.SetLODs(new[] { new LOD(0.25f, all), new LOD(0f, plain) });
        lods.RecalculateBounds();
    }

    // damage: silahın hasarı, impulse: merminin itme gücü (N·s), direction: merminin yönü
    public void TakeHit(int damage, float impulse, RaycastHit hit, Vector3 direction)
    {
        // Mermi, çizilen duruşa değdi; o sırada kemikler animasyondaki yerindedir. Diz çökmüş düşmanda aradaki
        // fark yarım metredir: yara yanlış yere açılır, ölen gövde önce ayağa sıçrardı.
        bool isPosed = (IsHeld || stance != null && stance.IsActive) && !rig.IsPhysical;
        if (isPosed)
            rig.ShowPose();
        ResolveHit(damage, impulse, hit, direction);
        if (isPosed && !rig.IsPhysical)
            rig.HidePose();
    }

    private void ResolveHit(int damage, float impulse, RaycastHit hit, Vector3 direction)
    {
        DamageHitbox hitbox = hit.collider.GetComponentInParent<DamageHitbox>();
        hitRegion = receiver.ResolveRegion(
            new DamageHit(damage, impulse, hit.point, direction, null, hit.collider),
            hitbox
        );
        WasHurtByHand = false;

        if (Time.time - lastHitTime > BurstWindow)
        {
            // Vurulmadan geçen her saniye toparlanır
            if (!float.IsInfinity(lastHitTime))
                staggerLoss = Mathf.Max(0f, staggerLoss - 8f * (Time.time - lastHitTime));
            burstDamage = 0f;
            shotDamage = 0f;
            System.Array.Clear(regionBurst, 0, regionBurst.Length);
        }
        lastHitTime = Time.time;
        shotDamage += damage;
        burstDamage += 100f * damage / Mathf.Max(1, health.MaxHealth);

        // Sıçrarken ya da oyuncunun üstündeyken vurulan düşman yere düşer
        FallFromLeap(direction * 1.6f);

        bool wasAlive = health.CurrentHealth > 0;
        bool isHead = hitRegion == BodyRegion.Head;
        float multiplier = Injuries.GetRule(hitRegion).DamageMultiplier;
        // Hafif mermi gövdede eski katıyla sayılmaz: tabancayla üç, tüfekle dört isabet yetiyordu
        if (CanBeKnockedDown && !isHead && hitRegion.IsTrunk())
            multiplier = shotDamage >= HeavyDamage ? Mathf.Max(multiplier, 1.6f) : Mathf.Min(multiplier, 1f);
        int dealt = Mathf.Max(1, Mathf.RoundToInt(damage * multiplier));
        if (isHead && HeadshotKills && CanBeKnockedDown && !RefusesBullets)
            dealt = Mathf.Max(dealt, health.CurrentHealth);

        BodyRegion limb = hitRegion.PhysicalRegion();
        regionDamage[(int)limb] += damage;
        regionBurst[(int)limb] += damage;
        bool isSpared = RefusesBullets && wasAlive && dealt >= health.CurrentHealth;
        if (isSpared)
            dealt = health.CurrentHealth - 1;
        bool severs = !RefusesBullets && Severs(limb, dealt >= health.CurrentHealth);
        if (severs)
        {
            dealt = Mathf.Max(dealt, health.CurrentHealth);
            isLegSevered |= limb.IsLeg();
        }
        else
            gore.AddWound(
                hit.collider.transform,
                hit.point,
                direction,
                Mathf.Clamp(damage / 10f, 0.65f, 1.6f),
                impulse >= 3f
            );

        // Saçma tanesi küçük, tüfek mermisi büyük yara açar
        CombatEffects.BloodHit(
            hit.point,
            direction,
            Mathf.Clamp(damage / 10f, 0.35f, 1.7f) * (isHead ? 1.8f : 1f)
        );
        bleedUntil = Time.time + 12f;

        BodyRegion region = hitRegion;
        bool legGivesWay = wasAlive && CanBeKnockedDown && !RefusesBullets && InjureLimb(region, damage);
        if (damage > 0 && wasAlive)
        {
            health.TakeDamage(dealt, hit.point);
            HitLanded?.Invoke(this, region, dealt, health.CurrentHealth);
        }

        // Can çekişirken yeniden vurulursa hemen yığılır
        if (!wasAlive && receiver.IsDying)
        {
            if (hitRegion == BodyRegion.Head)
                receiver.Die();
            else if (Time.time - deathTime > 0.15f)
                receiver.BeginDying(0.35f);
        }

        float strength = Flinch(damage, limb, legGivesWay || severs);
        if (!CanBeKnockedDown && health.CurrentHealth > 0)
        {
            strength = 0f;
            impulse = Mathf.Min(impulse, 2f);
        }
        else if (legGivesWay || severs && limb.IsLeg())
            strength = Mathf.Max(strength, CollapseStrength);
        else if (RefusesBullets && wasAlive)
        {
            strength = Mathf.Min(strength, SparedStrength);
            impulse = Mathf.Min(impulse, 4f);
        }
        // Yakası elde olan yere düşmez, sarsılır
        if (IsHeld)
        {
            strength = Mathf.Min(strength, HeldStrength);
            impulse = Mathf.Min(impulse, 3f);
        }
        receiver.ReceiveHit(
            new DamageHit(strength, impulse, hit.point, direction, null, hit.collider),
            hitbox
        );
        hitRegion = BodyRegion.Torso;
        if (isSpared && !IsDazed)
            Daze();

        if (severs)
        {
            GameObject piece = gore.Sever(limb, direction.normalized * Mathf.Max(impulse * 1.5f, 5f));
            if (piece != null && aim.Gun != null && aim.Gun.IsChildOf(piece.transform))
                aim.LoseGun(direction.normalized * 2f + Vector3.up * 1.5f);
        }
    }

    [Header("Direnç")]
    [Tooltip("Hafif mermi bu kadar toplam hasar verince düşman sendeler; daha azında irkilir ama dövüşmeyi sürdürür")]
    [SerializeField]
    private float StaggerDamage = 24f;

    [Tooltip("Sendeledikten sonra hafif mermiyle yeniden sendelemediği süre (saniye)")]
    [SerializeField]
    private float StaggerPause = 3f;

    [Tooltip("Tek atışta bu kadar hasar veren silah (Kar98, yakından pompalı) her zaman sendeletir ve gövdeyi parçalar")]
    [SerializeField]
    private float HeavyDamage = 28f;

    private float staggerLoss;
    private float nextStagger;
    private float shotDamage;

    // Tepkinin şiddeti. İlk mermide dengesini kaybeden düşman ondan sonra hiç ateş edemiyordu.
    private float Flinch(int damage, BodyRegion limb, bool collapses)
    {
        bool isFatal = health.CurrentHealth <= 0 || receiver.IsDying;
        if (isFatal || collapses || shotDamage >= HeavyDamage || !CanBeKnockedDown)
            return burstDamage;
        staggerLoss += damage;
        // Sendelemeye yeter, yere sermeye yetmez
        float stumble = Mathf.Min(burstDamage, (limb.IsArm() || limb.IsLeg()) ? 30f : 22f);
        if (isReacting)
            return stumble;
        if (Time.time < nextStagger || staggerLoss < StaggerDamage * Mathf.Lerp(0.75f, 1.35f, controller.Skill))
        {
            // Bir an nişanı bozulur
            controller.HoldFire(0.2f);
            return Mathf.Min(burstDamage, (limb.IsArm() || limb.IsLeg()) ? 2f : 8f);
        }
        staggerLoss = 0f;
        nextStagger = Time.time + StaggerPause;
        return stumble;
    }

    #region Yumruk ve tekme

    // Bu kadar güçlü geriletilen düşman duvara çarpabilir
    private const float SlamStumble = 12f;

    // İtilen düşman duvara çarparsa
    private const float SlamDistance = 0.32f;
    private const int SlamDamage = 6;
    private const float SlamBalance = 30f;

    // Düşmanı ayakta sendeleten darbenin gücü; tepki sistemi bunda düşürmez, dengesini bozar
    private const float StaggerStrength = 30f;

    private Fighter fighter;
    private BlowPose blowPose;
    private Transform head;
    private Transform chest;
    private BodyPoints points;

    // Bedenin yüzeyi; tutan eller içine girmez
    public DotGalacticos.Melee.BodyShape Shape { get; private set; }
    private Blow blow;
    private bool isBlowPending;
    private float freezeUntil;
    private float staggerUntil;
    private float dazedSince;
    private float dazedUntil;
    private bool isShoved;
    private float keepDownUntil;
    private EnemyMelee melee;
    private EnemyFightPose fightPose;
    private Vector3 knockback;
    private Vector3 shoveWay;
    private float shoveUntil;

    public bool IsStanding => IsReady && health.CurrentHealth > 0 && !rig.IsPhysical;

    // Yerde ama yaşıyor: tekmelenebilir, yumruklanabilir, ezilebilir
    public bool IsDown => IsReady && health.CurrentHealth > 0 && rig.IsPhysical;

    // Yerden kalkıyor: henüz savunamaz, her darbe onu yeniden yere serer
    public bool IsRising => IsStanding && locomotion.IsRecovering;

    // Yerde ya da kalkarken hâlâ alçakta; vuruş göğüs hizasından geçerse üstünden boşa gider
    public bool IsLow => IsDown || IsRising && HeadPoint.y - transform.position.y < LowHead;

    private const float LowHead = 1.15f;

    // Dengesi bitti, ayakta sallanıyor
    public bool IsDazed => Time.time < dazedUntil && IsStanding;

    // Oyuncu yakasından tutuyor
    public bool IsHeld { get; private set; }

    // Dövüş duruşu gösterilebilir mi? Sendelerken ve düşerken gövdeyi tepki sistemi taşır
    public bool CanPose => IsStanding && !receiver.IsDying && !reactions.IsStumbling && !locomotion.IsRecovering;

    // İnfaz edilebilir mi? Bosslar edilemez
    public bool IsOpenToFinish => !IsSpared && CanBeKnockedDown && !receiver.IsDying && (IsDown || IsDazed || IsHeld);
    public EnemyMelee Melee => melee;
    public EnemyFightPose FightPose => fightPose;

    // Kafa kemiği boynun üstündedir; yüz biraz yukarıda
    public Vector3 HeadPoint => points.Head + Vector3.up * 0.07f;
    public Vector3 ChestPoint => points.Chest;
    public Vector3 BellyPoint => Vector3.Lerp(points.Hips, points.Chest, 0.4f);

    // Silahsız darbe. Merminin aksine delik açmaz, uzuv koparmaz, kafaya gelince hemen öldürmez.
    // Düşman önce Freeze süresi kadar olduğu yerde donar, hasar ve savrulma donma bitince gelir.
    public BlowResult TakeBlow(Blow newBlow)
    {
        if (!IsReady)
        {
            health.TakeDamage(newBlow.Damage, newBlow.Point);
            return BlowResult.Body;
        }

        // Önceki darbe hâlâ donmuş bekliyorsa kaybolmasın
        if (isBlowPending)
            LandBlow();

        blow = newBlow;
        WasHurtByHand = true;
        BodyRegion region = BlowRegion(blow.Collider);
        bool isHead = region == BodyRegion.Head;
        BlowResult result = isHead ? BlowResult.Head : BlowResult.Body;
        // Havada karşılanan düşman, gelişinin tersine savrulur
        FallFromLeap(blow.Direction * 2.4f);
        if (!IsStanding)
        {
            HitOnGround(region);
            return result;
        }

        bool isRising = IsRising;
        locomotion.IsHalted = isRising;
        if (melee != null && !IsHeld && !IsDazed && !isRising)
        {
            BlowResult defence = melee.Defend(blow);
            if (defence == BlowResult.Blocked || defence == BlowResult.Parried)
            {
                Absorb(defence);
                return defence;
            }
        }

        isBlowPending = true;
        freezeUntil = Time.time + blow.Freeze;
        if (melee == null || !melee.ShrugsOff(blow.Weight))
            staggerUntil = Mathf.Max(staggerUntil, freezeUntil + 0.3f + 0.15f * blow.Weight);
        controller.HoldFire(0.9f);
        blowPose.Strike(
            blow.Point,
            blow.Direction,
            isHead ? 1f : region.IsLowerTrunk() ? 0f : 0.5f,
            blow.Weight * MeleeSettings.Current.Reaction
        );

        if (isHead)
            MarkFace();

        // Burun ve ağız: ağır vuruşta hemen, hafif vuruşta yüz biraz dağıldıktan sonra kanar
        if (isHead && (blow.Weight > 0.9f || health.CurrentHealth < health.MaxHealth * 0.75f))
        {
            CombatEffects.BloodSpit(blow.Point, blow.Direction, blow.Weight);
            bleedUntil = Time.time + 6f;
        }
        return result;
    }

    private void MarkFace()
    {
        Vector3 point = blow.Point;
        Vector3 way = blow.Direction;
        points.OntoHead(ref point, ref way);
        gore.HitFace(head, point, way, points.FaceUp, points.FaceForward, blow.Weight);
    }

    // Kolda duran darbe: kollar sarsılır, denge yine de azalır
    private void Absorb(BlowResult defence)
    {
        MeleeSettings settings = MeleeSettings.Current;
        blowPose.Strike(blow.Point, blow.Direction, 0.5f, 0.45f * blow.Weight * settings.Reaction);
        blowPose.Release();
        if (defence == BlowResult.Parried)
            return;
        Vector3 way = blow.Direction;
        way.y = 0f;
        knockback = way.normalized * (blow.Knockback * 0.6f * KnockbackDrag);
        int dealt = Mathf.Min(Mathf.RoundToInt(blow.Damage * settings.BlockedDamage), health.CurrentHealth - 1);
        if (dealt > 0)
            health.TakeDamage(dealt, blow.Point);
        if (fighter.LoseBalance(blow.Balance * 0.6f))
            Daze();
    }

    // Yerdeki düşmana gelen darbe: gövdeyi fizik savurur, kalkması gecikir
    private void HitOnGround(BodyRegion region)
    {
        receiver.ReceiveHit(new DamageHit(0f, blow.Impulse, blow.Point, blow.Direction, null, blow.Collider));
        if (health.CurrentHealth <= 0)
            return;
        keepDownUntil = Time.time + 1.3f;
        int dealt = Mathf.Max(1, Mathf.RoundToInt(blow.Damage * (region == BodyRegion.Head ? 1.6f : 1.1f)));
        if (region == BodyRegion.Head)
        {
            MarkFace();
            CombatEffects.BloodSpit(blow.Point, blow.Direction, blow.Weight);
            bleedUntil = Time.time + 6f;
        }
        if (dealt >= health.CurrentHealth)
            hitRegion = BodyRegion.Head;
        health.TakeDamage(dealt, blow.Point);
        hitRegion = BodyRegion.Torso;
        HitLanded?.Invoke(this, region, dealt, health.CurrentHealth);
    }

    // Ayakta kalır ama bir süre hiçbir şey yapamaz
    public void Stagger(float seconds)
    {
        staggerUntil = Mathf.Max(staggerUntil, Time.time + seconds);
    }

    // Sersemken yenen vuruş süreyi biraz uzatır; toplamı sınırlıdır, yoksa hiç toparlanamaz
    private void StayDazed()
    {
        dazedUntil = Mathf.Min(Mathf.Max(dazedUntil, Time.time + 1.1f), dazedSince + MeleeSettings.Current.DazeTime * 1.6f);
        Stagger(dazedUntil - Time.time);
        fightPose.MoveTo(DotGalacticos.Melee.FightPose.Dazed, 0.4f);
    }

    // Dengesi bitti: kolları düşer, sallanır; yakalanabilir, infaz edilebilir
    public void Daze()
    {
        if (!CanBeKnockedDown || !IsStanding)
            return;
        dazedSince = Time.time;
        dazedUntil = Time.time + MeleeSettings.Current.DazeTime;
        Stagger(MeleeSettings.Current.DazeTime);
        if (melee != null)
            melee.StopAttack();
        if (!IsHeld)
            fightPose.MoveTo(DotGalacticos.Melee.FightPose.Dazed, 0.35f);
    }

    #region Yakalanma, fırlatılma ve infaz

    private CharacterController root;

    // Yakası oyuncunun elinin gideceği yer
    public Vector3 CollarPoint => Vector3.Lerp(points.Chest, points.Head, 0.45f) + fightPose.Turn * transform.forward * 0.1f;

    // Dizin vuracağı gövde parçası
    public Collider BellyCollider => ColliderOf(BodyRegion.Abdomen, BellyPoint);

    public Collider HeadCollider => ColliderOf(BodyRegion.Head, HeadPoint);

    // İki elle itmenin değdiği yer
    public Collider ChestCollider => ColliderOf(BodyRegion.Torso, ChestPoint);

    private Collider ColliderOf(BodyRegion region, Vector3 point)
    {
        Rigidbody part = rig.FindBody(region, point);
        return part != null ? part.GetComponentInChildren<Collider>() : null;
    }

    // Yakanın öteki yanı, omuz başı: iki elle kavranırken sağ el buraya gider
    public Vector3 ShoulderPoint => CollarPoint + fightPose.Turn * (transform.right * -0.15f + transform.forward * 0.02f);

    public Vector3 HipsPoint => points.Hips;
    public Vector3 Forward => transform.forward;
    public float BalanceShare => fighter.Share;
    public bool IsWeak => health.CurrentHealth < health.MaxHealth * 0.5f || fighter.Share < 0.6f;
    private bool isBrokenInHold;

    // Yerden yakasından çekilip dikilme süresi (saniye)
    public const float HaulTime = 0.5f;

    // Yatan ya da kalkmaya çalışan düşman yakasından tutulup dikilebilir; iki bacağı da çökmüşse dikilemez
    public bool CanBeHauled =>
        CanBeKnockedDown && melee != null && !IsLeaping && !receiver.IsDying && (IsDown || IsRising)
        && !reactions.IsIncapacitated && !(IsLeftLegBroken && IsRightLegBroken);

    private bool TryHaul()
    {
        if (!CanBeHauled)
            return false;
        if (isBlowPending)
            LandBlow();
        if (health.CurrentHealth <= 0 || !locomotion.RiseNow() || !locomotion.StandNow(HaulTime))
            return false;
        BeginHold();
        return IsHeld;
    }

    public bool TryHold()
    {
        if (IsDown || IsRising)
            return TryHaul();
        if (!CanBeKnockedDown || !IsStanding || IsLeaping || receiver.IsDying || locomotion.IsRecovering || melee == null || melee.SlipsGrab())
            return false;
        BeginHold();
        return true;
    }

    // İnfaz için de düşmanı yerinde tutar
    public void BeginHold()
    {
        if (isBlowPending)
            LandBlow();
        if (!IsStanding || IsHeld)
            return;
        IsHeld = true;
        isBrokenInHold = false;
        knockback = Vector3.zero;
        shoveUntil = 0f;
        dazedUntil = 0f;
        // Sendeleyen düşman yakalanınca toparlanır, ayakta tutulur
        reactions.StopStumble();
        root = GetComponent<CharacterController>();
        if (root != null)
            root.enabled = false;
        if (melee != null)
            melee.StopAttack();
        fightPose.MoveTo(DotGalacticos.Melee.FightPose.Held, 0.16f);
    }

    public void MoveHeld(Vector3 position, Quaternion rotation)
    {
        if (IsHeld && !rig.IsPhysical)
            transform.SetPositionAndRotation(position, rotation);
    }

    private void EndHold()
    {
        IsHeld = false;
        fightPose.StopTumble();
        fightPose.StopPull();
        // Fizik gövdesi, düşmeden önceki halini hatırlar; çarpışma gövdesi açık olmalı
        if (root != null)
            root.enabled = true;
    }

    #region Oyuncunun üstüne sıçrama

    // Sıçrıyor ya da yere devirdiği oyuncunun üstünde. Bu sırada düşmanı EnemyPounce taşır.
    public bool IsLeaping { get; private set; }

    public bool BeginLeap()
    {
        if (!CanBeKnockedDown || melee == null || !IsStanding || IsLeaping || IsHeld || IsDazed || receiver.IsDying || locomotion.IsRecovering)
            return false;
        if (isBlowPending)
            LandBlow();
        if (!IsStanding || IsDazed)
            return false;
        IsLeaping = true;
        knockback = Vector3.zero;
        shoveUntil = 0f;
        reactions.StopStumble();
        root = GetComponent<CharacterController>();
        if (root != null)
            root.enabled = false;
        melee.StopAttack();
        return true;
    }

    public void MoveLeap(Vector3 position, Quaternion rotation)
    {
        if (IsLeaping && !rig.IsPhysical)
            transform.SetPositionAndRotation(position, rotation);
    }

    // Ayakta biten sıçrama. stagger: toparlanana kadar geçen süre (saniye)
    public void EndLeap(float stagger)
    {
        if (!IsLeaping)
            return;
        ReleaseLeap();
        Stagger(stagger);
        melee.ReturnToGuard(0.3f);
    }

    // Havadayken ya da oyuncunun üstündeyken yere savrulur
    public void FallFromLeap(Vector3 velocity)
    {
        if (!IsLeaping)
            return;
        fightPose.ApplyNow();
        ReleaseLeap();
        reactions.KnockDown();
        rig.ApplyImpulse(rig.FindBody(BodyRegion.Torso, chest.position), velocity * 40f, chest.position);
        rig.ApplyImpulse(rig.FindBody(BodyRegion.Pelvis, hips.position), velocity * 28f, hips.position);
        keepDownUntil = Time.time + 1.2f;
    }

    private void ReleaseLeap()
    {
        IsLeaping = false;
        fightPose.StopTumble();
        if (root != null)
            root.enabled = true;
    }

    #endregion

    // Yakasından sarsılır: baş, çekildiği yönün tersinde kalıp sonra savrulur. direction: başın gittiği yön (dünya)
    public void Whip(Vector3 direction, float weight)
    {
        if (!IsHeld || isBlowPending)
            return;
        blowPose.Strike(HeadPoint, direction, 0.8f, weight * MeleeSettings.Current.Reaction);
        blowPose.Release();
    }

    // Bıraktı ya da kurtuldu
    public void LetGo(float stagger)
    {
        if (!IsHeld)
            return;
        EndHold();
        if (isBrokenInHold)
        {
            Daze();
            return;
        }
        Stagger(stagger);
        if (melee != null)
            melee.ReturnToGuard(0.3f);
    }

    // Göğsünden itilir; birkaç adım geriler
    public void Push(Vector3 direction, float distance)
    {
        knockback = direction * (distance * KnockbackDrag);
    }

    private static readonly Collider[] struck = new Collider[24];

    // Sırtüstü çakılan bu kadar süre kalkamaz (saniye)
    private const float WindedTime = 2.2f;

    // Judo atışının sonu: sırtüstü yere çakılır, nefesi kesilir. direction: savrulduğu yön.
    // Düştüğü yerde duran başkaları da devrilir.
    public void Slam(Vector3 direction, int damage)
    {
        if (!IsHeld)
            return;
        if (isBlowPending)
            LandBlow();
        if (!IsHeld)
            return;
        fightPose.ApplyNow();
        EndHold();
        if (aim.Gun != null && Random.value < 0.6f)
            aim.LoseGun(direction * 2f + Vector3.up * 1.5f);
        reactions.KnockDown();
        rig.ApplyImpulse(rig.FindBody(BodyRegion.Torso, chest.position), (Vector3.down * 0.8f + direction * 0.35f) * 60f, chest.position);
        rig.ApplyImpulse(rig.FindBody(BodyRegion.Pelvis, hips.position), (Vector3.down * 0.7f + direction * 0.4f) * 45f, hips.position);
        keepDownUntil = Time.time + WindedTime;
        CombatEffects.BloodSpit(HeadPoint, Vector3.up * 0.8f + direction * 0.3f, 0.9f);
        ToppleOthers(direction);

        int dealt = Mathf.Min(damage, health.CurrentHealth);
        if (dealt <= 0)
            return;
        WasHurtByHand = true;
        // Ölüyorsa kıvranmaz, olduğu yerde kalır
        if (dealt == health.CurrentHealth)
            hitRegion = BodyRegion.Head;
        health.TakeDamage(dealt, chest.position);
        hitRegion = BodyRegion.Torso;
        HitLanded?.Invoke(this, BodyRegion.Torso, dealt, health.CurrentHealth);
    }

    private void ToppleOthers(Vector3 direction)
    {
        var met = new HashSet<EnemyReactions> { this };
        int count = Physics.OverlapSphereNonAlloc(hips.position + direction * 0.4f, 0.75f, struck, 1 << BoneLayer, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider part = struck[i];
            EnemyReactions other = part.GetComponentInParent<EnemyReactions>();
            if (other == null || !met.Add(other) || !other.IsStanding)
                continue;
            Vector3 away = other.transform.position - hips.position;
            away.y = 0f;
            other.TakeBlow(
                new Blow
                {
                    Kind = StrikeKind.Kick, BreaksGuard = true, Damage = 6, Balance = 60f, Weight = 1.5f, Impulse = 24f, Knockback = 0.4f,
                    Stumble = 15f, Throw = 60f, Freeze = 0.03f, Topples = true, Drops = true, Point = other.BellyPoint,
                    Direction = (away.normalized + direction).normalized, Collider = part,
                }
            );
        }
    }

    // Oyuncunun farkında değil: arkasından sessizce yaklaşılıp öldürülebilir. Kurşunla ölmeyen adlı düşmanlar hariç.
    public bool IsUnaware =>
        CanBeKnockedDown && IsStanding && !IsHeld && !IsDazed && !IsLeaping && !RefusesBullets && !IsSpared
        && !receiver.IsDying && !reactions.IsStumbling && !locomotion.IsRecovering
        && (tactics == null || !tactics.IsAware)
        && (melee == null || !melee.IsEngaged);

    // Kancada asılı kaldı; cesedi yere gömülmez
    public bool IsHung { get; private set; }

    // İnfaz: kancaya takılır ve orada asılı kalır. point: kancanın ucu
    public void HangOn(Vector3 point)
    {
        Finish(Vector3.down, 0f, false);
        Rigidbody part = rig.FindBody(BodyRegion.Torso, ChestPoint);
        if (part == null || !rig.IsPhysical)
            return;
        IsHung = true;
        part.linearVelocity = Vector3.zero;
        ConfigurableJoint hook = part.gameObject.AddComponent<ConfigurableJoint>();
        hook.anchor = part.transform.InverseTransformPoint(point);
        hook.autoConfigureConnectedAnchor = false;
        hook.connectedAnchor = point;
        hook.xMotion = hook.yMotion = hook.zMotion = ConfigurableJointMotion.Locked;
        CombatEffects.BloodSpurt(ChestPoint + transform.forward * 0.12f, transform.forward + Vector3.up * 0.2f, 1f);
    }

    // Ölen gövdenin son kasılması
    public void Twitch(Vector3 impulse)
    {
        if (rig.IsPhysical)
            rig.ApplyImpulse(rig.FindBody(BodyRegion.Pelvis, hips.position), impulse, hips.position);
    }

    // İnfaz: korkuluğun üstünden boşluğa atılır, düşerken ölür
    public void Fling(Vector3 velocity)
    {
        Finish(Vector3.down, 0f, false);
        rig.ApplyImpulse(rig.FindBody(BodyRegion.Torso, chest.position), velocity * 22f, chest.position);
        rig.ApplyImpulse(rig.FindBody(BodyRegion.Pelvis, hips.position), velocity * 22f, hips.position);
    }

    // İnfazın son anı: hemen ölür, gövde verilen yöne yığılır. bursts: kafa dağılır
    public void Finish(Vector3 direction, float force, bool bursts)
    {
        if (!IsReady || health.CurrentHealth <= 0)
            return;
        // Gövde, ellerdeki son duruşundan yığılsın; animasyondaki dik haline sıçramasın
        if (IsHeld)
        {
            fightPose.ApplyNow();
            EndHold();
        }
        isBlowPending = false;
        blowPose.Release();
        int dealt = health.CurrentHealth;
        WasHurtByHand = true;
        hitRegion = BodyRegion.Head;
        health.TakeDamage(dealt, HeadPoint);
        hitRegion = BodyRegion.Torso;
        HitLanded?.Invoke(this, BodyRegion.Head, dealt, 0);
        if (force > 0f)
            rig.ApplyImpulse(rig.FindBody(BodyRegion.Torso, ChestPoint), direction.normalized * force, ChestPoint);
        bleedUntil = Time.time + 10f;
        if (bursts)
        {
            GameObject piece = gore.Sever(BodyRegion.Head, direction.normalized * 4f);
            CombatEffects.BloodHit(HeadPoint, direction, 1.7f);
            if (piece != null && aim.Gun != null && aim.Gun.IsChildOf(piece.transform))
                aim.LoseGun(Vector3.up);
        }
    }

    #endregion

    private BodyRegion BlowRegion(Collider part)
    {
        return receiver.ResolveRegion(
            new DamageHit(blow.Damage, blow.Impulse, blow.Point, blow.Direction, null, part),
            part.GetComponentInParent<DamageHitbox>()
        );
    }

    private void LandBlow()
    {
        isBlowPending = false;
        blowPose.Release();
        locomotion.IsHalted = false;
        if (health.CurrentHealth <= 0)
            return;

        MeleeSettings settings = MeleeSettings.Current;
        BodyRegion region = BlowRegion(blow.Collider);
        float multiplier =
            region == BodyRegion.Head ? settings.HeadMultiplier
            : region.IsArm() || region.IsLeg() ? settings.LimbMultiplier
            : settings.BodyMultiplier;
        int dealt = Mathf.Max(1, Mathf.RoundToInt(blow.Damage * multiplier));
        bool isFinal = dealt >= health.CurrentHealth;
        bool isBalanceBroken = fighter.LoseBalance(blow.Balance * multiplier);

        Vector3 way = blow.Direction;
        way.y = 0f;
        knockback = way.normalized * (blow.Knockback * settings.Reaction * KnockbackDrag);

        // Son yumruk bayıltır: can çekişme yok, gövde darbenin yönüne hemen yığılır
        bool wasHeld = IsHeld;
        if (isFinal)
        {
            hitRegion = BodyRegion.Head;
            if (wasHeld)
                EndHold();
        }
        health.TakeDamage(dealt, blow.Point);
        hitRegion = BodyRegion.Torso;
        HitLanded?.Invoke(this, region, dealt, health.CurrentHealth);

        // Yakası oyuncunun elindeyken savrulmaz
        if (wasHeld && !isFinal)
        {
            isBrokenInHold |= isBalanceBroken;
            knockback = Vector3.zero;
            return;
        }

        // Dengesi biten düşman hemen düşmez, ayakta sersemler: yakalamak, infaz etmek ya da sağlam bir vuruşla
        // yere sermek oyuncunun seçimidir. Sersemken gelen hafif vuruşlar onu sallar ama yıkmaz.
        bool wasDazed = IsDazed;
        // Kalkarken yenen her darbe onu geri yere serer
        bool isRising = IsRising && CanBeKnockedDown;
        bool isThrown = isFinal || CanBeKnockedDown && (isRising || wasDazed && blow.Drops || isBalanceBroken && blow.Topples);
        if (isThrown)
        {
            // Ayakları yerden kesilir; vurulan yer ve gövde darbenin yönüne savrulur
            locomotion.AbortRecovery();
            if (!isFinal)
                reactions.KnockDown();
            if (isRising)
                keepDownUntil = Time.time + 1f;
            receiver.ReceiveHit(new DamageHit(0f, blow.Impulse, blow.Point, blow.Direction, null, blow.Collider));
            rig.ApplyImpulse(rig.FindBody(BodyRegion.Torso, ChestPoint), blow.Direction * blow.Throw, ChestPoint);
        }
        else if (isBalanceBroken && !wasDazed)
            Daze();
        else if (wasDazed && blow.Kind != StrikeKind.Shove)
            StayDazed();
        else if (blow.Stumble > 0f && CanBeKnockedDown && (melee == null || !melee.ShrugsOff(blow.Weight)))
            receiver.ReceiveHit(
                new DamageHit(
                    StaggerStrength / Mathf.Max(0.1f, Injuries.GetRule(region).DamageMultiplier),
                    Mathf.Max(3f, blow.Stumble),
                    blow.Point,
                    blow.Direction,
                    null,
                    blow.Collider
                )
            );

        shoveWay = way.normalized;
        shoveUntil = !isThrown && blow.Stumble >= SlamStumble ? Time.time + 0.7f : 0f;
        isShoved = blow.Kind == StrikeKind.Shove;
    }

    // Savrulan düşmanın sırtı duvara çarparsa ek hasar ve denge kaybı
    private void SlamIntoWall()
    {
        if (Time.time >= shoveUntil || isBlowPending || rig.IsPhysical || health.CurrentHealth <= 0)
            return;
        if (isShoved)
            BumpOthers();
        if (
            !Physics.Raycast(
                ChestPoint,
                shoveWay,
                out RaycastHit wall,
                SlamDistance,
                Mobility.WorldMask & ~(1 << EnemyLayer | 1 << BoneLayer | 1 << PlayerLayer),
                QueryTriggerInteraction.Ignore
            )
        )
            return;

        shoveUntil = 0f;
        knockback = Vector3.zero;
        MeleeSettings settings = MeleeSettings.Current;
        // Sırt duvarda durur, kafa geriye çarpar
        blowPose.Strike(HeadPoint, shoveWay, 1f, 1.2f * settings.Reaction);
        blowPose.Release();
        staggerUntil = Time.time + 0.6f;
        MeleeSettings.PlayAt(settings.Thud, wall.point, 1f, 0.6f);
        GameAudio.Play(Surfaces.Of(wall) == SurfaceKind.Metal ? "Finish.HeadOnSteel" : "Finish.HeadOnWood", wall.point, 0.5f);

        bool isFinal = SlamDamage >= health.CurrentHealth;
        if (isFinal)
            hitRegion = BodyRegion.Head;
        health.TakeDamage(SlamDamage, wall.point);
        hitRegion = BodyRegion.Torso;
        HitLanded?.Invoke(this, BodyRegion.Torso, SlamDamage, health.CurrentHealth);
        if (isFinal || !CanBeKnockedDown)
            return;
        if (IsDazed)
            reactions.KnockDown();
        else if (fighter.LoseBalance(SlamBalance))
            Daze();
    }

    // İtilen düşman arkasındakine çarpar, o da sendeler
    private void BumpOthers()
    {
        int count = Physics.OverlapSphereNonAlloc(ChestPoint + shoveWay * 0.25f, 0.35f, struck, 1 << BoneLayer, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            EnemyReactions other = struck[i].GetComponentInParent<EnemyReactions>();
            if (other == null || other == this || !other.IsStanding || other.IsHeld)
                continue;
            isShoved = false;
            other.Stagger(0.7f);
            other.Push(shoveWay, 0.45f);
            other.blowPose.Strike(other.ChestPoint, shoveWay, 0.5f, 0.9f * MeleeSettings.Current.Reaction);
            other.blowPose.Release();
            MeleeSettings.PlayAt(MeleeSettings.Current.Thud, other.ChestPoint, 0.8f, 0.75f);
            return;
        }
    }

    // Geriye kayma bu hızla söner (1/sn)
    private const float KnockbackDrag = 9f;

    private void SlideBack()
    {
        if (knockback.sqrMagnitude < 0.0025f || rig.IsPhysical || isBlowPending)
            return;
        if (TryGetComponent(out CharacterController root) && root.enabled)
            root.Move((knockback + Vector3.down * 0.5f) * Time.deltaTime);
        knockback *= Mathf.Exp(-KnockbackDrag * Time.deltaTime);
    }

    #endregion

    private bool Severs(BodyRegion limb, bool isLethal)
    {
        if (SeverBurst <= 0f || !CanBeKnockedDown || !(limb == BodyRegion.Head || limb.IsArm() || limb.IsLeg()))
            return false;
        float life = Mathf.Max(1, health.MaxHealth);
        return regionBurst[(int)limb] >= SeverBurst * life
            || isLethal && regionDamage[(int)limb] >= SeverTotal * life;
    }

    // Bacağın altında kaldığı darbe; tepki sistemi bunda düşmanı her zaman yere indirir
    private const float CollapseStrength = 120f;

    // Kurşunla ölmeyen düşman bundan sert sarsılmaz; yoksa bir daha kalkamayacak kadar yaralanabilir
    private const float SparedStrength = 18f;
    private const float HeldStrength = 7f;

    private bool IsLeftLegBroken => leftLegDamage >= LegBreak * health.MaxHealth;
    private bool IsRightLegBroken => rightLegDamage >= LegBreak * health.MaxHealth;

    // Vurulan bacak düşmanı taşıyamıyorsa true döner
    private bool InjureLimb(BodyRegion region, float damage)
    {
        if (region.IsLeg())
        {
            bool left = region.IsLeftLeg();
            if (left)
                leftLegDamage += damage;
            else
                rightLegDamage += damage;
            if (!(left ? IsLeftLegBroken : IsRightLegBroken))
                return false;
            controller.Limp(LimpSpeed);
            return true;
        }

        if (region == BodyRegion.RightUpperArm || region == BodyRegion.RightForearm)
        {
            controller.HoldFire(0.8f);
            gunArmDamage += damage;
            if (!isGunArmBroken && gunArmDamage >= ArmBreak * health.MaxHealth)
            {
                isGunArmBroken = true;
                controller.InjureGunArm(3f, 2.5f);
            }
        }
        return false;
    }

    // Yaralı yürürken kan damlatır, ölünce altında göl birikir
    private void Bleed()
    {
        if (receiver.IsDead)
        {
            if (!hasPool && Time.time - deathTime > 1.2f && rig.IsPhysical)
            {
                hasPool = true;
                CombatEffects.BloodPool(hips.position, Random.Range(0.9f, 1.4f));
            }
        }
        else if (Time.time < bleedUntil && Time.time >= nextDrip)
        {
            nextDrip = Time.time + Random.Range(0.35f, 0.9f);
            Vector2 aside = Random.insideUnitCircle * 0.15f;
            CombatEffects.BloodDrip(hips.position + new Vector3(aside.x, 0f, aside.y));
        }
    }

    // Ders sürerken infaz edilemez (LessonStep)
    public bool IsSpared { get; set; }

    // Dersteki düşman yerde oyalanmaz (LessonStep)
    private const float LessonRest = 0.4f;
    private const float LessonHurry = 1.5f;

    private bool risesQuickly;

    public void RiseQuickly(bool isQuick)
    {
        risesQuickly = isQuick;
        locomotion.RestTime = isQuick ? LessonRest : DownTime;
        locomotion.Hurry = isQuick ? LessonHurry : 1f;
    }

    // Dengesi ve yaraları tazelenir, sersemliği geçer
    public void Refresh()
    {
        fighter.Refill();
        receiver.HealInjuries();
        if (!IsDazed || IsHeld)
            return;
        dazedUntil = 0f;
        staggerUntil = Time.time;
        fightPose.MoveTo(DotGalacticos.Melee.FightPose.Guard, 0.3f);
    }

    // Kurşunla ölmez ve parçalanmaz: ölümcül mermi onu bir canla sersem bırakır, işi elle bitirmek gerekir
    public bool RefusesBullets { get; set; }

    // Son hasarı oyuncunun eli mi verdi: yumruk, infaz, fırlatılan silah. Mermide false olur.
    public bool WasHurtByHand { get; private set; }

    // EnemyHealth can bitince çağırır
    public void Kill()
    {
        FallFromLeap(Vector3.zero);
        // Tutulurken vurulup öldü: elden kayar
        if (IsHeld)
        {
            fightPose.ApplyNow();
            EndHold();
        }
        deathTime = Time.time;
        if (hitRegion == BodyRegion.Head)
            receiver.Die();
        else
            receiver.BeginDying(rig.IsPhysical ? 0.8f : isLegSevered ? 0.4f : DyingTime);
    }

    // Ceset yere gömülmeden önce fizik durur
    public void Freeze()
    {
        rig.Freeze();
        locomotion.enabled = false;
        reactions.enabled = false;
    }

    private void Update()
    {
        if (!IsReady)
            return;

        Bleed();
        if (isBlowPending && Time.time >= freezeUntil)
            LandBlow();

        bool reacting =
            Time.time < staggerUntil
            || IsHeld
            || IsLeaping
            || reactions.IsStumbling
            || reactions.IsHurt && reactions.ProtectiveWeight > 0.6f
            || rig.IsPhysical
            || locomotion.IsRecovering
            || locomotion.IsReleasing
            || receiver.IsDying
            || receiver.IsDead;

        if (reacting && !isReacting)
            BeginReaction();
        else if (!reacting && isReacting)
            EndReaction();

        if (isReacting)
        {
            StandStill();
            SlideBack();
            SlamIntoWall();
            if (animator.enabled)
                animator.speed = isBlowPending ? 0f : 1f;
            if (rig.IsPhysical && !receiver.IsDead && !receiver.IsDying)
            {
                if (IsLeftLegBroken && IsRightLegBroken || reactions.IsIncapacitated)
                {
                    crippledTime += Time.deltaTime;
                    bleedUntil = Time.time + 1f;
                    if (crippledTime > CrippledLifetime)
                        health.TakeDamage(health.CurrentHealth, hips.position);
                }
                else if (locomotion.DownTime > locomotion.RestTime && (risesQuickly || Time.time > keepDownUntil))
                    locomotion.RequestGetUp();
            }
        }
        else if (agent != null && agent.enabled)
        {
            locomotion.AgentVelocity = agent.velocity;
            if (agent.isOnNavMesh)
                lastNavPosition = transform.position;
        }

        // Eski silah katmanı kolları yürürken bile dümdüz ileri uzatıyordu; kolları artık EnemyAim yönetiyor
        if (animator.enabled && animator.layerCount > 1 && animator.GetLayerWeight(1) > 0f)
            animator.SetLayerWeight(1, 0f);
    }

    private void BeginReaction()
    {
        isReacting = true;
        controller.IsReacting = true;
        if (agent != null)
            agent.enabled = false;

        normalCulling = animator.cullingMode;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.speed = 1f;
        aim.Lower();
        if (tactics != null)
            tactics.LetGo();
        if (stance != null)
            stance.IsOn = false;
        fighter.State = FighterState.Staggered;
        if (melee != null)
            melee.StopAttack();
    }

    // Sendelerken altta yürüme ya da ateş animasyonu oynamasın; adımları denge sistemi atar
    private void StandStill()
    {
        if (!animator.enabled)
            return;
        float blend = 6f * Time.deltaTime;
        animator.SetFloat("Speed", Mathf.MoveTowards(animator.GetFloat("Speed"), 0f, 3f * blend));
    }

    // Kalktığı yere en yakın yürünebilir nokta. Bir kasanın üstü gibi kopuk bir yerse vurulmadan önceki yeri verir.
    private Vector3 Reachable(Vector3 position)
    {
        if (!NavMesh.SamplePosition(position, out NavMeshHit near, 3f, agent.areaMask))
            return lastNavPosition;
        var path = new NavMeshPath();
        bool isConnected =
            NavMesh.CalculatePath(near.position, lastNavPosition, agent.areaMask, path)
            && path.status == NavMeshPathStatus.PathComplete;
        return isConnected ? near.position : lastNavPosition;
    }

    private void EndReaction()
    {
        if (agent != null)
        {
            Vector3 position = Reachable(transform.position);
            transform.position = position;
            agent.enabled = true;
            agent.Warp(position);
            if (!agent.isOnNavMesh)
            {
                // Yürünebilir yere oturmadı: olduğu yerde donup kalmasın, sonraki karede yeniden dener
                agent.enabled = false;
                transform.position = lastNavPosition;
                return;
            }
        }
        isReacting = false;
        fighter.State = FighterState.Ready;
        animator.cullingMode = normalCulling;
        controller.IsReacting = false;
        if (stance != null)
            stance.IsOn = true;
        if (melee != null && melee.IsEngaged)
            melee.ReturnToGuard(0.25f);
        controller.ResumeAfterReaction();
    }
}
