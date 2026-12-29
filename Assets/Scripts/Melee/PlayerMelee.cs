using DotGalacticos.Guns.Demo;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DotGalacticos.Melee
{
    // Oyuncunun yakın dövüşü. Eller boşken (4 tuşu) sol tık sol, sağ tık sağ direkt atar. FirstPersonView
    // tarafından kendiliğinden eklenir. Vuruşun değip değmediğine, ekranda görünen yumruğun geçtiği yola bakarak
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

        private MeleeSettings settings;
        private FirstPersonView view;
        private MeleeArms arms;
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
        private bool hasStruck;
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
        private Vector3 wristFromFist;

        private bool isBuffered;
        private bool bufferedRight;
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

            view.HandsPlaced += OnHandsPlaced;
            health.OnDeath += OnDeath;
        }

        private void OnDestroy()
        {
            if (view != null)
                view.HandsPlaced -= OnHandsPlaced;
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

            if (!guns.IsUnarmed)
            {
                if (arms.Weight > 0f || fighter.State != FighterState.Ready)
                    Cancel();
                return;
            }

            ReadKeys();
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
            if (isBuffered && CanStrike(bufferedRight))
                Begin(bufferedRight);

            if (Time.time >= nextScan)
            {
                nextScan = Time.time + 0.25f;
                isEnemyNear = FindTarget(settings.GuardRange, 70f) != null;
            }
            arms.Tick(Time.deltaTime, isEnemyNear || Time.time < guardUntil);
        }

        private void Cancel()
        {
            fighter.State = FighterState.Ready;
            body.Lunge = Vector3.zero;
            isBuffered = false;
            target = null;
            arms.Clear();
        }

        private void ReadKeys()
        {
            bool left = leftAction.WasPressedThisFrame();
            bool right = rightAction.WasPressedThisFrame();
            if (left || right)
            {
                isBuffered = true;
                // İkisine aynı anda basılırsa sıradaki el vurur
                bufferedRight = left && right ? !isRight : right;
                bufferedUntil = Time.time + settings.InputBuffer;
            }
            else if (isBuffered && Time.time > bufferedUntil)
                isBuffered = false;
        }

        private bool CanStrike(bool right)
        {
            if (fighter.State == FighterState.Ready)
                return true;
            // Öteki el, ilk el daha geri dönerken çıkar; aynı el önce yerine gelmek zorunda
            return fighter.State == FighterState.Recovery
                && clock >= (right != isRight ? move.ChainAt : 0.85f);
        }

        private void Begin(bool right)
        {
            bool isSameHand = hasStruck && right == isRight && Time.time < guardUntil - settings.GuardTime + 0.7f;
            slowdown = isSameHand ? settings.SameHandSlowdown : 1f;
            isBuffered = false;
            hasStruck = true;
            isRight = right;
            move = right ? settings.RightStraight : settings.LeftStraight;
            clock = 0f;
            hasLastFist = false;
            hasWhooshed = false;
            guardUntil = Time.time + settings.GuardTime;
            fighter.State = FighterState.Strike;
            target = FindTarget(SearchRadius, SearchAngle);

            arms.Begin(move, right);
            // Tuşa basıldığı an omuzla birlikte bakış da kıpırdar, vuruş gecikmiş hissettirmez
            arms.PushCamera(Mirror(new Vector3(0.25f, -0.45f, 0.5f)) * settings.Camera);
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
            arms.Drive(clock);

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
            if (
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

            // Yumruk gerçekten görünen noktaya gider
            float side = isRight ? 1f : -1f;
            Vector3 wrist = view.ToCamera(surface);
            wrist.x *= side;
            wrist -= move.Contact.Fingers.normalized * fistLength;
            Vector3 offset = wrist - move.Contact.Wrist;
            offset.z = Mathf.Clamp(offset.z, -0.2f, 0.05f);
            arms.AimOffset = Vector3.ClampMagnitude(offset, 0.28f) * Mathf.Lerp(0.3f, 1f, settings.Pull);
        }

        // Bakılan yere en yakın hedef: kafa, göğüs ya da karın
        private Vector3 AimAt(EnemyReactions enemy, Vector3 eye)
        {
            Vector3 forward = Quaternion.Euler(view.EyeAngles) * Vector3.forward;
            Vector3 best = enemy.HeadPoint;
            float bestAngle = float.MaxValue;
            for (int i = 0; i < 3; i++)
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

        // Eller ekrana konduktan sonra: yumruğun bu karede geçtiği yolda bir şey var mı?
        private void OnHandsPlaced()
        {
            if (!enabled || fighter.State != FighterState.Strike)
                return;

            Vector3 fist = view.FistPoint(isRight);
            Vector3 center = fist - view.FistDirection(isRight) * FistRadius;
            if (!hasLastFist)
            {
                hasLastFist = true;
                lastFist = center;
            }

            // Hazırlıkta el geriye gider, orada bir şeye değmesi vuruş sayılmaz
            if (clock > move.WindupShare)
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

            Vector3 forward = view.FistDirection(isRight);
            contactPoint = point + forward * Press;
            wristFromFist = view.ToCamera(view.WristPoint(isRight)) - view.ToCamera(view.FistPoint(isRight));
            HoldWrist();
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

            Vector3 way = move.Direction.normalized;
            way.x *= isRight ? 1f : -1f;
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
                    Direction = Quaternion.Euler(view.EyeAngles) * way,
                    Collider = struck,
                }
            );

            Play(settings.Flesh, 0.75f + 0.25f * move.Weight, 1.06f - 0.12f * move.Weight);
            Play(settings.Thud, 0.45f + 0.35f * move.Weight, 0.85f - 0.1f * move.Weight);
            if (isHead)
                Play(settings.Bone, 0.45f * move.Weight, 1.1f - 0.15f * move.Weight);
        }

        // Kol donmuşken kamera kıpırdasa da yumruk değdiği yerde kalır
        private void HoldWrist()
        {
            Vector3 wrist = view.ToCamera(contactPoint) + wristFromFist;
            wrist.x *= isRight ? 1f : -1f;
            arms.Hold(wrist);
        }

        private void HoldContact()
        {
            freezeLeft -= Time.deltaTime;
            if (freezeLeft > 0f)
            {
                HoldWrist();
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
            arms.BeginRecovery();
        }

        private void Recover()
        {
            clock = Mathf.Min(1f, clock + Time.deltaTime * settings.Speed / (move.RecoveryTime * slowdown));
            arms.Recover(clock);
            if (clock < 1f)
                return;
            fighter.State = FighterState.Ready;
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
