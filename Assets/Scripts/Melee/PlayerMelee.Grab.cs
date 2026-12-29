using System.Collections;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Yakalama: Q ile yakaya yapışır; sol el tutar, sağ el vurur, V diz atar, yeniden Q fırlatır, tekerlek iter.
    // İki işe yarar: bloğu boşa çıkarır, sersemleyeni kaçamadan dövdürür.
    public partial class PlayerMelee
    {
        private const float GrabReach = 1.75f;
        private const float GrabTime = 0.13f;
        private const float HoldDistance = 0.74f;
        private const int HoldStrikes = 3;

        // Sersemken yakalanan kaçamaz: daha uzun tutulur, daha çok vurulur, infazı hemen açılır
        private const int SureStrikes = 5;
        private const float SureTime = 1.8f;
        private const float ThrowForce = 190f;

        // Yerdekine uzanma mesafesi (metre) ve bakıştan en çok sapma (derece)
        private const float FallenRange = 1.7f;
        private const float FallenAngle = 42f;

        private EnemyReactions held;
        private float holdUntil;
        private int holdHits;
        private bool isSure;
        private bool isFolded;
        private float foldUntil;
        private Coroutine routine;

        // Eller doluyken silah değiştirilemez
        public bool HasBusyHands => held != null || fighter != null && (fighter.State == FighterState.Grabbing || fighter.State == FighterState.Finishing || fighter.State == FighterState.Grabbed);

        private void StopRoutine()
        {
            if (routine != null)
                StopCoroutine(routine);
            routine = null;
            LoseHold(0f);
            if (fighter != null && fighter.State == FighterState.Finishing)
                EndFinish();
            arms.GripWeight = 0f;
            arms.IsOpen = false;
        }

        private void ReadGrabKeys(bool isUnarmed)
        {
            if (!isUnarmed)
                return;
            if (Input.GetKeyDown(KeyCode.F) && TryFinish())
                return;
            if (!Input.GetKeyDown(KeyCode.Q))
                return;
            if (held != null)
            {
                if (fighter.State == FighterState.Ready || fighter.State == FighterState.Recovery)
                    routine = StartCoroutine(Throw());
                return;
            }
            bool canGrab =
                fighter.State == FighterState.Ready
                || fighter.State == FighterState.Blocking
                || fighter.State == FighterState.Recovery && clock >= move.ChainAt;
            if (canGrab)
                routine = StartCoroutine(Grab());
        }

        // Yerde yatan, bakılan düşman
        private EnemyReactions FindFallen(float radius, float maxAngle)
        {
            Vector3 eye = view.EyePosition;
            Vector3 forward = Quaternion.Euler(view.EyeAngles) * Vector3.forward;
            EnemyReactions best = null;
            float bestAngle = maxAngle;
            int count = Physics.OverlapSphereNonAlloc(
                transform.position + Vector3.up * 0.3f, radius, found, BoneMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                EnemyReactions enemy = found[i].GetComponentInParent<EnemyReactions>();
                if (enemy == null || !enemy.IsDown)
                    continue;
                float angle = Mathf.Min(
                    Vector3.Angle(forward, enemy.ChestPoint - eye), Vector3.Angle(forward, enemy.HeadPoint - eye));
                if (angle >= bestAngle)
                    continue;
                bestAngle = angle;
                best = enemy;
            }
            return best;
        }

        private IEnumerator Grab()
        {
            DropStrike();
            isBuffered = false;
            side = picked = BlockSide.None;
            fighter.State = FighterState.Grabbing;
            guardUntil = Time.time + settings.GuardTime;
            EnemyReactions aimed = FindTarget(GrabReach + settings.Lunge, SearchAngle);
            target = aimed;
            arms.CameraReturn = 18f;
            arms.PushCamera(new Vector3(0.6f, 1.6f, 1.2f) * settings.Camera);
            Play(settings.Whoosh, 0.55f, 1.15f);

            for (float time = 0f; time < GrabTime; time += Time.deltaTime)
            {
                float t = Mathf.Clamp01(time / GrabTime);
                arms.Grip = GripAt(aimed);
                arms.GripWeight = Mathf.Max(arms.GripWeight, t * t);
                if (aimed != null)
                {
                    Vector3 way = aimed.transform.position - transform.position;
                    way.y = 0f;
                    float gap = way.magnitude - HoldDistance;
                    body.Lunge = gap > 0f ? way.normalized * Mathf.Min(gap / Mathf.Max(0.03f, GrabTime - time), MaxLungeSpeed) : Vector3.zero;
                    Look(aimed.CollarPoint + Vector3.up * 0.12f, 9f);
                }
                yield return null;
            }
            body.Lunge = Vector3.zero;

            bool isClose = aimed != null
                && Vector3.Distance(Vector3.Scale(aimed.transform.position, new Vector3(1f, 0f, 1f)),
                    Vector3.Scale(transform.position, new Vector3(1f, 0f, 1f))) < 1.35f;
            bool wasDazed = aimed != null && aimed.IsDazed;
            if (!isClose || !aimed.TryHold())
            {
                if (isClose && aimed.IsStanding)
                {
                    // Düşman uzanan eli tokatlar
                    arms.PushCamera(new Vector3(0.6f, -2f, 1.4f) * settings.Camera);
                    Play(settings.Thud, 0.8f, 1.3f);
                }
                // Boşa uzandı: kol geri dönene kadar açık kalır
                for (float time = 0f; time < 0.34f; time += Time.deltaTime)
                {
                    arms.GripWeight = 1f - Mathf.SmoothStep(0f, 1f, time / 0.34f);
                    yield return null;
                }
                arms.GripWeight = 0f;
                fighter.State = FighterState.Ready;
                routine = null;
                yield break;
            }

            held = aimed;
            isSure = wasDazed;
            holdUntil = Time.time + settings.HoldTime * (IsEnraged ? 2f : 1f) * (isSure ? SureTime : 1f);
            holdsDone++;
            holdHits = 0;
            isFolded = false;
            arms.GripWeight = 1f;
            fighter.State = FighterState.Ready;
            routine = null;
            // Sert bir çekiş: düşman kendine doğru sarsılır
            arms.PushCamera(new Vector3(-1.4f, -1.4f, -1f) * settings.Camera);
            Play(settings.Thud, 0.9f, 0.85f);
            Play(settings.Flesh, 0.5f, 0.7f);
        }

        private HandPose GripAt(EnemyReactions enemy)
        {
            return enemy == null ? settings.Grip : HandGrips.Collar(settings.Grip, view.ToCamera(enemy.CollarPoint));
        }

        private void Look(Vector3 point, float speed)
        {
            Quaternion look = Quaternion.LookRotation(point - view.EyePosition);
            Vector3 now = view.EyeAngles;
            float ease = 1f - Mathf.Exp(-speed * Time.deltaTime);
            body.Turn(
                Mathf.DeltaAngle(now.y, look.eulerAngles.y) * ease,
                Mathf.DeltaAngle(now.x, look.eulerAngles.x) * ease
            );
        }

        // Tutulan düşman oyuncunun önünde kalır; duvara dayanınca oyuncu da ilerleyemez
        private Vector3 HoldSpot(float distance)
        {
            Vector3 forward = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.forward;
            Vector3 chest = transform.position + Vector3.up;
            if (Physics.Raycast(chest, forward, out RaycastHit wall, distance + 0.32f, body.GroundLayers, QueryTriggerInteraction.Ignore))
            {
                float room = wall.distance - 0.32f;
                if (room < distance - 0.02f && fighter.State != FighterState.Finishing)
                    body.Lunge = -forward * Mathf.Min((distance - room) * 7f, 3f);
                distance = Mathf.Max(0.4f, room);
            }
            Vector3 spot = transform.position + forward * distance;
            if (Physics.Raycast(spot + Vector3.up * 0.6f, Vector3.down, out RaycastHit floor, 1.2f, body.GroundLayers, QueryTriggerInteraction.Ignore))
                spot.y = floor.point.y;
            return spot;
        }

        private void KeepHeld(float distance, float speed)
        {
            Vector3 back = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.back;
            Transform enemy = held.transform;
            float ease = 1f - Mathf.Exp(-speed * Time.deltaTime);
            held.MoveHeld(
                Vector3.Lerp(enemy.position, HoldSpot(distance), ease),
                Quaternion.Slerp(enemy.rotation, Quaternion.LookRotation(back), ease)
            );
        }

        private void TendHold()
        {
            if (fighter.State == FighterState.Finishing)
                return;
            // Öldü ya da başka bir sebeple elden kaydı
            if (!held.IsHeld)
            {
                held = null;
                routine = StartCoroutine(OpenGrip());
                return;
            }
            guardUntil = Time.time + settings.GuardTime;
            if (fighter.State != FighterState.Strike)
                body.Lunge = Vector3.zero;
            KeepHeld(HoldDistance, 16f);

            // Tutulan çırpınır: el sallanır
            HandPose grip = GripAt(held);
            float wild = Mathf.Lerp(0.004f, 0.016f, 1f - (holdUntil - Time.time) / settings.HoldTime);
            grip.Wrist += new Vector3(Mathf.Sin(Time.time * 19f), Mathf.Sin(Time.time * 23f), Mathf.Sin(Time.time * 15f)) * wild;
            arms.Grip = grip;
            // İterek bırakırken sol el de yakadan çıkıp avuç olur
            arms.GripWeight = move != null && move.IsTwoHanded && fighter.State == FighterState.Strike ? 1f - clock : 1f;

            if (isFolded && Time.time >= foldUntil)
            {
                isFolded = false;
                held.FightPose.MoveTo(FightPose.Held, 0.25f);
            }

            bool isIdle = fighter.State == FighterState.Ready || fighter.State == FighterState.Recovery;
            if (holdHits >= (isSure ? SureStrikes : HoldStrikes) && isIdle)
            {
                // Üç vuruş yetti: göğsünden itip bırakır
                EnemyReactions pushed = held;
                Play(settings.Whoosh, 0.6f, 0.9f);
                LoseHold(0.9f);
                pushed.Push(Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.forward, 0.5f);
                return;
            }
            if (Time.time < holdUntil || !isIdle)
                return;
            // Kurtulur ve oyuncuyu iter. Öfkeliyken kurtulamaz, bırakılana kadar tutulur.
            if (IsEnraged)
                return;
            Vector3 away = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.back;
            LoseHold(0f);
            shove += away * 1.8f;
            arms.PushCamera(new Vector3(-3f, 1.5f, 1.5f) * settings.Camera);
            Play(settings.Thud, 0.8f, 0.9f);
            Stagger(0.4f);
        }

        private IEnumerator OpenGrip()
        {
            for (float time = 0f; time < 0.22f; time += Time.deltaTime)
            {
                arms.GripWeight = 1f - Mathf.SmoothStep(0f, 1f, time / 0.22f);
                yield return null;
            }
            arms.GripWeight = 0f;
            routine = null;
        }

        private void LoseHold(float stagger)
        {
            if (held == null)
                return;
            EnemyReactions enemy = held;
            held = null;
            enemy.LetGo(stagger);
            if (isActiveAndEnabled && routine == null)
                routine = StartCoroutine(OpenGrip());
            else
                arms.GripWeight = 0f;
        }

        // Dizi yiyen düşman iki büklüm olur
        private void FoldHeld()
        {
            if (held == null || !held.IsHeld)
                return;
            isFolded = true;
            foldUntil = Time.time + 0.4f;
            held.FightPose.MoveTo(FightPose.Folded, 0.08f, 0.6f);
        }

        // Yürünen yöne, basılmıyorsa ileriye savurur
        private IEnumerator Throw()
        {
            DropStrike();
            isBuffered = false;
            fighter.State = FighterState.Grabbing;
            Vector3 forward = Quaternion.Euler(0f, view.EyeAngles.y, 0f) * Vector3.forward;
            Vector3 way = body.MoveDirection != Vector3.zero ? body.MoveDirection : forward;
            Vector3 local = Quaternion.Inverse(Quaternion.LookRotation(forward)) * way;
            EnemyReactions enemy = held;

            // Önce ters yöne çeker, sonra bütün gövdeyle savurur
            arms.CameraReturn = 12f;
            arms.PushCamera(new Vector3(0.8f, -2f * local.x, 1.5f * local.x) * settings.Camera);
            Play(settings.Whoosh, 0.8f, 0.8f);
            HandPose pull = GripAt(enemy);
            for (float time = 0f; time < 0.12f; time += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, time / 0.12f);
                HandPose grip = pull;
                grip.Wrist += new Vector3(local.x * 0.06f, 0.02f, -0.1f) * t;
                arms.Grip = grip;
                Vector3 back = -way * (0.12f * t);
                enemy.MoveHeld(HoldSpot(HoldDistance) + back, enemy.transform.rotation);
                yield return null;
            }

            held = null;
            enemy.Throw(way, ThrowForce * (IsEnraged ? 1.3f : 1f));
            AddRage(8f);
            Play(settings.Thud, 1f, 0.7f);
            arms.PushCamera(new Vector3(1.2f, 4f * local.x, -3f * local.x) * settings.Camera);
            HandPose flung = pull;
            flung.Wrist += new Vector3(-local.x * 0.3f, -0.02f, 0.1f);
            for (float time = 0f; time < 0.32f; time += Time.deltaTime)
            {
                float t = time / 0.32f;
                arms.Grip = HandPose.Lerp(arms.Grip, flung, 1f - Mathf.Exp(-30f * Time.deltaTime));
                arms.GripWeight = 1f - Mathf.SmoothStep(0f, 1f, (t - 0.35f) / 0.65f);
                yield return null;
            }
            arms.GripWeight = 0f;
            fighter.State = FighterState.Ready;
            routine = null;
        }
    }
}
