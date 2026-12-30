using DotGalacticos.Sound;
using DotGalacticos.Guns.Demo;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DotGalacticos.Melee
{
    // Oyuncunun yakın dövüşü. Eller boşken (4 tuşu): sol tık sol, sağ tık sağ direkt; basılı tutmak
    // kroşeyi kurar, tuttukça güçlenir, bırakınca savurur; yukarı tekerlek iter. V tekme, elde silah varken de çalışır.
    // Koşarken yumruk ve tekme sıçrayarak atılır.
    // Boşluk blok, Q yakalama, F infaz (PlayerMelee.Defence, .Grab, .Grabbed ve .Finish dosyaları).
    // FirstPersonView tarafından kendiliğinden eklenir. Vuruşun değip değmediğine, ekranda görünen yumruğun
    // geçtiği yola bakarak karar verir; yumruk nereye değiyorsa hasar oraya gider.
    [DisallowMultipleComponent]
    public partial class PlayerMelee : MonoBehaviour
    {
        private const int BoneMask = 1 << 10;
        private const float FistRadius = 0.05f;

        // Yumruk yüzeye bu kadar gömülür; et ezilmiş görünür
        private const float Press = 0.015f;
        private const float SearchRadius = 2.4f;
        private const float SearchAngle = 38f;
        private const float MaxLungeSpeed = 7f;

        // Yumruğun yolu ıskalasa da hedef bu kadar yakındaysa değmiş sayılır (metre)
        private const float NearMiss = 0.12f;

        // Kalkmakta olana inen yumruk, yazıldığı yerden en çok bu kadar uzağa gider (metre)
        private const float LowPunch = 0.6f;

        // Tekerleğin durmadan dönmesi tek vuruştur; bu kadar susunca yenisi sayılır (saniye)
        private const float WheelPause = 0.14f;

        // Tuş bırakılınca direkt en az bu kadar sürede değer; daha hızlısı kopuk görünür (saniye)
        private const float ShortestStraight = 0.075f;

        // Sıçrayarak vuruşun hedef aradığı alan ve atıldığı en uzun mesafe (metre), en yüksek hızı (m/sn)
        private const float LeapSearch = 4.4f;
        private const float LeapAngle = 30f;
        private const float LeapReach = 3.4f;
        private const float LeapSpeed = 9f;

        // Koşu bu kadar önce kesildiyse vuruş yine sıçrayarak çıkar (saniye)
        private const float RunMemory = 0.2f;

        // İtmenin yetiştiği mesafe (metre) ve yana açıklığı (derece); önündeki herkesi iter
        private const float ShoveReach = 1.45f;
        private const float ShoveAngle = 48f;

        // Kolun kroşe için geriye kurulması (saniye)
        private const float CoilTime = 0.11f;

        private struct Order
        {
            public StrikeKind Kind;
            public bool IsRight;
            public bool IsRightKey;

            // Koşarken basıldı: sıçrayarak vurur
            public bool IsLeap;

            // Tuşa basılan an ve bırakılana kadar geçen süre; basılıyken eksi
            public float PressedAt;
            public float Held;
        }

        private MeleeSettings settings;
        private FirstPersonView view;
        private MeleeArms arms;
        private MeleeLeg leg;
        private ShootController shooting;
        private ThirdPersonController body;
        private PlayerGunSelector guns;
        private PlayerHealth health;
        private Fighter fighter;
        private InputAction leftAction;
        private InputAction rightAction;

        private readonly Collider[] found = new Collider[64];

        private MeleeMove move;
        private bool isRight;
        private bool usesArms;
        private bool lastHandRight;
        private float lastHandTime = float.NegativeInfinity;
        private bool hasLanded;
        private int chain;
        private float chainUntil;
        private float slowdown = 1f;
        private float clock;
        private float freezeLeft;
        private bool hasWhooshed;

        private EnemyReactions target;
        // Bilekten yumruğun önüne uzaklık (metre)
        private float fistLength;
        private Vector3 lastFist;
        private bool hasLastFist;
        private Vector3 contactPoint;
        private Vector3 limbFromSurface;

        private bool isBuffered;
        private Order buffered;
        private Order current;
        private bool isCoiled;
        private float coilClock;
        private float charge;
        private float contactIn;
        private float wheelTime = float.NegativeInfinity;
        private float runTime = float.NegativeInfinity;
        private bool wasUnarmed;
        private float bufferedUntil;

        private float guardUntil;
        private float nextScan;
        private bool isEnemyNear;

        private void Start()
        {
            settings = MeleeSettings.Current;
            view = GetComponent<FirstPersonView>();
            body = GetComponent<ThirdPersonController>();
            guns = GetComponent<PlayerGunSelector>();
            health = GetComponent<PlayerHealth>();
            if (settings == null || view == null)
            {
                Debug.LogError("Resources/Melee/MeleeSettings bulunamadı, yakın dövüş kapalı.");
                enabled = false;
                return;
            }
            arms = view.Melee;
            leg = view.Kick;
            flinch = view.Flinch;
            hurtScreen = HurtScreen.Create();
            shooting = GetComponent<ShootController>();
            fighter = gameObject.AddComponent<Fighter>();
            fistLength = Vector3.Distance(view.FistPoint(true), view.WristPoint(true));

            PlayerInput input = GetComponent<PlayerInput>();
            leftAction = input.actions["Shoot"];
            rightAction = input.actions["Aim"];

            view.LimbsPlaced += OnLimbsPlaced;
            gameObject.AddComponent<HandContact>().Initialize(view, this);
            health.OnDeath += OnDeath;
        }

        private void OnDestroy()
        {
            if (view != null)
                view.LimbsPlaced -= OnLimbsPlaced;
            if (health != null)
                health.OnDeath -= OnDeath;
            ClearPain();
        }

        private void OnDeath(Vector3 position)
        {
            Cancel();
            if (hud != null)
                Destroy(hud.gameObject);
            ClearPain();
            enabled = false;
        }

        private void Update()
        {
            if (LoadingScreen.IsVisible || Time.timeScale == 0f)
                return;

            // Silah çekilince ya da kaldırılınca yarıda kalan vuruş biter
            bool isUnarmed = guns.IsUnarmed;
            if (isUnarmed != wasUnarmed)
            {
                wasUnarmed = isUnarmed;
                Cancel();
            }

            if (isBound && fighter.State == FighterState.Ready)
                fighter.State = FighterState.Bound;
            if (fighter.State != FighterState.Finishing)
            {
                ReadDefence(isUnarmed);
                ReadKeys(isUnarmed);
            }
            if (held != null)
                TendHold();
            GlowPlaces();
            switch (fighter.State)
            {
                case FighterState.Windup:
                    WindUp();
                    break;
                case FighterState.Strike:
                    Strike();
                    break;
                case FighterState.Contact:
                    HoldContact();
                    break;
                case FighterState.Recovery:
                    Recover();
                    break;
                case FighterState.Blocking:
                    Block();
                    break;
                case FighterState.Grabbed:
                    TendGrabbed();
                    break;
                case FighterState.Staggered:
                    if (Time.time >= staggeredUntil)
                        fighter.State = FighterState.Ready;
                    break;
            }
            if (isBuffered && CanStrike(buffered))
                Begin(buffered);

            if (isUnarmed && Time.time >= nextScan)
            {
                nextScan = Time.time + 0.25f;
                isEnemyNear = FindTarget(settings.GuardRange, 70f) != null;
                // Bakış bir an kayınca eller inip hemen yeniden kalkmasın
                if (isEnemyNear)
                    guardUntil = Mathf.Max(guardUntil, Time.time + 1.2f);
            }
            TendGunHand();
            TendFloor();
            TendBody(isUnarmed);
            TendPain(Time.deltaTime);
            arms.Tick(
                Time.deltaTime,
                (isUnarmed || IsGunHeld) && !isBound && (isEnemyNear || IsEnraged || held != null || IsBlocking || fighter.State == FighterState.Staggered || fighter.State == FighterState.Grabbed
                    || Time.time < guardUntil)
            );
            TendHud(isUnarmed);
        }

        private void Cancel()
        {
            StopRoutine();
            grabber = null;
            pinner = null;
            flung = Vector3.zero;
            fighter.State = FighterState.Ready;
            body.Lunge = Vector3.zero;
            isBuffered = false;
            target = null;
            arms.Clear();
            leg.Clear();
        }

        private void ReadKeys(bool isUnarmed)
        {
            // Tekerlek her durumda dinlenir ki uzun bir çevirme ortasından itme başlatmasın
            bool isWheelFlicked = false;
            if (Input.mouseScrollDelta.y != 0f)
            {
                isWheelFlicked = Input.mouseScrollDelta.y > 0f && Time.time - wheelTime > WheelPause;
                wheelTime = Time.time;
            }
            if (body.isRunning && body.Grounded)
                runTime = Time.time;
            bool isRunning = held == null && Time.time - runTime < RunMemory;

            ReadGrabKeys(isUnarmed);
            if (Input.GetKeyDown(KeyCode.V) && !view.Moves.IsDown && (isUnarmed || !shooting.isReloading))
                Buffer(StrikeKind.Kick, true, true, isRunning);
            if (!isUnarmed)
                ReadGunKeys();
            // Boşluk basılıyken fare tuşları vuruş değil, bloğun yanını seçer
            if (isUnarmed && !Input.GetKey(KeyCode.Space))
            {
                bool left = leftAction.WasPressedThisFrame();
                bool right = rightAction.WasPressedThisFrame();
                // İkisine aynı anda basılırsa sıradaki el vurur
                // Sol el yakadayken iki tuş da sağ yumruktur
                if (left || right)
                    Buffer(StrikeKind.Straight, held != null || (left && right ? !lastHandRight : right), right, isRunning);
            }
            // Bloktan çıkmadan da itilebilir
            if ((isUnarmed || held != null) && isWheelFlicked)
                Buffer(StrikeKind.Shove, true);

            // Bekleyen vuruşun tuşu hâlâ basılıysa unutulmaz; sırası gelince kroşe olarak kurulur
            if (isBuffered && buffered.Held < 0f)
            {
                bufferedUntil = Time.time + settings.InputBuffer;
                if (!IsKeyDown(buffered))
                    buffered.Held = Time.time - buffered.PressedAt;
            }
            if (isBuffered && Time.time > bufferedUntil)
                isBuffered = false;
        }

        private void Buffer(StrikeKind kind, bool right, bool rightKey = true, bool leap = false)
        {
            isBuffered = true;
            buffered = new Order
            {
                Kind = kind,
                IsRight = right,
                IsRightKey = rightKey,
                IsLeap = leap,
                PressedAt = Time.time,
                // Sıçrayan yumruk kurulmaz, basıldığı an çıkar
                Held = kind == StrikeKind.Straight && !leap ? -1f : 0f,
            };
            bufferedUntil = Time.time + settings.InputBuffer;
        }

        private bool IsKeyDown(Order order) => (order.IsRightKey ? rightAction : leftAction).IsPressed();

        // Aynı kol ya da bacak üst üste mi vuruyor?
        private bool IsSameLimb(Order order)
        {
            if (move == null || order.Kind == StrikeKind.Shove || move.IsTwoHanded)
                return move != null && order.Kind == StrikeKind.Shove && move.IsTwoHanded;
            bool isKick = order.Kind == StrikeKind.Kick;
            return isKick == move.IsKick && (isKick || order.IsRight == isRight);
        }

        private bool CanStrike(Order order)
        {
            if (fighter.State == FighterState.Ready)
                return true;
            // Bloktan tekme atılabilir ve itilebilir
            if (fighter.State == FighterState.Blocking)
                return order.Kind == StrikeKind.Kick || order.Kind == StrikeKind.Shove;
            // Kroşe kurulurken itme ya da tekme araya girebilir
            if (fighter.State == FighterState.Windup)
                return order.Kind != StrikeKind.Straight;
            // Öteki kol, ilki daha geri dönerken çıkar; aynı kol önce yerine gelmek zorunda
            return fighter.State == FighterState.Recovery
                && clock >= (IsSameLimb(order) ? 0.85f : move.ChainAt);
        }

        private void Begin(Order order)
        {
            // Sırasını beklerken bırakılan uzun basış da kroşedir
            if (order.Kind == StrikeKind.Straight && order.Held >= settings.HookHold)
            {
                order.Kind = StrikeKind.Hook;
                charge = ChargeFrom(order.Held);
            }
            else
                charge = 0f;
            current = order;
            isCoiled = false;
            EnemyReactions seen =
                held != null ? held
                : order.IsLeap ? FindTarget(LeapSearch, LeapAngle)
                : null;
            // Koşarken dibindeki düşmana sıçranmaz, olduğu yerden vurulur
            bool isLeap = order.IsLeap && held == null
                && (seen == null || Vector3.Distance(seen.transform.position, transform.position) > 1.15f)
                // Önünde yatan varken üstünden atlanmaz
                && (seen != null || FindFallen(FallenRange, LyingAngle, true) == null);
            if (seen == null && !isLeap || seen != null && !isLeap && held == null)
                seen = ChooseTarget(SearchRadius * RageReach);
            bool isFallen = seen != null && seen.IsDown;
            // Düz bakarken yerdekine yumruk inmez, ayak iner
            if (isFallen && held == null && order.Kind != StrikeKind.Kick && order.Kind != StrikeKind.Shove && LookPitch < PunchDownPitch)
            {
                order.Kind = StrikeKind.Kick;
                order.IsRight = true;
                order.Held = 0f;
                charge = 0f;
                current = order;
            }
            MeleeMove next =
                isLeap ? order.Kind == StrikeKind.Kick ? settings.LeapKick : settings.LeapPunch
                : order.Kind != StrikeKind.Kick ? settings.Get(order.Kind, order.IsRight)
                : held != null ? settings.Knee
                : isFallen || seen != null && seen.IsLow && seen.ChestPoint.y - transform.position.y < 0.5f ? settings.Stomp
                : settings.Kick;
            // Seri: isabet eden vuruşun ardından başka bir kol ya da bacak gelirse vuruşlar gittikçe hızlanır
            bool isInChain = fighter.State == FighterState.Recovery || Time.time < chainUntil;
            bool isSameLimb = isInChain && IsSameLimb(order);
            chain = isInChain && hasLanded && !isSameLimb ? Mathf.Min(chain + 1, 3) : 0;
            slowdown =
                !isSameLimb ? 1f - settings.ChainSpeedup * chain
                : next == move ? settings.SameHandSlowdown
                : settings.SameHandOtherMove;

            isBuffered = false;
            hasLanded = false;
            isRight = order.IsRight;
            move = next;
            if (!move.IsKick && !move.IsTwoHanded)
            {
                lastHandRight = isRight;
                lastHandTime = Time.time;
            }
            clock = 0f;
            hasLastFist = false;
            hasWhooshed = false;
            guardUntil = Time.time + settings.GuardTime;
            contactIn = move.ContactTime * slowdown / RageTempo;
            fighter.State = order.Held < 0f ? FighterState.Windup : FighterState.Strike;
            target = seen;
            PickLowPart();
            if (IsPunchingLow)
                contactIn = Mathf.Max(contactIn, LeastContact);

            usesArms = guns.IsUnarmed || IsGunHeld;
            if (usesArms)
                arms.Begin(move, isRight);
            if (move.IsKick)
                leg.Begin(move);
            if (isLeap)
            {
                body.Hop(move.Leap);
                Play(settings.Whoosh, 0.5f, 0.75f);
            }
            // Tuşa basıldığı an omuzla birlikte bakış da kıpırdar, vuruş gecikmiş hissettirmez
            arms.CameraLean = Vector3.zero;
            arms.CameraReturn = move.CameraReturn;
            arms.PushCamera(Mirror(move.CameraStart) * settings.Camera);
            if (fighter.State == FighterState.Windup)
            {
                WindUp();
                return;
            }
            WarnTarget();
            Strike();
        }

        // Düşman vuruşun geldiğini görür; bloklayıp bloklamamak onun bileceği iş
        private void WarnTarget()
        {
            if (target != null && target.Melee != null)
                target.Melee.SeeStrike(current.Kind, isRight, contactIn);
        }

        private float ChargeFrom(float held)
        {
            return Mathf.Clamp01((held - settings.HookHold) / Mathf.Max(0.05f, settings.ChargeTime));
        }

        private bool IsLeaping => fighter.State == FighterState.Strike && move != null && move.Leap > 0f;

        // Tuş basılı. Kısa basış direkttir; eşiği geçince kol kroşe için geriye kurulur ve bırakılana kadar dolar.
        private void WindUp()
        {
            float pressed = Time.time - current.PressedAt;
            bool isReleased = !IsKeyDown(current);
            guardUntil = Time.time + settings.GuardTime;
            if (!isCoiled && pressed < settings.HookHold)
            {
                contactIn -= Time.deltaTime;
                clock = Mathf.Min(move.WindupShare, clock + Time.deltaTime * RageTempo / (move.ContactTime * slowdown));
                arms.Drive(clock);
                if (!isReleased)
                    return;
                contactIn = Mathf.Max(contactIn, LeastContact);
                fighter.State = FighterState.Strike;
                WarnTarget();
                return;
            }

            if (!isCoiled)
            {
                isCoiled = true;
                coilClock = 0f;
                move = settings.Hook;
                // Aynı elle direkt atmak yavaşlatır ama kroşe zaten kurulurken beklemiştir
                slowdown = Mathf.Min(slowdown, 1f);
                arms.Begin(move, isRight);
                arms.CameraReturn = move.CameraReturn;
            }
            coilClock = Mathf.Min(1f, coilClock + Time.deltaTime / CoilTime);
            charge = ChargeFrom(pressed);
            arms.Coil(coilClock, charge);
            arms.CameraLean = Mirror(move.CameraCoil) * ((0.35f + 0.65f * charge) * settings.Camera);
            if (!isReleased || coilClock < 1f)
                return;

            clock = move.WindupShare;
            contactIn = move.ContactTime * (1f - move.WindupShare) * slowdown / RageTempo;
            target = held != null ? held : ChooseTarget(SearchRadius * RageReach);
            PickLowPart();
            if (IsPunchingLow)
                contactIn = Mathf.Max(contactIn, LeastContact);
            arms.CameraLean = Vector3.zero;
            fighter.State = FighterState.Strike;
            current.Kind = StrikeKind.Hook;
            WarnTarget();
        }

        // Doluluğun kattığı güç; 1 dolmamış vuruş
        private float Power => (1f + move.ChargePower * charge) * RagePower;

        // Sağ ele göre yazılmış açıyı vuran ele çevirir
        private Vector3 Mirror(Vector3 angles)
        {
            float side = isRight ? 1f : -1f;
            return new Vector3(angles.x, angles.y * side, angles.z * side);
        }

        #region Vuruş

        private void Strike()
        {
            clock = Mathf.Min(1f, clock + (1f - clock) * Time.deltaTime / Mathf.Max(contactIn, 0.0001f));
            contactIn = Mathf.Max(0f, contactIn - Time.deltaTime);
            if (contactIn <= 0f)
                clock = 1f;
            Chase(contactIn);
            if (usesArms)
                arms.Drive(clock);
            if (move.IsKick)
                leg.Drive(clock);

            if (!hasWhooshed && clock > move.WindupShare)
            {
                hasWhooshed = true;
                float swing = move.Weight * Power;
                Play(settings.Whoosh, Mathf.Min(1f, 0.35f + 0.2f * swing), Mathf.Max(0.7f, 1.05f - 0.12f * swing));
            }
        }

        // Hedefe doğru atılır, bakışı ve yumruğu ona çeker
        private void Chase(float timeLeft)
        {
            Vector3 forward = transform.forward;
            if (target == null || target.IsLifeless)
            {
                body.Lunge = forward * (IsLeaping ? 6.2f : 0.12f / move.ContactTime);
                return;
            }

            // Vuruş yoldayken yere düştü
            if (target.IsLow && lowPart == null)
                PickLowPart();
            bool isLow = IsLowStrike;

            Vector3 eye = view.EyePosition;
            Vector3 aim = isLow ? lowPart.ClosestPoint(eye) : AimAt(target, eye);
            Vector3 surface = aim;
            Vector3 toAim = aim - eye;
            Vector3 way = move.Direction.normalized;
            way.x *= isRight ? 1f : -1f;
            way = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * way;
            // Kroşe yandan, aparkat alttan gelir; değeceği yer gözün gördüğü yüz değildir
            bool isFromAside = move.Direction.normalized.z < 0.8f;
            if (
                !isLow
                && isFromAside
                && Physics.Raycast(
                    aim - way * 0.24f,
                    way,
                    out RaycastHit side,
                    0.3f,
                    BoneMask,
                    QueryTriggerInteraction.Ignore
                )
                && side.collider.GetComponentInParent<EnemyReactions>() == target
            )
                surface = side.point;
            else if (
                !isLow
                && Physics.Raycast(
                    eye,
                    toAim,
                    out RaycastHit hit,
                    toAim.magnitude + 0.2f,
                    BoneMask,
                    QueryTriggerInteraction.Ignore
                )
            )
                surface = hit.point;

            Vector3 toSurface = surface - eye;
            toSurface.y = 0f;
            float gap = Mathf.Min(toSurface.magnitude - move.Reach, IsLeaping ? LeapReach : settings.Lunge * RageReach);
            body.Lunge = gap > 0f
                ? toSurface.normalized * Mathf.Min(gap / Mathf.Max(timeLeft, 0.03f), IsLeaping ? LeapSpeed : MaxLungeSpeed * RageReach)
                : Vector3.zero;
            if (isLow)
                body.Lunge = LowLunge(surface, timeLeft);

            // Bakış yalnız yana döner. Aşağı yukarı bakış hep oyuncunundur: her vuruşta göğse doğru çekilirse
            // seri boyunca baş kendi kendine eğilir.
            Quaternion look = Quaternion.LookRotation(toAim);
            Vector3 now = view.EyeAngles;
            float ease = 1f - Mathf.Exp(-9f * settings.Pull * Time.deltaTime);
            // Ayağının dibindekinin yönü olmaz
            if (!isLow || new Vector2(toAim.x, toAim.z).magnitude > 0.3f)
                body.Turn(Mathf.DeltaAngle(now.y, look.eulerAngles.y) * ease, 0f);

            if (move.IsKick)
            {
                // Bacak daha açılmadan taban başka yere bakar; tabanın bileğe uzaklığı temas duruşundan alınır
                KickPose kick = move.KickOut;
                Vector3 ankle = view.ToKickSpace(surface) - view.SoleFromAnkle(kick);
                Vector3 shift = ankle - kick.Ankle;
                if (move.IsKnee)
                {
                    leg.AimOffset = Vector3.zero;
                    return;
                }
                if (move == settings.Stomp)
                {
                    shift.x = Mathf.Clamp(shift.x, -0.25f, 0.2f);
                    shift.y = Mathf.Clamp(shift.y, -0.15f, 0.3f);
                    shift.z = Mathf.Clamp(shift.z, -0.3f, 0.2f);
                    leg.AimOffset = shift;
                    return;
                }
                shift.x = Mathf.Clamp(shift.x, -0.2f, 0.2f);
                // Kalkmaya çalışanın kafası bel hizasındadır, tekme oraya iner
                shift.y = Mathf.Clamp(shift.y, target.IsLow ? -0.75f : -0.35f, 0.12f);
                shift.z = Mathf.Clamp(shift.z, -0.35f, 0.05f);
                leg.AimOffset = shift;
                return;
            }

            if (move.IsTwoHanded)
            {
                // İki avuç göğse gider; eller arasındaki açıklık korunur
                Vector3 toChest = view.ToCamera(surface) - move.Contact.Wrist;
                arms.AimOffset = new Vector3(0f, Mathf.Clamp(toChest.y + 0.06f, -0.12f, 0.12f), Mathf.Clamp(toChest.z - 0.04f, -0.16f, 0.05f));
                return;
            }

            // Yumruk gerçekten görünen noktaya gider
            Vector3 wrist = view.ToCamera(surface);
            wrist.x *= isRight ? 1f : -1f;
            wrist -= move.Contact.Fingers.normalized * fistLength;
            Vector3 offset = wrist - move.Contact.Wrist;
            offset.z = Mathf.Clamp(offset.z, isLow ? -0.35f : -0.2f, isLow ? 0.12f : 0.05f);
            // Alçaktakine kol aşağı uzanır, bakış eğilmez
            arms.AimOffset = isLow
                ? Vector3.ClampMagnitude(offset, LowPunch)
                : Vector3.ClampMagnitude(offset, 0.28f) * Mathf.Lerp(0.3f, 1f, settings.Pull);
        }

        // Bakılan yere en yakın hedef: kafa, göğüs ya da karın. Tekme kafaya çıkmaz.
        private Vector3 AimAt(EnemyReactions enemy, Vector3 eye)
        {
            Vector3 forward = Quaternion.Euler(view.EyeAngles) * Vector3.forward;
            if (move.IsTwoHanded)
                return enemy.ChestPoint;
            Vector3 best = enemy.ChestPoint;
            float bestAngle = float.MaxValue;
            for (int i = move.IsKick ? 1 : 0; i < 3; i++)
            {
                Vector3 point = i == 0 ? enemy.HeadPoint : i == 1 ? enemy.ChestPoint : enemy.BellyPoint;
                float angle = Vector3.Angle(forward, point - eye);
                if (angle >= bestAngle)
                    continue;
                bestAngle = angle;
                best = point;
            }
            return best;
        }

        // Kalabalıkta seri sürerken önceki hedef bu kadar kayrılır (derece); yoksa vuruşlar yan yana duranlar arasında zıplar
        private const float KeepTarget = 16f;

        // Yürünen yöndeki düşman bu kadar öne geçer (derece)
        private const float MoveTarget = 18f;

        private EnemyReactions FindTarget(float radius, float maxAngle)
        {
            Vector3 walking = body.MoveDirection;
            bool isInSeries = Time.time < chainUntil || fighter.State != FighterState.Ready;
            Vector3 eye = view.EyePosition;
            Vector3 forward = Quaternion.Euler(view.EyeAngles) * Vector3.forward;
            EnemyReactions best = null;
            EnemyReactions last = null;
            float bestScore = float.MaxValue;
            int count = Physics.OverlapSphereNonAlloc(
                transform.position + Vector3.up,
                radius,
                found,
                BoneMask,
                QueryTriggerInteraction.Ignore
            );
            for (int i = 0; i < count; i++)
            {
                EnemyReactions enemy = found[i].GetComponentInParent<EnemyReactions>();
                if (enemy == null || enemy == last || !enemy.IsStanding)
                    continue;
                last = enemy;
                Vector3 chest = enemy.ChestPoint;
                float angle = Mathf.Min(
                    Vector3.Angle(forward, chest - eye),
                    Vector3.Angle(forward, enemy.HeadPoint - eye)
                );
                // Kalkmakta olan alçaktadır; düz bakarken de hedef sayılsın diye aşağıda kalması daha az tutulur
                if (enemy.IsLow)
                {
                    Vector3 level = chest - eye;
                    level.y = 0f;
                    angle = Mathf.Min(angle, Vector3.Angle(new Vector3(forward.x, 0f, forward.z), level) + 12f);
                }
                if (
                    angle > maxAngle
                    || Physics.Linecast(eye, chest, body.GroundLayers, QueryTriggerInteraction.Ignore)
                )
                    continue;
                float score = angle + Vector3.Distance(eye, chest) * 12f;
                if (isInSeries && enemy == target)
                    score -= KeepTarget;
                // Tuşla bir düşmana doğru yürümek hedefi ona çevirir
                Vector3 toEnemy = enemy.transform.position - transform.position;
                toEnemy.y = 0f;
                if (walking != Vector3.zero)
                    score -= MoveTarget * Mathf.Clamp01(Vector3.Dot(walking, toEnemy.normalized));
                if (score >= bestScore)
                    continue;
                bestScore = score;
                best = enemy;
            }
            return best;
        }

        #endregion

        #region Temas

        // Vuran yüzey: yumruğun önü ya da ayak tabanı
        private Vector3 StrikePoint => move.IsKick ? view.SolePoint : view.FistPoint(isRight);
        private Vector3 StrikeDirection => move.IsKick ? view.SoleDirection : view.FistDirection(isRight);

        // Eller ve bacaklar ekrana konduktan sonra: yumruğun bu karede geçtiği yolda bir şey var mı?
        private void OnLimbsPlaced()
        {
            if (!enabled || fighter.State != FighterState.Strike)
                return;

            // Diz, tutulan düşmandan başkasına değemez
            if (move.IsKnee)
            {
                if (clock < 1f)
                    return;
                Collider belly = held != null ? held.BellyCollider : null;
                if (belly != null)
                    Land(belly, held.BellyPoint + held.Forward * 0.1f);
                else
                    Miss();
                return;
            }

            if (move.IsTwoHanded)
            {
                if (clock >= 1f)
                    ShoveAll();
                return;
            }

            Vector3 fist = StrikePoint;
            Vector3 center = fist - StrikeDirection * FistRadius;
            if (!hasLastFist)
            {
                hasLastFist = true;
                lastFist = center;
            }

            // Hazırlıkta el geriye gider, orada bir şeye değmesi vuruş sayılmaz
            if (clock > Mathf.Max(move.WindupShare, move.HitFrom))
            {
                Vector3 path = center - lastFist;
                float length = path.magnitude;
                if (length > 0.0001f)
                {
                    Vector3 direction = path / length;
                    // Küre başladığı yerde bir şeyin içindeyse sayılmaz, o yüzden biraz geriden başlar
                    Vector3 start = lastFist - direction * 0.08f;
                    bool hitsBody = Physics.SphereCast(
                        start, FistRadius, direction, out RaycastHit bodyHit, length + 0.08f, BoneMask,
                        QueryTriggerInteraction.Ignore);
                    bool hitsWall = Physics.SphereCast(
                        start, FistRadius, direction, out RaycastHit wallHit, length + 0.08f, body.GroundLayers,
                        QueryTriggerInteraction.Ignore);
                    if (hitsBody && (!hitsWall || bodyHit.distance <= wallHit.distance))
                    {
                        Land(bodyHit.collider, bodyHit.point);
                        return;
                    }
                    // Yatana inen yumruğu zemin durdurmaz
                    if (hitsWall && !(IsLowStrike && wallHit.normal.y > 0.5f))
                    {
                        Land(null, wallHit.point);
                        return;
                    }
                }
            }
            lastFist = center;

            if (clock < 1f)
                return;
            if (IsLowStrike && !target.IsLifeless)
            {
                // Parça baştan seçildi; kol birkaç santim kısa kalsa da vuruş boşa gitmez
                Vector3 touch = lowPart.ClosestPoint(fist);
                if (Vector3.Distance(touch, fist) < LowContact)
                    Land(lowPart, touch);
                else
                    Miss();
                return;
            }
            // Yakası elde olanın kaçacak yeri yok: kabza kafasına iner
            if (IsGunHeld && held != null && held.HeadCollider is Collider skull && skull != null)
            {
                Land(skull, skull.ClosestPoint(fist));
                return;
            }
            if (target != null && (target.IsStanding || target.IsDown) && FindNearest(fist, out Collider near, out Vector3 point))
                Land(near, point);
            else
                Miss();
        }

        private bool FindNearest(Vector3 fist, out Collider nearest, out Vector3 point)
        {
            nearest = null;
            point = fist;
            float best = NearMiss;
            int count = Physics.OverlapSphereNonAlloc(
                fist, NearMiss, found, BoneMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (found[i].GetComponentInParent<EnemyReactions>() != target)
                    continue;
                Vector3 closest = found[i].ClosestPoint(fist);
                float distance = Vector3.Distance(closest, fist);
                if (distance >= best)
                    continue;
                best = distance;
                nearest = found[i];
                point = closest;
            }
            return nearest != null;
        }

        private void Land(Collider struck, Vector3 point)
        {
            EnemyReactions enemy = struck != null ? struck.GetComponentInParent<EnemyReactions>() : null;
            fighter.State = FighterState.Contact;
            body.Lunge = Vector3.zero;
            guardUntil = Time.time + settings.GuardTime;

            contactPoint = point + StrikeDirection * Press;
            limbFromSurface = move.IsKick
                ? view.ToKickSpace(view.AnklePoint) - view.ToKickSpace(view.SolePoint)
                : view.ToCamera(view.WristPoint(isRight)) - view.ToCamera(view.FistPoint(isRight));
            HoldLimb();
            if (move.IsKick)
                view.PlaceKick();
            else
                view.PlaceHandsAgain();

            if (enemy == null)
            {
                // Duvar, kapı ya da eşya
                freezeLeft = 0.05f * settings.Freeze;
                arms.PushCamera(Mirror(move.CameraKick) * (0.5f * settings.Camera));
                Play(settings.Thud, 0.8f, 1f);
                return;
            }

            float power = Power;
            float weight = move.Weight * Mathf.Sqrt(power);
            freezeLeft = move.Freeze * Mathf.Sqrt(power) * settings.Freeze;
            arms.PushCamera(Mirror(move.CameraKick) * (Mathf.Sqrt(power) * settings.Camera));

            hasLanded = true;
            Vector3 way = move.Direction.normalized;
            way.x *= isRight ? 1f : -1f;
            // Tekme yere bakarken de ileri iter
            Vector3 look = move.IsKick ? new Vector3(0f, view.EyeAngles.y, 0f) : view.EyeAngles;
            BlowResult result = enemy.TakeBlow(
                new Blow
                {
                    Kind = current.Kind,
                    IsRight = isRight,
                    // Öfkeliyken kroşe ve tekme bloğu ezer
                    BreaksGuard = charge > 0.9f || move.Leap > 0f || IsEnraged && current.Kind != StrikeKind.Straight,
                    Drops = charge > 0.9f || IsEnraged && current.Kind == StrikeKind.Hook || move.IsKick && !move.IsKnee || move.Leap > 0f,
                    Topples = move.Leap > 0f,
                    Damage = Mathf.RoundToInt(move.Damage * power),
                    Balance = move.Balance * power,
                    Weight = weight,
                    Impulse = move.Impulse * power,
                    Knockback = move.Knockback * power,
                    Stumble = Mathf.Min(move.Stumble * power, 16f),
                    Throw = move.Throw * power,
                    Freeze = freezeLeft,
                    Point = point,
                    // Yerdekine yukarıdan iner
                    Direction = IsPunchingLow ? (point - view.EyePosition).normalized : Quaternion.Euler(look) * way,
                    Collider = struck,
                }
            );

            if (result == BlowResult.Blocked || result == BlowResult.Parried)
            {
                BounceOff(result);
                return;
            }
            bool isHead = result == BlowResult.Head;
            CountHit(enemy, isHead, weight);
            TellStrike(current.Kind);

            if (move.Leap > 0f)
                Play(settings.Thud, 1f, 0.42f);
            Play(settings.Flesh, Mathf.Min(1f, 0.75f + 0.25f * weight), Mathf.Max(0.75f, 1.06f - 0.12f * weight));
            Play(settings.Thud, Mathf.Min(1f, 0.45f + 0.35f * weight), Mathf.Max(0.6f, 0.85f - 0.1f * weight));
            if (isHead)
                Play(settings.Bone, Mathf.Min(1f, 0.45f * weight), Mathf.Max(0.75f, 1.1f - 0.15f * weight));
            // Ağır vuruşun altına iyice kalın bir tok ses daha biner
            if (weight > 1.4f)
                Play(settings.Thud, 0.9f, 0.48f);
        }

        // İki elle itme: hasarı yok denecek kadar az, işi yer açmak. Önünde kim varsa geri savrulur
        private void ShoveAll()
        {
            body.Lunge = Vector3.zero;
            guardUntil = Time.time + settings.GuardTime;
            // Yakasından tuttuğunu iterek bırakır
            EnemyReactions pushed = held;
            if (pushed != null)
                LoseHold(0f);

            Vector3 forward = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.forward;
            float power = RagePower;
            bool hasHit = false;
            shoved.Clear();
            int count = Physics.OverlapSphereNonAlloc(
                transform.position + Vector3.up, ShoveReach + 0.4f, found, BoneMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                EnemyReactions enemy = found[i].GetComponentInParent<EnemyReactions>();
                if (enemy != null && enemy.IsStanding && !shoved.Contains(enemy))
                    shoved.Add(enemy);
            }
            foreach (EnemyReactions enemy in shoved)
            {
                Vector3 way = enemy.transform.position - transform.position;
                way.y = 0f;
                if (enemy != pushed && (way.magnitude > ShoveReach || Vector3.Angle(forward, way) > ShoveAngle))
                    continue;
                Collider chest = enemy.ChestCollider;
                if (chest == null)
                    continue;
                hasHit = true;
                enemy.TakeBlow(
                    new Blow
                    {
                        Kind = StrikeKind.Shove,
                        BreaksGuard = true,
                        Damage = move.Damage,
                        Balance = move.Balance * power,
                        Weight = move.Weight,
                        Impulse = move.Impulse,
                        Knockback = move.Knockback * power,
                        Stumble = move.Stumble,
                        Throw = move.Throw,
                        Freeze = move.Freeze * settings.Freeze,
                        Point = enemy.ChestPoint - way.normalized * 0.12f,
                        Direction = (forward * 0.6f + way.normalized * 0.4f).normalized,
                        Collider = chest,
                    }
                );
            }
            if (!hasHit)
            {
                Miss();
                return;
            }
            fighter.State = FighterState.Contact;
            hasLanded = true;
            freezeLeft = move.Freeze * settings.Freeze;
            arms.PushCamera(move.CameraKick * settings.Camera);
            Play(settings.Thud, 1f, 0.62f);
            Play(settings.Flesh, 0.5f, 0.65f);
            AddRage(3f);
            Tell(MeleeDeed.Shove);
        }

        private readonly System.Collections.Generic.List<EnemyReactions> shoved =
            new System.Collections.Generic.List<EnemyReactions>();

        // Vuruş donmuşken kamera kıpırdasa da yumruk ya da ayak değdiği yerde kalır
        private void HoldLimb()
        {
            if (move.IsKnee || move.IsTwoHanded)
                return;
            if (move.IsKick)
            {
                leg.Hold(view.ToKickSpace(contactPoint) + limbFromSurface);
                return;
            }
            Vector3 wrist = view.ToCamera(contactPoint) + limbFromSurface;
            wrist.x *= isRight ? 1f : -1f;
            arms.Hold(wrist);
        }

        private void HoldContact()
        {
            freezeLeft -= Time.deltaTime;
            if (freezeLeft > 0f)
            {
                HoldLimb();
                return;
            }
            StartRecovery(isBounced ? settings.MissRecovery : 1f, hasLanded ? 1f : 0f);
            isBounced = false;
        }

        private void Miss()
        {
            body.Lunge = Vector3.zero;
            StartRecovery(settings.MissRecovery, 1.3f);
        }

        private void StartRecovery(float factor, float through)
        {
            fighter.State = FighterState.Recovery;
            slowdown = Mathf.Max(slowdown, factor);
            clock = 0f;
            if (usesArms)
                arms.BeginRecovery(through);
            if (move.IsKick)
                leg.BeginRecovery();
        }

        private void Recover()
        {
            clock = Mathf.Min(1f, clock + Time.deltaTime * RageTempo / (move.RecoveryTime * slowdown));
            if (usesArms)
                arms.Recover(clock);
            if (move.IsKick)
                leg.Recover(clock);
            if (clock < 1f)
                return;
            fighter.State = FighterState.Ready;
            chainUntil = Time.time + settings.ChainTime;
            leg.Clear();
            arms.EndStrike();
        }

        #endregion

        private void Play(AudioClip[] clips, float volume, float pitch)
        {
            CombatSounds.Melee(clips, transform.position, volume, pitch, true);
        }
    }
}
