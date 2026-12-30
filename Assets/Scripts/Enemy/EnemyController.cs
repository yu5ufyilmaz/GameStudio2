using DotGalacticos.Sound;
using System.Collections;
using DotGalacticos.Enemy;
using DotGalacticos.Guns;
using DotGalacticos.Guns.Demo;
using DotGalacticos.Melee;
using UnityEngine;
using UnityEngine.AI;

public class EnemyController : MonoBehaviour
{
    // Referanslar
    [Header("Referanslar")]
    [SerializeField]
    protected Transform playerTransform;

    protected Animator animator;

    protected NavMeshAgent navMeshAgent;
    protected Transform weaponMuzzle;

    [SerializeField]
    protected GameObject bulletPrefab;

    // Düşman Özellikleri
    [Header("Düşman Özellikleri")]
    [SerializeField]
    protected float Damage = 1;

    [SerializeField]
    protected float detectionRange = 10f;

    [SerializeField]
    protected float attackRange = 8f;

    [SerializeField]
    protected float fireRate = 1f;

    [SerializeField]
    protected float patrolSpeed = 2f;

    [SerializeField]
    protected float chaseSpeed = 6f;

    [SerializeField]
    protected float bulletSpeed = 120f;

    [Tooltip("Duran hedefe ateş ederken en fazla sapma (derece)")]
    [SerializeField]
    protected float aimError = 3f;

    [Tooltip("Hedefin her 1 m/s hızı için eklenen sapma (derece)")]
    [SerializeField]
    protected float movingTargetError = 0.5f;

    [Tooltip("Oyuncuyu görünce ilk atıştan önce nişan aldığı süre (saniye)")]
    [SerializeField]
    protected float firstShotDelay = 0.35f;

    [SerializeField]
    protected float speedChangeRate = 10.0f;

    [Tooltip("Elinde silah olmayan modele verilecek tabanca (pistol.fbx)")]
    [SerializeField]
    protected GameObject pistolModel;

    [Tooltip("Yürüme, koşma, depar klipleri. X: Animator'daki Speed eşiği, Y: klibin hızı (saniyede bacak boyu). "
        + "Boşsa hız Animator'a olduğu gibi verilir. Doluysa ayaklar yerde kaymaz.")]
    [SerializeField]
    protected Vector2[] gaits;

    [Header("Üzerindeki eşyalar (ölünce cesedinden toplanır)")]
    [Range(0f, 100f)]
    [SerializeField]
    protected float dropChanceOverall = 50f; // Üzerinde bir şey bulunma olasılığı (%)

    [SerializeField]
    private AmmoDrop[] ammoDrops; // Üzerinden çıkabilecekler

    // Devriye Noktaları
    [Header("Devriye")]
    [SerializeField]
    protected Transform[] patrolPoints;

    [SerializeField]
    protected float waypointStopDistance = 0.5f;

    [SerializeField]
    protected float waitTime = 2f;

    [Header("Sesler")]
    public AudioClip[] DieAudioClips;
    public AudioClip[] HurtAudioClips;

    [SerializeField]
    protected AudioClip shootSound;

    // Animator Parametreleri
    protected int _animIDSpeed;
    protected int _animIDFire;

    // Durum Yönetimi
    protected enum EnemyState
    {
        Idle,
        Patrol,
        Chase,
        Attack,
        Fight,
    }

    protected EnemyState currentState = EnemyState.Idle;

    // Özel Değişkenler
    protected int currentPatrolIndex = 0;
    protected bool canFire = true;
    protected bool isWaiting = false;
    protected float distanceToPlayer;
    protected Vector3 lastKnownPlayerPosition;
    protected bool playerVisible = false;
    protected float _animationBlend;
    public bool isDie = false;

    // Vurulma tepkisi (sendeleme, düşme, kalkma) sürerken yapay zeka durur
    public bool IsReacting { get; set; }

    // Test sahnesindeki hedef: oyuncuyu görmezden gelir, noktaları arasında dolaşır
    public bool IsPassive { get; private set; }

    public GameObject PistolModel => pistolModel;

    #region Silah ve taktik

    [Header("Silah ve taktik")]
    [Tooltip("Elindeki silah (Assets/Guns). Boşsa aşağıdaki listeden rastgele seçilir.")]
    [SerializeField]
    private GunScriptableObject gun;

    [Tooltip("Rastgele seçilebilecek silahlar; bir silahı iki kez yazmak onu daha sık çıkarır")]
    [SerializeField]
    private GunScriptableObject[] gunChoices = new GunScriptableObject[0];

    [Tooltip("Hiç silahı yok, yumruklarıyla gelir")]
    [SerializeField]
    private bool isUnarmed;

    [Tooltip("Nasıl çatışır. Rastgele: silahına yakışan davranışı seçer.")]
    [SerializeField]
    private EnemyTactic tactic = EnemyTactic.Random;

    [Tooltip("Nöbetçi, yerinden en fazla bu kadar uzaklaşır (metre)")]
    [SerializeField]
    private float postRadius = 5f;

    [Tooltip("Silah sesini duyduğu uzaklık: yürüme yoluyla ölçülür, ses duvardan geçmez (metre)")]
    [SerializeField]
    private float hearingRange = 16f;

    public bool IsUnarmed => isUnarmed;

    private EnemyWeaponUse weapon;
    private bool hasChosen;
    private bool hasPost;
    private Quaternion postFacing;

    // Silahlı düşmanın aklı; bosslarda yoktur
    public EnemyTactics Tactics { get; set; }

    // Elindeki silahın durumu; elinden düştüyse null
    public EnemyWeaponUse Weapon => Aim != null && Aim.Gun != null ? weapon : null;

    public EnemyTactic Tactic
    {
        get => tactic;
        set
        {
            tactic = value;
            if (Tactics != null)
                Tactics.ChooseTactic();
        }
    }

    public float PostRadius
    {
        get => postRadius;
        set => postRadius = value;
    }

    [Tooltip("0 acemi, 0,5 sıradan, 1 usta: ne kadar çabuk ve isabetli ateş ettiği, vurulunca ne kadar zor sendelediği")]
    [Range(0f, 1f)]
    [SerializeField]
    private float skill = 0.5f;

    public float Skill
    {
        get => skill;
        set => skill = Mathf.Clamp01(value);
    }

    // Nişan alma süresi, sapma ve ara vermenin katı: usta az, acemi çok
    public float Slowness => Mathf.Lerp(1.35f, 0.65f, skill);

    public void SetHealth(int amount)
    {
        if (TryGetComponent(out EnemyHealth health))
            health.CurrentHealth = health.MaxHealth = Mathf.Max(1, amount);
    }

    // Oyuncunun canını azaltan düşman ve giden can
    public static event System.Action<EnemyController, int> HurtPlayer;

    private PlayerHealth playerHealth;

    public int PlayerHealthNow
    {
        get
        {
            if (playerHealth == null && playerTransform != null)
                playerTransform.TryGetComponent(out playerHealth);
            return playerHealth != null ? playerHealth.CurrentHealth : 0;
        }
    }

    // before: vuruştan önceki PlayerHealthNow. Blok ya da ıska hiçbir şey azaltmaz, haber de verilmez
    public void ReportHurt(int before)
    {
        int lost = before - PlayerHealthNow;
        if (lost > 0)
            HurtPlayer?.Invoke(this, lost);
    }

    public float HearingRange
    {
        get => hearingRange;
        set => hearingRange = value;
    }

    public Vector3 Post => hasPost ? post : home;
    public float DetectionRange => detectionRange;
    public float ChaseSpeed => chaseSpeed;
    public float PatrolSpeed => patrolSpeed;

    private Vector3 post;

    // Nişan alınan nokta; EnemyTactics her karede verir
    public Vector3 AimPoint { get; set; }

    // Ayakları EnemyStance adım adım yürütüyor; yürüme animasyonu oynamasın
    public bool FeetAreStepped { get; set; }

    public bool CanPullTrigger => Time.time >= holdFireUntil;

    private CharacterController playerBody;

    private CharacterController PlayerBody
    {
        get
        {
            if (playerBody == null && playerTransform != null)
                playerTransform.TryGetComponent(out playerBody);
            return playerBody;
        }
    }

    public float PlayerSpeed => PlayerBody != null ? PlayerBody.velocity.magnitude : 0f;

    // Oyuncunun göğsü ve başı; çömelince ve atlayınca gövdesiyle birlikte alçalır. Düşmanlar oyuncuyu buradan
    // görür, buraya nişan alır.
    public Vector3 PlayerChestPoint => playerTransform.position + Vector3.up * PlayerHeightAt(0.62f, 1.12f);
    // Duvarın arkasından uzanan oyuncunun yalnızca başı kayar, göğsü siperde kalır.
    public Vector3 PlayerHeadPoint =>
        playerTransform.position + Vector3.up * PlayerHeightAt(0.89f, 1.6f)
        + (PlayerBody != null && (playerMoves != null || playerBody.TryGetComponent(out playerMoves)) ? playerMoves.HeadShift : Vector3.zero);
    private DotGalacticos.PlayerMoves playerMoves;

    private float PlayerHeightAt(float share, float standing)
    {
        CharacterController body = PlayerBody;
        return body != null ? body.center.y + body.height * (share - 0.5f) : standing;
    }

    // Eline silah verir; null silahsız bırakır, yumruklarıyla dövüşür. Instantiate'ten hemen sonra çağrılabilir.
    public void Arm(GunScriptableObject newGun)
    {
        gun = newGun;
        isUnarmed = newGun == null;
        hasChosen = true;
        weapon = newGun != null ? new EnemyWeaponUse(newGun) : null;
        if (Aim != null)
            Aim.Give(newGun);
        SyncAmmo();
        if (Tactics != null)
            Tactics.ChooseTactic();
    }

    // Gövde kurulunca EnemyReactions çağırır
    public void ArmAtStart()
    {
        if (hasChosen)
            return;
        GunScriptableObject first = gun;
        if (first == null && !isUnarmed && gunChoices.Length > 0)
            first = gunChoices[Random.Range(0, gunChoices.Length)];
        Arm(first);
    }

    // Oyuncuyu fark edene kadar burada, bu yöne bakarak bekler
    public void HoldPost(Vector3 position, Quaternion facing)
    {
        hasPost = true;
        post = position;
        postFacing = Quaternion.Euler(0f, facing.eulerAngles.y, 0f);
        if (navMeshAgent != null && navMeshAgent.isOnNavMesh && (Tactics == null || Tactics.IsCalm))
            ChangeState(EnemyState.Patrol);
    }

    // Kalan mermi, silah elinden çıkarken yerdeki silaha yazılır
    public void SyncAmmo()
    {
        if (Aim == null)
            return;
        Aim.ClipLeft = weapon != null ? weapon.Clip : 0;
        Aim.SpareLeft = weapon != null ? weapon.Spare : 0;
    }

    public void DropWeapon(Vector3 velocity)
    {
        if (Aim != null)
            Aim.LoseGun(velocity);
    }

    // Boş silahı oyuncuya fırlatır
    public void ThrowWeapon(Vector3 target)
    {
        if (Aim == null || Aim.Gun == null)
            return;
        bool isLong = Aim.IsLong;
        Vector3 from = Aim.Gun.position;
        Vector3 way = target - from;
        float time = Mathf.Max(0.12f, way.magnitude / 13f);
        // Uçuş süresince düşeceği kadar yukarı atar
        Vector3 velocity = way / time - Physics.gravity * (time * 0.5f);
        GameObject thrown = Aim.LoseGun(velocity);
        if (thrown != null)
            thrown.AddComponent<EnemyThrownGun>().Launch(this, playerTransform, isLong ? 12 : 7);
    }

    // Yerdeki silahı alır
    public void TakeLoose(GunPickup loose)
    {
        int clip = loose.CurrentClipAmmo;
        int spare = loose.CurrentAmmo;
        Arm(loose.Gun);
        weapon.SetAmmo(clip, Mathf.Min(spare, weapon.ClipSize * 2));
        SyncAmmo();
        Destroy(loose.gameObject);
    }

    // error: silahın kendi sapmasının katı
    public void Shoot(float error)
    {
        if (Weapon == null || bulletPrefab == null || weapon.Clip <= 0)
            return;
        weapon.Fired();
        SyncAmmo();

        // Namlu duvarın içinde kaldıysa mermi göğüsten çıkar, yoksa duvarın arkasını vururdu
        Vector3 chest = transform.position + Vector3.up * (Tactics != null ? Tactics.ShoulderHeight : ShoulderHeight);
        Vector3 muzzle = Aim.Muzzle;
        if (Physics.Linecast(chest, muzzle, EnemyCover.SolidMask, QueryTriggerInteraction.Ignore))
            muzzle = chest;
        Vector3 forward = (AimPoint - muzzle).normalized;
        float spread = (weapon.Error * error * Slowness + PlayerSpeed * movingTargetError) * aimPenalty
            + (playerMoves != null ? playerMoves.Evasion : 0f);
        Vector3 center = Deviate(forward, spread);

        Aim.Kick();
        CombatEffects.MuzzleFlash(muzzle, center);
        // Boss kartının düşman hasarını artırması eskisi gibi işler: 10, normal düşmanın hasarıdır
        float damage = weapon.Damage * Damage / 10f;
        for (int i = 0; i < weapon.Pellets; i++)
        {
            Vector3 direction = weapon.PelletSpread > 0f ? Deviate(center, weapon.PelletSpread) : center;
            GameObject bullet = Instantiate(bulletPrefab, muzzle, Quaternion.LookRotation(direction));
            bullet.GetComponent<EnemyProjectile>().Launch(muzzle, direction, bulletSpeed, damage, this);
        }
        PlayGunSound(weapon.Gun);
        if (weapon.WorksBolt && weapon.Clip > 0)
            StartCoroutine(WorkBolt());
    }

    private static Vector3 Deviate(Vector3 direction, float degrees)
    {
        Vector2 miss = Random.insideUnitCircle * Mathf.Tan(degrees * Mathf.Deg2Rad);
        return Quaternion.LookRotation(direction) * new Vector3(miss.x, miss.y, 1f).normalized;
    }

    private void PlayGunSound(GunScriptableObject source)
    {
        AudioScriptableObject sounds = source.AudioConfig;
        if (sounds != null && GameAudio.Has(sounds.FireEvent))
            GameAudio.Play(sounds.FireEvent, Aim.Muzzle, weapon.ShotVolume);
        else if (sounds != null && sounds.FireClips != null && sounds.FireClips.Length > 0)
            GameAudio.PlayClip(
                sounds.FireClips[Random.Range(0, sounds.FireClips.Length)], Aim.Muzzle, weapon.ShotVolume, SoundBus.Guns, 1f, 120f);
        else
            PlayShootSound();
    }

    private IEnumerator WorkBolt()
    {
        yield return new WaitForSeconds(0.45f);
        if (isDie || Weapon == null)
            yield break;
        GunHandling.PlaySound("BoltBack", transform.position + Vector3.up * ShoulderHeight, 0.6f, GunType.Kar98);
        yield return new WaitForSeconds(0.35f);
        if (!isDie && Weapon != null)
            GunHandling.PlaySound("BoltForward", transform.position + Vector3.up * ShoulderHeight, 0.7f, GunType.Kar98);
    }

    public void PlayReloadSound()
    {
        if (weapon != null)
            StartCoroutine(ReloadSounds(weapon.Gun.Type));
    }

    // Duyan oyuncu, düşmanın o an ateş edemediğini bilir: üç ayrı, seçilen ses
    private IEnumerator ReloadSounds(GunType gun)
    {
        bool isPistol = gun == GunType.Pistol || gun == GunType.M1911 || gun == GunType.G18;
        bool hasShells = gun == GunType.Shotgun || gun == GunType.Kar98;
        string first = hasShells ? "BoltBack" : isPistol ? "PistolMagOut" : "RifleMagOut";
        string second = hasShells ? "ShellIn" : isPistol ? "PistolMagIn" : "RifleMagIn";
        string third = isPistol && gun != GunType.Pistol ? "SlideForward" : "BoltForward";
        yield return new WaitForSeconds(0.25f);
        foreach (string sound in new[] { first, second, third })
        {
            if (isDie || Weapon == null)
                yield break;
            GunHandling.PlaySound(sound, transform.position + Vector3.up * ShoulderHeight, 0.85f, gun);
            yield return new WaitForSeconds(0.55f);
        }
    }

    // Çatışma ya da arama bitti: devriyesine ya da nöbet yerine döner
    public void ReturnToDuty()
    {
        if (navMeshAgent == null || !navMeshAgent.enabled || !navMeshAgent.isOnNavMesh)
            return;
        navMeshAgent.updateRotation = true;
        ChangeState(EnemyState.Patrol);
    }

    // Topallıyorsa istediği hıza çıkamaz
    public float Limited(float speed) => MoveSpeed(speed);

    #endregion

    // Silahı oyuncuya doğrultan parça; fizik gövdesi kurulamayan düşmanda yoktur
    public EnemyAim Aim { get; set; }

    // Yumruk yumruğa dövüşen parça
    public EnemyMelee Melee { get; set; }

    [Header("Yakın dövüş")]
    [Tooltip("Nasıl dövüşür. Random: her düşman doğarken rastgele seçilir.")]
    [SerializeField]
    private MeleeStyle meleeStyle = MeleeStyle.Random;

    public MeleeStyle Style
    {
        get => meleeStyle;
        set => meleeStyle = value;
    }

    // Silahı olmayan, ya da silahsız oyuncunun üstüne yürüyen düşman uzaktan ateş etmez
    private float ShootRange => Melee != null && Melee.WantsFistFight(playerTransform) ? 0f : attackRange;

    // Silah kolundan vurulan düşman daha kötü nişan alır ve bir süre ateş edemez
    private float aimPenalty = 1f;
    private float holdFireUntil;

    // Bacağından vurulan düşman topallar
    private float speedFactor = 1f;
    private Vector3 home;

    protected virtual void Start()
    {
        // Eğer player referansı verilmediyse, tag ile bulma
        if (playerTransform == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                playerTransform = player.transform;
            }
        }

        // Eğer NavMeshAgent referansı verilmediyse, kendinden alma
        if (navMeshAgent == null)
        {
            navMeshAgent = GetComponent<NavMeshAgent>();
        }

        // Eğer Animator referansı verilmediyse, kendinden alma
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }

        if (weaponMuzzle == null)
        {
            weaponMuzzle = transform.Find("Muzzle");
        }
        // Animator parametrelerini ayarla
        AssignAnimationIDs();

        home = transform.position;
        // Başlangıç durumu
        ChangeState(EnemyState.Patrol);
    }

    protected virtual void AssignAnimationIDs()
    {
        _animIDSpeed = Animator.StringToHash("Speed");
        _animIDFire = Animator.StringToHash("isShooting");
    }

    protected virtual void Update()
    {
        if (IsReacting && !isDie)
            return;

        if (!IsStopEnemy())
        {
            if (IsPassive)
            {
                UpdateAnimation();
                UpdatePatrolState();
                return;
            }

            distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

            // Fark etmediği oyuncuyla dövüşmez: arkasından sessizce yaklaşılabilir
            if (Melee != null && (Tactics == null || Tactics.IsAware || Melee.IsEngaged) && Melee.Think(playerTransform, distanceToPlayer))
            {
                if (currentState != EnemyState.Fight)
                {
                    if (Tactics != null)
                        Tactics.LetGo();
                    navMeshAgent.updateRotation = false;
                    ChangeState(EnemyState.Fight);
                }
                UpdateAnimation();
                return;
            }
            if (currentState == EnemyState.Fight)
            {
                navMeshAgent.updateRotation = true;
                ChangeState(EnemyState.Chase);
                if (Tactics != null)
                    Tactics.Resume();
            }

            if (Tactics != null)
            {
                if (Tactics.Think(playerTransform, distanceToPlayer))
                {
                    // Taktik bitince ReturnToDuty devriyeyi yeniden başlatır
                    currentState = Tactics.IsCalm ? currentState : EnemyState.Chase;
                    UpdateAnimation();
                    return;
                }
                if (currentState != EnemyState.Patrol && currentState != EnemyState.Idle)
                    ChangeState(EnemyState.Patrol);
                UpdateAnimation();
                UpdatePatrolState();
                return;
            }

            // Oyuncuyu görüş kontrolü
            CheckPlayerVisibility();
            UpdateAnimation();

            // Durum makinesi
            switch (currentState)
            {
                case EnemyState.Idle:
                    UpdateIdleState();
                    break;
                case EnemyState.Patrol:
                    UpdatePatrolState();
                    break;
                case EnemyState.Chase:
                    UpdateChaseState();
                    break;
                case EnemyState.Attack:
                    UpdateAttackState();
                    break;
            }
        }
        else
        {
            EnemyDieActions();
        }
    }

    protected virtual void EnemyDieActions()
    {
        CharacterController characterController = GetComponent<CharacterController>();
        characterController.enabled = false;
        navMeshAgent.enabled = false;
        if (Tactics != null)
            Tactics.enabled = false;
        animator.SetLayerWeight(1, 0f);
    }

    // Ayağa kalkınca ya da dengesini bulunca kendisini vuran oyuncunun peşine düşer
    public virtual void ResumeAfterReaction()
    {
        if (isDie || navMeshAgent == null || !navMeshAgent.isOnNavMesh)
            return;
        _animationBlend = 0f;
        if (IsPassive)
        {
            ChangeState(EnemyState.Patrol);
            return;
        }
        if (Tactics != null)
        {
            currentState = EnemyState.Chase;
            Tactics.Resume();
            return;
        }
        lastKnownPlayerPosition = playerTransform.position;
        ChangeState(EnemyState.Chase);
    }

    // Oyuncunun nerede olduğunu öğrenir ve üstüne gelir; görmesi gerekmez
    public void Alert()
    {
        if (isDie || playerTransform == null || navMeshAgent == null || !navMeshAgent.isOnNavMesh)
            return;
        if (Tactics != null)
        {
            Tactics.Alert(playerTransform);
            return;
        }
        lastKnownPlayerPosition = playerTransform.position;
        if (currentState != EnemyState.Attack && currentState != EnemyState.Fight)
            ChangeState(EnemyState.Chase);
    }

    public void SetPassive(bool passive)
    {
        IsPassive = passive;
        if (passive && Melee != null)
            Melee.Disengage();
        if (passive && Tactics != null)
            Tactics.BeCalm();
        if (isDie || navMeshAgent == null || !navMeshAgent.isOnNavMesh)
            return;
        ChangeState(EnemyState.Patrol);
    }

    public void SetPatrolPoints(Transform[] points)
    {
        patrolPoints = points;
    }

    // factor: sapmanın katı, seconds: ateş edemediği süre
    public void InjureGunArm(float factor, float seconds)
    {
        aimPenalty = factor;
        HoldFire(seconds);
    }

    public void HoldFire(float seconds)
    {
        holdFireUntil = Mathf.Max(holdFireUntil, Time.time + seconds);
    }

    public void Limp(float factor)
    {
        speedFactor = factor;
        if (navMeshAgent != null && (Tactics == null || Tactics.IsCalm))
            navMeshAgent.speed = MoveSpeed(currentState == EnemyState.Chase ? chaseSpeed : patrolSpeed);
    }

    // Topallayan düşman yavaşlar ama yerinde sayıyormuş gibi görünecek kadar değil
    private float MoveSpeed(float speed)
    {
        return Mathf.Max(speed * speedFactor, Mathf.Min(speed, 0.9f));
    }

    public virtual bool IsStopEnemy()
    {
        return isDie;
    }

    public virtual void OnDieSound()
    {
        Speak(DieAudioClips);
    }

    // Her düşmanın sesi biraz farklı kalınlıkta; aynı adam hep aynı sesle bağırır
    private void Speak(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0)
            return;
        float tone = Mathf.Lerp(0.9f, 1.08f, Mathf.Repeat(Mathf.Abs(GetInstanceID()) * 0.618f, 1f));
        GameAudio.PlayClip(clips[Random.Range(0, clips.Length)], transform.position + Vector3.up * 1.5f, 1f, SoundBus.Voice, tone);
    }

    public virtual void OnHurtSound()
    {
        Speak(HurtAudioClips);
    }

    protected virtual void OnFootStep(AnimationEvent animationEvent)
    {
        if (animationEvent.animatorClipInfo.weight > 0.5f)
            CombatSounds.Step(transform.position, navMeshAgent != null ? navMeshAgent.velocity.magnitude : 1.5f, false);
    }

    protected virtual void UpdateAnimation()
    {
        float currentHorizontalSpeed = new Vector3(
            navMeshAgent.velocity.x,
            0f,
            navMeshAgent.velocity.z
        ).magnitude;

        float animSpeed = currentHorizontalSpeed;
        if (currentHorizontalSpeed < 0.1f || FeetAreStepped)
            animSpeed = 0f;
        if (currentHorizontalSpeed > 6f)
            animSpeed = 6f;

        _animationBlend = Mathf.Lerp(_animationBlend, animSpeed, Time.deltaTime * speedChangeRate);
        animator.SetFloat("Speed", gaits != null && gaits.Length > 0 ? MatchClipSpeed(_animationBlend) : _animationBlend);
        if (Aim != null && gaits != null && gaits.Length > 0 && _animationBlend > patrolSpeed + 0.6f)
            Aim.CarryReady();
    }

    // Hareket ağacında adımları bu hıza uyan yeri bulur. Hız hiçbir klibe uymuyorsa klip yavaşlar ya da hızlanır,
    // yoksa ayaklar yerde kayar.
    private float MatchClipSpeed(float speed)
    {
        if (legLength <= 0f)
            legLength = MeasureLeg();
        speed /= legLength;

        float slowest = gaits[0].y * 0.6f;
        if (speed <= slowest)
        {
            animator.speed = speed > 0.1f ? 0.6f : 1f;
            return gaits[0].x * speed / slowest;
        }
        for (int i = 0; i < gaits.Length; i++)
        {
            if (speed > gaits[i].y)
                continue;
            animator.speed = i == 0 ? speed / gaits[0].y : 1f;
            return i == 0
                ? gaits[0].x
                : Mathf.Lerp(gaits[i - 1].x, gaits[i].x, Mathf.InverseLerp(gaits[i - 1].y, gaits[i].y, speed));
        }
        Vector2 fastest = gaits[gaits.Length - 1];
        animator.speed = Mathf.Min(speed / fastest.y, 1.5f);
        return fastest.x;
    }

    private float legLength;

    private float MeasureLeg()
    {
        if (!animator.isHuman)
            return 0.8f;
        Vector3 hip = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
        Vector3 knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position;
        Vector3 foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot).position;
        return Mathf.Max(0.3f, Vector3.Distance(hip, knee) + Vector3.Distance(knee, foot));
    }

    // Kemik katmanı hariç: görüş çizgisi düşmanın kendi gövdesine ya da bir cesede takılmasın
    private const int VisibilityMask = Physics.DefaultRaycastLayers & ~(1 << 10);

    // Dövüşen düşman oyuncuyu bir an gözden kaybetse de nerede olduğunu bilir
    public void Remember(Vector3 position)
    {
        lastKnownPlayerPosition = position;
    }

    protected virtual void CheckPlayerVisibility()
    {
        playerVisible = false;

        if (distanceToPlayer <= detectionRange)
        {
            Vector3 directionToPlayer = (playerTransform.position - transform.position).normalized;

            if (
                Physics.Raycast(
                    transform.position + Vector3.up * 0.4f,
                    directionToPlayer,
                    out RaycastHit hit,
                    detectionRange,
                    VisibilityMask
                )
            )
            {
                if (hit.transform == playerTransform)
                {
                    playerVisible = true;
                    lastKnownPlayerPosition = playerTransform.position;

                    if (distanceToPlayer <= ShootRange)
                    {
                        if (currentState != EnemyState.Attack)
                        {
                            ChangeState(EnemyState.Attack);
                        }
                    }
                    else
                    {
                        if (currentState != EnemyState.Chase)
                        {
                            ChangeState(EnemyState.Chase);
                        }
                    }
                }
            }
        }

        if (
            !playerVisible
            && (currentState == EnemyState.Chase || currentState == EnemyState.Attack)
        )
        {
            if (currentState == EnemyState.Attack)
            {
                ChangeState(EnemyState.Chase);
                navMeshAgent.SetDestination(lastKnownPlayerPosition);
            }

            if (
                Vector3.Distance(transform.position, lastKnownPlayerPosition) < waypointStopDistance
                || (!navMeshAgent.hasPath && !navMeshAgent.pathPending)
            )
            {
                ChangeState(EnemyState.Patrol);
            }
        }
    }

    protected virtual void UpdateIdleState()
    {
        if (!isWaiting)
        {
            StartCoroutine(WaitAndTransition(waitTime, EnemyState.Patrol));
        }
    }

    protected virtual void UpdatePatrolState()
    {
        if (hasPost)
        {
            StandAtPost();
            return;
        }
        if (patrolPoints.Length == 0)
            return;

        if (!navMeshAgent.pathPending && navMeshAgent.remainingDistance <= waypointStopDistance)
        {
            if (!isWaiting)
            {
                StartCoroutine(WaitAndTransition(waitTime, EnemyState.Patrol));
            }
        }
    }

    private void StandAtPost()
    {
        Vector3 away = post - transform.position;
        away.y = 0f;
        bool isThere = away.magnitude < 0.5f || !navMeshAgent.pathPending && navMeshAgent.remainingDistance < 0.3f;
        navMeshAgent.updateRotation = !isThere;
        if (isThere)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, postFacing, 140f * Time.deltaTime);
    }

    protected virtual void UpdateChaseState()
    {
        if (playerVisible)
        {
            navMeshAgent.SetDestination(playerTransform.position);

            if (distanceToPlayer <= ShootRange)
            {
                ChangeState(EnemyState.Attack);
            }
        }
    }

    protected virtual void UpdateAttackState()
    {
        if (playerVisible)
        {
            Vector3 direction = (playerTransform.position - transform.position).normalized;
            direction.y = 0;
            Quaternion lookRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                lookRotation,
                Time.deltaTime * 5f
            );

            if (Aim != null)
                Aim.AimAt(playerTransform.position + Vector3.up * TargetHeight);

            if (canFire && Time.time >= holdFireUntil && (Aim == null || Aim.IsOnTarget))
            {
                StartCoroutine(FireRoutine());
            }
        }
        else if (distanceToPlayer > attackRange)
        {
            ChangeState(EnemyState.Chase);
        }
    }

    protected virtual void ChangeState(EnemyState newState)
    {
        if (currentState == EnemyState.Attack)
        {
            animator.SetBool(_animIDFire, false);
            if (Aim != null)
                Aim.Lower();
        }

        currentState = newState;

        switch (currentState)
        {
            case EnemyState.Idle:
                navMeshAgent.isStopped = true;
                break;

            case EnemyState.Patrol:
                navMeshAgent.isStopped = false;
                navMeshAgent.speed = MoveSpeed(patrolSpeed);
                SetNextPatrolPoint();
                break;

            case EnemyState.Chase:
                navMeshAgent.isStopped = false;
                navMeshAgent.speed = MoveSpeed(chaseSpeed);
                if (playerTransform != null)
                {
                    navMeshAgent.SetDestination(playerTransform.position);
                }
                break;

            case EnemyState.Fight:
                navMeshAgent.isStopped = true;
                break;

            case EnemyState.Attack:
                navMeshAgent.isStopped = true;
                HoldFire(firstShotDelay);
                if (Aim == null)
                    animator.SetBool(_animIDFire, true);
                break;
        }
    }

    protected virtual void SetNextPatrolPoint()
    {
        if (hasPost)
        {
            navMeshAgent.SetDestination(post);
            return;
        }

        // Devriyesi olmayan düşman kovalamacadan sonra ilk durduğu yere döner
        if (patrolPoints.Length == 0)
        {
            navMeshAgent.SetDestination(home);
            return;
        }

        currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
        if (patrolPoints[currentPatrolIndex] == null)
            return;
        navMeshAgent.SetDestination(patrolPoints[currentPatrolIndex].position);
    }

    protected virtual IEnumerator WaitAndTransition(float time, EnemyState nextState)
    {
        isWaiting = true;
        yield return new WaitForSeconds(time);
        while (IsReacting && !isDie)
            yield return null;
        isWaiting = false;
        if (isDie)
            yield break;

        if (currentState == EnemyState.Idle || currentState == EnemyState.Patrol)
        {
            ChangeState(nextState);
        }
    }

    protected virtual IEnumerator FireRoutine()
    {
        canFire = false;

        if (bulletPrefab != null)
        {
            FireBullet();
            PlayShootSound();
        }

        // Oyuncu yakında biriyle dövüşürken uzaktakiler daha seyrek sıkar
        yield return new WaitForSeconds((MeleeRing.IsBusy ? 2.2f : 1f) / fireRate);
        canFire = true;
    }

    private void FireBullet()
    {
        Vector3 target = playerTransform.position + Vector3.up * TargetHeight;
        Vector3 chest = transform.position + Vector3.up * ShoulderHeight;
        Vector3 toTarget = (target - chest).normalized;

        // Mermi namludan, silah yoksa silahı tutan elin önünden çıkar. El duvarın içinde kaldıysa göğüsten çıkar,
        // yoksa düşman duvarın arkasını vurabilirdi.
        Transform hand = animator.isHuman
            ? animator.GetBoneTransform(HumanBodyBones.RightHand)
            : null;
        Vector3 muzzle =
            Aim != null && Aim.Gun != null ? Aim.Muzzle
            : hand != null ? hand.position + toTarget * BarrelLength
            : weaponMuzzle != null ? weaponMuzzle.position
            : chest;
        if (Physics.Linecast(chest, muzzle, VisibilityMask & ~(1 << 9), QueryTriggerInteraction.Ignore))
            muzzle = chest;

        float error = aimError;
        if (playerTransform.TryGetComponent(out CharacterController player))
            error += player.velocity.magnitude * movingTargetError;
        error *= aimPenalty;

        Vector2 miss = Random.insideUnitCircle * Mathf.Tan(error * Mathf.Deg2Rad);
        Quaternion aim = Quaternion.LookRotation(target - muzzle);
        Vector3 direction = aim * new Vector3(miss.x, miss.y, 1f).normalized;

        if (Aim != null)
            Aim.Kick();
        CombatEffects.MuzzleFlash(muzzle, direction);
        GameObject bullet = Instantiate(bulletPrefab, muzzle, aim);
        bullet.GetComponent<EnemyProjectile>().Launch(muzzle, direction, bulletSpeed, Damage, this);
    }

    // Oyuncunun göğsü, düşmanın omzu ve elden namlu ucuna uzaklık (metre)
    private const float TargetHeight = 1.15f;
    private const float ShoulderHeight = 1.35f;
    private const float BarrelLength = 0.28f;

    protected virtual void PlayShootSound()
    {
        if (GameAudio.Has("Gun.Pistol"))
            GameAudio.Play("Gun.Pistol", transform.position + Vector3.up * ShoulderHeight);
        else
            GameAudio.PlayClip(shootSound, transform.position, 1f, SoundBus.Guns);
    }

    public void IncreaseDamage(float amount)
    {
        Damage *= amount;
    }

    // Ölünce üzerindekiler cesedinde kalır, yere bir şey düşmez
    public void CarryLoot()
    {
        CorpseLoot.Create(gameObject, ammoDrops, dropChanceOverall);
        // Silahı elinden düşer; oyuncu yerden alır. Boss tabancası bossun elinde kalır
        if (weapon != null)
            DropWeapon(transform.forward * 0.7f + Vector3.up * 0.8f + Random.insideUnitSphere * 0.4f);
    }

    protected virtual void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}
