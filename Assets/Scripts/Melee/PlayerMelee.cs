using DotGalacticos.Guns.Demo;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DotGalacticos.Melee
{
    // Oyuncunun yakın dövüşü. Eller boşken (4 tuşu): sol tık sol, sağ tık sağ direkt; C ile birlikte kroşe;
    // tekerlek aparkat. V tekme, elde silah varken de çalışır. FirstPersonView tarafından kendiliğinden eklenir. Vuruşun değip değmediğine, ekranda görünen yumruğun geçtiği yola bakarak
    // karar verir; yumruk nereye değiyorsa hasar oraya gider.
    [DisallowMultipleComponent]
    public class PlayerMelee : MonoBehaviour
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

        // Tekerleğin durmadan dönmesi tek vuruştur; bu kadar susunca yenisi sayılır (saniye)
        private const float WheelPause = 0.14f;

        // C tıklamadan hemen önce bırakılsa da kroşe çıkar (saniye)
        private const float HookGrace = 0.12f;

        private struct Order
        {
            public StrikeKind Kind;
            public bool IsRight;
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
        private AudioSource[] voices;
        private int nextVoice;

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
        private float hookKeyTime = float.NegativeInfinity;
        private float wheelTime = float.NegativeInfinity;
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
            shooting = GetComponent<ShootController>();
            fighter = gameObject.AddComponent<Fighter>();
            fistLength = Vector3.Distance(view.FistPoint(true), view.WristPoint(true));

            PlayerInput input = GetComponent<PlayerInput>();
            leftAction = input.actions["Shoot"];
            rightAction = input.actions["Aim"];

            voices = new AudioSource[6];
            for (int i = 0; i < voices.Length; i++)
            {
                voices[i] = gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0f;
            }

            view.LimbsPlaced += OnLimbsPlaced;
            health.OnDeath += OnDeath;
        }

        private void OnDestroy()
        {
            if (view != null)
                view.LimbsPlaced -= OnLimbsPlaced;
            if (health != null)
                health.OnDeath -= OnDeath;
        }

        private void OnDeath(Vector3 position)
        {
            Cancel();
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

            ReadKeys(isUnarmed);
            switch (fighter.State)
            {
                case FighterState.Strike:
                    Strike();
                    break;
                case FighterState.Contact:
                    HoldContact();
                    break;
                case FighterState.Recovery:
                    Recover();
                    break;
            }
            if (isBuffered && CanStrike(buffered))
                Begin(buffered);

            if (isUnarmed && Time.time >= nextScan)
            {
                nextScan = Time.time + 0.25f;
                isEnemyNear = FindTarget(settings.GuardRange, 70f) != null;
            }
            arms.Tick(Time.deltaTime, isUnarmed && (isEnemyNear || Time.time < guardUntil));
        }

        private void Cancel()
        {
            fighter.State = FighterState.Ready;
            body.Lunge = Vector3.zero;
            isBuffered = false;
            target = null;
            arms.Clear();
            leg.Clear();
        }

        private void ReadKeys(bool isUnarmed)
        {
            if (Input.GetKey(KeyCode.C))
                hookKeyTime = Time.time;

            // Tekerlek her durumda dinlenir ki uzun bir çevirme ortasından vuruş başlatmasın
            bool isWheelFlicked = false;
            if (Input.mouseScrollDelta.y != 0f)
            {
                isWheelFlicked = Time.time - wheelTime > WheelPause;
                wheelTime = Time.time;
            }

            if (Input.GetKeyDown(KeyCode.V) && (isUnarmed || !shooting.isReloading))
                Buffer(StrikeKind.Kick, true);
            if (isUnarmed)
            {
                bool left = leftAction.WasPressedThisFrame();
                bool right = rightAction.WasPressedThisFrame();
                // İkisine aynı anda basılırsa sıradaki el vurur
                if (left || right)
                    Buffer(
                        Time.time - hookKeyTime <= HookGrace ? StrikeKind.Hook : StrikeKind.Straight,
                        left && right ? !lastHandRight : right
                    );
                if (isWheelFlicked)
                    Buffer(StrikeKind.Uppercut, NextHand());
            }

            if (isBuffered && Time.time > bufferedUntil)
                isBuffered = false;
        }

        private void Buffer(StrikeKind kind, bool right)
        {
            isBuffered = true;
            buffered = new Order { Kind = kind, IsRight = right };
            bufferedUntil = Time.time + settings.InputBuffer;
        }

        // Aparkatın eli son vuranın tersidir; seri dışında sağ
        private bool NextHand()
        {
            return Time.time - lastHandTime > 1f || !lastHandRight;
        }

        // Aynı kol ya da bacak üst üste mi vuruyor?
        private bool IsSameLimb(Order order)
        {
            bool isKick = order.Kind == StrikeKind.Kick;
            return move != null && isKick == move.IsKick && (isKick || order.IsRight == isRight);
        }

        private bool CanStrike(Order order)
        {
            if (fighter.State == FighterState.Ready)
                return true;
            // Öteki kol, ilki daha geri dönerken çıkar; aynı kol önce yerine gelmek zorunda
            return fighter.State == FighterState.Recovery
                && clock >= (IsSameLimb(order) ? 0.85f : move.ChainAt);
        }

        private void Begin(Order order)
        {
            MeleeMove next = settings.Get(order.Kind, order.IsRight);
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
            if (!move.IsKick)
            {
                lastHandRight = isRight;
                lastHandTime = Time.time;
            }
            clock = 0f;
            hasLastFist = false;
            hasWhooshed = false;
            guardUntil = Time.time + settings.GuardTime;
            fighter.State = FighterState.Strike;
            target = FindTarget(Mathf.Max(SearchRadius, move.Reach + settings.Lunge + 0.7f), SearchAngle);

            usesArms = guns.IsUnarmed;
            if (usesArms)
                arms.Begin(move, isRight);
            if (move.IsKick)
                leg.Begin(move);
            // Tuşa basıldığı an omuzla birlikte bakış da kıpırdar, vuruş gecikmiş hissettirmez
            arms.PushCamera(Mirror(move.CameraStart) * settings.Camera);
            Strike();
        }

        // Sağ ele göre yazılmış açıyı vuran ele çevirir
        private Vector3 Mirror(Vector3 angles)
        {
            float side = isRight ? 1f : -1f;
            return new Vector3(angles.x, angles.y * side, angles.z * side);
        }

        #region Vuruş

        private void Strike()
        {
            float duration = move.ContactTime * slowdown / settings.Speed;
            clock = Mathf.Min(1f, clock + Time.deltaTime / duration);
            Chase((1f - clock) * duration);
            if (usesArms)
                arms.Drive(clock);
            if (move.IsKick)
                leg.Drive(clock);

            if (!hasWhooshed && clock > move.WindupShare)
            {
                hasWhooshed = true;
                Play(settings.Whoosh, 0.35f + 0.15f * move.Weight, 1.05f - 0.1f * move.Weight);
            }
        }

        // Hedefe doğru atılır, bakışı ve yumruğu ona çeker
        private void Chase(float timeLeft)
        {
            Vector3 forward = transform.forward;
            if (target == null || target.IsLifeless)
            {
                body.Lunge = forward * (0.12f / move.ContactTime);
                return;
            }

            Vector3 eye = view.EyePosition;
            Vector3 aim = AimAt(target, eye);
            Vector3 surface = aim;
            Vector3 toAim = aim - eye;
            Vector3 way = move.Direction.normalized;
            way.x *= isRight ? 1f : -1f;
            way = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * way;
            // Kroşe yandan, aparkat alttan gelir; değeceği yer gözün gördüğü yüz değildir
            bool isFromAside = move.Direction.normalized.z < 0.8f;
            if (
                isFromAside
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
                Physics.Raycast(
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
            float gap = Mathf.Min(toSurface.magnitude - move.Reach, settings.Lunge);
            body.Lunge = gap > 0f
                ? toSurface.normalized * Mathf.Min(gap / Mathf.Max(timeLeft, 0.03f), MaxLungeSpeed)
                : Vector3.zero;

            // Bakış hedefe doğru biraz döner
            Quaternion look = Quaternion.LookRotation(toAim);
            Vector3 now = view.EyeAngles;
            float ease = 1f - Mathf.Exp(-9f * settings.Pull * Time.deltaTime);
            body.Turn(
                Mathf.DeltaAngle(now.y, look.eulerAngles.y) * ease,
                Mathf.DeltaAngle(now.x, look.eulerAngles.x) * ease * 0.5f
            );

            if (move.IsKick)
            {
                // Bacak daha açılmadan taban başka yere bakar; tabanın bileğe uzaklığı temas duruşundan alınır
                KickPose kick = move.KickOut;
                Vector3 ankle = view.ToKickSpace(surface) - view.SoleFromAnkle(kick);
                Vector3 shift = ankle - kick.Ankle;
                shift.x = Mathf.Clamp(shift.x, -0.2f, 0.2f);
                shift.y = Mathf.Clamp(shift.y, -0.35f, 0.12f);
                shift.z = Mathf.Clamp(shift.z, -0.35f, 0.05f);
                leg.AimOffset = shift;
                return;
            }

            // Yumruk gerçekten görünen noktaya gider
            Vector3 wrist = view.ToCamera(surface);
            wrist.x *= isRight ? 1f : -1f;
            wrist -= move.Contact.Fingers.normalized * fistLength;
            Vector3 offset = wrist - move.Contact.Wrist;
            offset.z = Mathf.Clamp(offset.z, -0.2f, 0.05f);
            arms.AimOffset = Vector3.ClampMagnitude(offset, 0.28f) * Mathf.Lerp(0.3f, 1f, settings.Pull);
        }

        // Bakılan yere en yakın hedef: kafa, göğüs ya da karın. Tekme kafaya çıkmaz.
        private Vector3 AimAt(EnemyReactions enemy, Vector3 eye)
        {
            Vector3 forward = Quaternion.Euler(view.EyeAngles) * Vector3.forward;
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

        private EnemyReactions FindTarget(float radius, float maxAngle)
        {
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
                if (
                    angle > maxAngle
                    || Physics.Linecast(eye, chest, body.GroundLayers, QueryTriggerInteraction.Ignore)
                )
                    continue;
                float score = angle + Vector3.Distance(eye, chest) * 12f;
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
                    if (hitsWall)
                    {
                        Land(null, wallHit.point);
                        return;
                    }
                }
            }
            lastFist = center;

            if (clock < 1f)
                return;
            if (target != null && target.IsStanding && FindNearest(fist, out Collider near, out Vector3 point))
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

            freezeLeft = move.Freeze * settings.Freeze;
            arms.PushCamera(Mirror(move.CameraKick) * settings.Camera);

            hasLanded = true;
            Vector3 way = move.Direction.normalized;
            way.x *= isRight ? 1f : -1f;
            // Tekme yere bakarken de ileri iter
            Vector3 look = move.IsKick ? new Vector3(0f, view.EyeAngles.y, 0f) : view.EyeAngles;
            bool isHead = enemy.TakeBlow(
                new Blow
                {
                    Damage = move.Damage,
                    Balance = move.Balance,
                    Weight = move.Weight,
                    Impulse = move.Impulse,
                    Knockback = move.Knockback,
                    Freeze = freezeLeft,
                    Point = point,
                    Direction = Quaternion.Euler(look) * way,
                    IsShove = move.IsKick,
                    Collider = struck,
                }
            );

            Play(settings.Flesh, 0.75f + 0.25f * move.Weight, 1.06f - 0.12f * move.Weight);
            Play(settings.Thud, 0.45f + 0.35f * move.Weight, 0.85f - 0.1f * move.Weight);
            if (isHead)
                Play(settings.Bone, 0.45f * move.Weight, 1.1f - 0.15f * move.Weight);
        }

        // Vuruş donmuşken kamera kıpırdasa da yumruk ya da ayak değdiği yerde kalır
        private void HoldLimb()
        {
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
            StartRecovery(1f);
        }

        private void Miss()
        {
            body.Lunge = Vector3.zero;
            StartRecovery(settings.MissRecovery);
        }

        private void StartRecovery(float factor)
        {
            fighter.State = FighterState.Recovery;
            slowdown = Mathf.Max(slowdown, factor);
            clock = 0f;
            if (usesArms)
                arms.BeginRecovery();
            if (move.IsKick)
                leg.BeginRecovery();
        }

        private void Recover()
        {
            clock = Mathf.Min(1f, clock + Time.deltaTime * settings.Speed / (move.RecoveryTime * slowdown));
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
            if (clips == null || clips.Length == 0)
                return;
            AudioSource voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            voice.pitch = pitch * Random.Range(0.94f, 1.06f);
            voice.PlayOneShot(
                clips[Random.Range(0, clips.Length)],
                volume * settings.Volume * PlayerPrefs.GetFloat("SFXVolume", 1f)
            );
        }
    }
}
