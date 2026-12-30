using DotGalacticos.Sound;
using DotGalacticos.Guns.Demo;
using DotGalacticos.Melee;
using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos
{
    // Silah eldeyken boşluk tuşuyla ağır çekimde atlayış, Ctrl ile eğilme ve duvar dibinde nişan alınca
    // kendiliğinden yana (eğilmişken siperin üstüne) uzanma. Sahneye elle konmaz, FirstPersonView ekler.
    // Kamerayı ve görünen gövdeyi FirstPersonView, hareketi ThirdPersonController buradan okur.
    [DefaultExecutionOrder(-20)]
    public class PlayerMoves : MonoBehaviour
    {
        private enum Stance
        {
            Standing,
            Leaping,
            Lying,
            Rising,
        }

        [Header("Atlayış")]
        [SerializeField]
        [Tooltip("Atlarken yatay hız (m/sn)")]
        private float LeapSpeed = 6.6f;

        [SerializeField]
        [Tooltip("Ayakların yerden yüksekliği (metre)")]
        private float LeapHeight = 0.5f;

        [SerializeField, Range(0.1f, 1f)]
        [Tooltip("Havadayken zamanın hızı; 1 ağır çekimi kapatır")]
        private float SlowTime = 0.3f;

        [SerializeField, Range(0.3f, 1f)]
        [Tooltip("Ağır çekimde oyuncunun elleri (ateş, nişan, şarjör) gerçek hızının bu kadarıyla çalışır; düşmanlar yavaş kalır")]
        private float HandTime = 0.85f;

        [SerializeField]
        [Tooltip("Havadayken atılan merminin hasar katı")]
        private float LeapDamage = 1.5f;

        [SerializeField]
        [Tooltip("Havadayken düşman mermilerine eklenen sapma (derece)")]
        private float LeapEvasion = 3f;

        [SerializeField]
        [Tooltip("Ayağa kalktıktan sonra yeni atlayışa kadar geçen süre (saniye)")]
        private float LeapPause = 0.7f;

        [SerializeField]
        [Tooltip("Yere inince en az bu kadar yatar (saniye); boşluk basılı tutulursa yatmaya devam eder")]
        private float LieTime = 0.3f;

        [SerializeField]
        private float RiseTime = 0.5f;

        [SerializeField]
        [Tooltip("Yön tuşu basılıyken inince yatmadan bu sürede toparlanır (saniye)")]
        private float QuickRiseTime = 0.36f;

        [Header("Eğilme")]
        [SerializeField, Range(0.2f, 1f)]
        [Tooltip("Eğilirken yürüme hızının oranı")]
        private float CrouchPace = 0.6f;

        [SerializeField]
        private float CrouchTime = 0.24f;

        [Header("Duvardan uzanma")]
        [SerializeField]
        [Tooltip("Başın yana en çok çıkışı (metre)")]
        private float LeanReach = 0.55f;

        [SerializeField]
        [Tooltip("Önündeki duvar bundan yakınsa uzanır (metre)")]
        private float LeanWallDistance = 1.3f;

        // Göz ayaktayken 1.6 m; eğilince ve yatınca bu kadar iner
        private const float CrouchDrop = 0.65f;
        private const float LyingDrop = 1.2f;

        private const float StandingHeight = 1.8f;
        private const float CrouchHeight = 1.1f;
        private const float LyingHeight = 0.65f;

        // Yatar duruma geçme ve yerde kayma
        private const float ProneTime = 0.5f;
        private const float SlideDrag = 7f;

        // Ağır çekim balkondan düşerken bile bundan uzun sürmez (gerçek saniye)
        private const float LongestSlow = 2.4f;

        // Başın çevresinde boş kalması gereken pay, uzanınca açılması gereken en az görüş (metre)
        private const float HeadRadius = 0.12f;
        private const float LeanGain = 1.2f;
        private const float LeanMargin = 0.1f;

        private const int PlayerLayer = 6;
        private const int BoneLayer = 10;

        // Erken basılan boşluk bu kadar bekletilir (gerçek saniye)
        private const float LeapBuffer = 0.3f;

        private ThirdPersonController player;
        private CharacterController body;
        private FirstPersonView view;
        private ShootController shooting;
        private PlayerGunSelector guns;
        private PlayerHealth health;
        private PlayerMelee melee;
        private SphereCollider head;
        private float eyeHeight;

        private Stance stance;
        private Vector3 leapVelocity;
        private float stanceTime;
        private float slowFor;
        private float crouch;
        private float prone;
        private float riseTime = 0.5f;
        private float restedAt;
        private float askedAt = float.NegativeInfinity;
        private readonly Collider[] met = new Collider[16];
        private readonly HashSet<EnemyReactions> bumped = new HashSet<EnemyReactions>();

        // x yana, y yukarı (metre)
        private Vector2 lean;
        private Vector2 leanSpeed;
        private bool isLeaning;

        private static float normalStep;
        private float timeScale = 1f;

        // Havada, yerde yatarken ve kalkarken
        public bool IsDown => stance != Stance.Standing;

        // Ağır çekimin gücü (0-1)
        public float Slowness { get; private set; }

        // Oyuncunun ellerinin dünyaya göre hızı; ağır çekimde 1'den büyük
        public float HandRate =>
            timeScale < 1f ? Mathf.Max(1f, Mathf.Lerp(1f, HandTime, Slowness) / timeScale) : 1f;

        private bool IsSliding => stance == Stance.Lying && stanceTime < LieTime;
        public float ShotPower => stance == Stance.Leaping || IsSliding ? LeapDamage : 1f;
        public bool IsDiving => stance == Stance.Leaping || IsSliding;
        public float Evasion => stance == Stance.Leaping || IsSliding ? LeapEvasion : 0f;

        // Kalkarken bacaklar gövdenin altına toplanır (0-1)
        public float Gather => stance == Stance.Rising ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(prone)) : 0f;

        // Gözün ayaktaki yerine göre kayması (oyuncunun kendi uzayı, metre)
        public Vector3 EyeShift
        {
            get
            {
                float drop = Mathf.Lerp(CrouchDrop * Smooth(crouch), LyingDrop, Smooth(prone));
                return new Vector3(lean.x, lean.y - drop - lean.x * lean.x * 0.25f, 0f);
            }
        }

        // Çömelirken ve uzanırken kalçanın kayması (oyuncunun kendi uzayı, metre)
        public Vector3 HipShift
        {
            get
            {
                float low = Smooth(crouch) * (1f - Smooth(prone));
                return new Vector3(lean.x * 0.35f, -0.5f * low * (1f - lean.y / CrouchDrop), -0.1f * low);
            }
        }

        // -1 sola, 1 sağa tam uzanmış
        public float LeanAmount => lean.x / LeanReach;
        public float CrouchAmount => Smooth(crouch) * (1f - Smooth(prone));

        // Atlayışın yönü (dünya uzayı) ve gövdenin o yöne ne kadar yattığı
        public Vector3 LeapDirection { get; private set; } = Vector3.forward;
        public float Prone => Smooth(prone);

        // Yana atlarken baş atladığı yana yatar (derece)
        public float ViewRoll
        {
            get
            {
                float side = Vector3.Dot(LeapDirection, transform.right);
                float leaning = stance == Stance.Leaping || stance == Stance.Lying ? Mathf.Sin(Mathf.PI * Smooth(prone)) : 0f;
                return -LeanAmount * 11f - side * 9f * leaning;
            }
        }

        // Uzanan başın normal yerine göre kayması (dünya uzayı). Düşmanlar başı burada görür.
        public Vector3 HeadShift => transform.TransformVector(new Vector3(lean.x, lean.y, 0f));

        private static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, t);

        private void Awake()
        {
            player = GetComponent<ThirdPersonController>();
            body = GetComponent<CharacterController>();
            view = GetComponent<FirstPersonView>();
            shooting = GetComponent<ShootController>();
            guns = GetComponent<PlayerGunSelector>();
            health = GetComponent<PlayerHealth>();
            eyeHeight = view.EyeHeight;
            if (normalStep <= 0f)
                normalStep = Time.fixedDeltaTime;

            // Duvarın arkasından çıkan baş vurulabilsin; gövdenin çarpışması duvarın arkasında kalır
            var target = new GameObject("LeanHead");
            target.layer = PlayerLayer;
            target.transform.SetParent(transform, false);
            head = target.AddComponent<SphereCollider>();
            head.radius = 0.14f;
            head.enabled = false;
        }

        private void OnDestroy()
        {
            Time.fixedDeltaTime = normalStep;
            // Menü zamanı durdurduysa ona dokunma
            if (timeScale < 1f && Time.timeScale > 0f)
                Time.timeScale = 1f;
        }

        private void Update()
        {
            if (LoadingScreen.IsVisible || Time.timeScale == 0f)
                return;
            if (melee == null)
                TryGetComponent(out melee);

            bool isAlive = health.CurrentHealth > 0;
            if (isAlive)
            {
                Leap();
                Crouch();
                Lean();
                Fit();
            }
            RunTime(isAlive);
        }

        #region Atlayış

        private bool IsHandFree => (melee == null || melee.IsFree) && view.Floored <= 0f;

        private void Leap()
        {
            stanceTime += Time.deltaTime;
            if (Input.GetKeyDown(KeyCode.Space))
                askedAt = Time.unscaledTime;
            switch (stance)
            {
                case Stance.Standing:
                    // Eller boşken boşluk bloktur
                    if (Time.unscaledTime - askedAt < LeapBuffer && Time.time >= restedAt && !guns.IsUnarmed && !guns.IsThrowing && player.Grounded && IsHandFree)
                        TakeOff();
                    break;

                case Stance.Leaping:
                    prone = Mathf.MoveTowards(prone, 1f, Time.deltaTime / ProneTime);
                    slowFor += Time.unscaledDeltaTime;
                    Bump();
                    // Duvara çarpınca o yöndeki hızı biter
                    if (stanceTime > 0.06f && (body.collisionFlags & CollisionFlags.Sides) != 0)
                    {
                        Vector3 real = Flat(body.velocity);
                        if (real.sqrMagnitude < leapVelocity.sqrMagnitude)
                            leapVelocity = real;
                    }
                    if (stanceTime > 0.12f && player.Grounded && player.VerticalVelocity <= 0f)
                    {
                        Enter(Stance.Lying);
                        Jolt(new Vector3(6f, 0f, 5f * Side), new Vector3(0f, -0.07f, 0f));
                        GameAudio.PlayOwn("Body.Fall", 0.6f);
                        GameAudio.PlayOwn("Step.Land");
                    }
                    break;

                case Stance.Lying:
                    prone = Mathf.MoveTowards(prone, 1f, Time.deltaTime / 0.12f);
                    leapVelocity *= Mathf.Exp(-SlideDrag * Time.deltaTime);
                    Bump();
                    bool stays = Input.GetKey(KeyCode.Space) && !guns.IsUnarmed;
                    // Koşmak isteyen yerde beklemez, inişin hızıyla toparlanır
                    bool hurries = player.MoveDirection.sqrMagnitude > 0.01f;
                    if (stanceTime >= (hurries ? 0.1f : LieTime) && !stays && Headroom() > CrouchHeight)
                    {
                        riseTime = hurries ? QuickRiseTime : RiseTime;
                        Enter(Stance.Rising);
                    }
                    break;

                case Stance.Rising:
                    leapVelocity = Vector3.zero;
                    prone = Mathf.MoveTowards(prone, 0f, Time.deltaTime / riseTime);
                    if (prone <= 0f)
                    {
                        restedAt = Time.time + LeapPause;
                        Enter(Stance.Standing);
                    }
                    break;
            }
            bool isCarried = stance == Stance.Leaping || stance == Stance.Lying;
            player.IsLeaping = isCarried;
            player.LeapVelocity = isCarried ? leapVelocity : Vector3.zero;
        }

        private void Enter(Stance next)
        {
            stance = next;
            stanceTime = 0f;
        }

        // Basılan yöne, hiçbir yöne basılmıyorsa ileri atlar
        private void TakeOff()
        {
            Vector3 way = player.MoveDirection;
            LeapDirection = way.sqrMagnitude > 0.01f ? way : transform.forward;
            leapVelocity = LeapDirection * LeapSpeed;
            slowFor = 0f;
            askedAt = float.NegativeInfinity;
            bumped.Clear();
            Enter(Stance.Leaping);
            player.Hop(LeapHeight);
            Jolt(new Vector3(-3f, 0f, -4f * Side), new Vector3(0f, -0.05f, 0f));
            GameAudio.PlayOwn("Melee.Whoosh", 0.9f, 0.75f);
            GameAudio.PlayOwn("Foley.Raise");
        }

        private float Side => Vector3.Dot(LeapDirection, transform.right);

        // Yerden kopuşu ve yere inişi baş hisseder; nişan alınan yön değişmez
        private void Jolt(Vector3 angles, Vector3 shift) => view.Flinch.Hit(angles, shift, 0f);

        // Yoluna çıkan düşmana bütün ağırlığıyla çarpar ve onu yere serer
        private void Bump()
        {
            float speed = leapVelocity.magnitude;
            if (speed < 3f)
                return;
            Vector3 way = leapVelocity / speed;
            Vector3 middle = transform.position + Vector3.up * (body.height * 0.5f + 0.1f) + way * 0.45f;
            int count = Physics.OverlapSphereNonAlloc(middle, 0.5f, met, 1 << BoneLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                EnemyReactions enemy = met[i].GetComponentInParent<EnemyReactions>();
                if (enemy == null || !enemy.IsStanding || !bumped.Add(enemy))
                    continue;
                // İnce duvarın öbür yanındakine değmez
                if (Physics.Linecast(transform.position + Vector3.up * 0.6f, enemy.BellyPoint, EnemyCover.SolidMask, QueryTriggerInteraction.Ignore))
                    continue;
                enemy.TakeBlow(
                    new Blow
                    {
                        Kind = StrikeKind.Kick, BreaksGuard = true, Damage = 8, Balance = 200f, Weight = 1.5f, Impulse = 26f, Knockback = 0.5f,
                        Stumble = 15f, Throw = 70f, Freeze = 0.03f, Topples = true, Drops = true, Point = enemy.BellyPoint,
                        Direction = (way + Vector3.up * 0.15f).normalized, Collider = met[i],
                    }
                );
                leapVelocity *= 0.7f;
                Jolt(new Vector3(5f, 0f, 4f), new Vector3(0f, -0.04f, -0.05f));
                MeleeSettings.PlayAt(MeleeSettings.Current.Thud, enemy.BellyPoint, 1f, 0.5f);
            }
        }

        // Zamanı yavaşlatır. Menü zamanı durdurup 1'e geri aldığında da doğru hız bir sonraki karede geri gelir.
        private void RunTime(bool isAlive)
        {
            bool isSlow = isAlive && stance == Stance.Leaping && slowFor < LongestSlow;
            float step = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float before = timeScale;
            timeScale = Mathf.MoveTowards(timeScale, isSlow ? SlowTime : 1f, step / (isSlow ? 0.12f : 0.35f));
            Slowness = SlowTime < 1f ? (1f - timeScale) / (1f - SlowTime) : 0f;
            if (melee != null)
                melee.Muffle = Slowness;
            if (timeScale >= 1f && before >= 1f)
                return;
            Time.timeScale = timeScale;
            Time.fixedDeltaTime = normalStep * timeScale;
        }

        #endregion

        #region Eğilme

        private void Crouch()
        {
            bool wants =
                (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                && IsHandFree
                && (stance == Stance.Standing || stance == Stance.Rising);
            // Üstünde yer yoksa tuş bırakılsa da kalkmaz
            if (!wants && crouch > 0f && stance != Stance.Leaping || stance == Stance.Rising)
                wants |= Headroom() < StandingHeight - 0.03f;
            crouch = Mathf.MoveTowards(crouch, wants ? 1f : 0f, Time.deltaTime / CrouchTime);

            player.StancePace =
                stance == Stance.Leaping || stance == Stance.Lying ? 0f
                : stance == Stance.Rising ? 0.35f
                : Mathf.Lerp(1f, CrouchPace, crouch);
        }

        // Ayaktan tavana kadar boş yükseklik, en çok ayaktaki boy
        private float Headroom()
        {
            const float radius = 0.24f;
            const float start = 0.3f;
            Vector3 from = transform.position + Vector3.up * start;
            float reach = StandingHeight - start - radius;
            return Physics.SphereCast(from, radius, Vector3.up, out RaycastHit hit, reach, player.GroundLayers, QueryTriggerInteraction.Ignore)
                ? start + radius + hit.distance
                : StandingHeight;
        }

        // Çarpışma ve düşmanın gördüğü boy duruşa uyar; ayaklar yerinde kalır
        private void Fit()
        {
            float height = Mathf.Lerp(Mathf.Lerp(StandingHeight, CrouchHeight, Smooth(crouch)), LyingHeight, Smooth(prone));
            if (Mathf.Abs(body.height - height) < 0.001f)
                return;
            body.height = height;
            body.center = new Vector3(0f, height * 0.5f, 0f);
        }

        #endregion

        #region Uzanma

        private void Lean()
        {
            bool isAiming =
                shooting.isAiming && !shooting.isReloading && !guns.IsUnarmed && !guns.IsThrowing
                && player.Grounded && !player.isRunning && stance == Stance.Standing && IsHandFree;
            Vector2 target = isAiming ? FindLean() : Vector2.zero;
            isLeaning = target != Vector2.zero;
            lean = Vector2.SmoothDamp(lean, target, ref leanSpeed, isLeaning ? 0.11f : 0.09f);
            if (!isLeaning && lean.sqrMagnitude < 0.00001f)
                lean = leanSpeed = Vector2.zero;

            bool isOut = lean.magnitude > 0.12f;
            if (isOut)
                head.transform.localPosition = new Vector3(0f, eyeHeight, 0f) + EyeShift;
            if (head.enabled != isOut)
            {
                head.enabled = isOut;
                // Kapanıp açılan çarpışma eski ayarını unutur
                if (isOut)
                    Physics.IgnoreCollision(body, head);
            }
        }

        // Duvarın arkasındaki göz nereye çıkarsa hedefi görür? Hep uzanmamış gözden hesaplanır ki sonuç titremesin.
        private Vector2 FindLean()
        {
            Vector3 eye = transform.TransformPoint(new Vector3(0f, eyeHeight - CrouchDrop * Smooth(crouch), 0.1f));
            Vector3 look = view.LookDirection;
            float limit = LeanWallDistance * (isLeaning ? 1.25f : 1f);
            if (!Physics.SphereCast(eye, 0.05f, look, out RaycastHit wall, limit, EnemyCover.SolidMask, QueryTriggerInteraction.Ignore))
                return Vector2.zero;
            // Yere ya da tavana bakıyor
            if (Mathf.Abs(wall.normal.y) > 0.6f)
                return Vector2.zero;

            float open = wall.distance + LeanGain;
            Vector2 best = Vector2.zero;
            float cost = float.PositiveInfinity;
            // Uzandığı yan küçük farkla öteki yana değişmesin
            Try(eye, look, open, Vector2.right, LeanReach, lean.x > 0.05f ? 0.7f : 1f, ref best, ref cost);
            Try(eye, look, open, Vector2.left, LeanReach, lean.x < -0.05f ? 0.7f : 1f, ref best, ref cost);
            float up = CrouchDrop * Smooth(crouch);
            if (up > 0.2f)
                Try(eye, look, open, Vector2.up, up, lean.y > 0.05f ? 0.6f : 0.85f, ref best, ref cost);
            return best;
        }

        private void Try(Vector3 eye, Vector3 look, float open, Vector2 way, float reach, float weight, ref Vector2 best, ref float cost)
        {
            const float step = 0.07f;
            Vector3 direction = transform.TransformDirection(way);
            float free = reach;
            if (Physics.SphereCast(eye, HeadRadius, direction, out RaycastHit side, reach + 0.04f, EnemyCover.SolidMask, QueryTriggerInteraction.Ignore))
                free = side.distance - 0.04f;
            for (float distance = step * 2f; distance <= free && distance * weight < cost; distance += step)
            {
                if (Physics.SphereCast(eye + direction * distance, 0.06f, look, out _, open, EnemyCover.SolidMask, QueryTriggerInteraction.Ignore))
                    continue;
                cost = distance * weight;
                best = way * Mathf.Min(distance + LeanMargin, free);
                return;
            }
        }

        #endregion

        private static Vector3 Flat(Vector3 vector)
        {
            vector.y = 0f;
            return vector;
        }
    }
}
