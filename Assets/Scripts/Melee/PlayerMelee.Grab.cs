using System.Collections;
using UnityEngine;

namespace DotGalacticos.Melee
{
    // Yakalama: Q ile yakaya yapışır; sol el tutar, sağ el vurur, V diz atar, yeniden Q judo atışıyla yere çakar (PlayerMelee.Throw), tekerlek iter.
    // İki işe yarar: bloğu boşa çıkarır, sersemleyeni kaçamadan dövdürür.
    public partial class PlayerMelee
    {
        private const float GrabReach = 1.75f;
        private const float GrabTime = 0.13f;
        private const float HoldDistance = 0.84f;
        private const int HoldStrikes = 3;

        // Sersemken yakalanan kaçamaz: daha uzun tutulur, daha çok vurulur, infazı hemen açılır
        private const int SureStrikes = 5;
        private const float SureTime = 1.8f;

        // Yerdekine uzanma mesafesi (metre)
        private const float FallenRange = 1.7f;

        private EnemyReactions held;
        private float holdUntil;
        private int holdHits;
        private bool isSure;
        private bool isFolded;
        private float foldUntil;
        private Coroutine routine;

        // Eller doluyken silah değiştirilemez
        public bool HasBusyHands => held != null || fighter != null && (fighter.State == FighterState.Grabbing || fighter.State == FighterState.Finishing || fighter.State == FighterState.Grabbed || isBound);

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
            crouch = 0f;
            isHauling = false;
        }

        private void ReadGrabKeys(bool isUnarmed)
        {
            if (Input.GetKeyDown(KeyCode.F) && (isUnarmed && TryFinish() || TrySilentKill()))
                return;
            if (!Input.GetKeyDown(KeyCode.Q))
                return;
            // Silah eldeyken yalnız kendini savunamayan yakalanır: sersemlemiş, yatan ya da kalkmaya çalışan
            if (!isUnarmed && held == null && (!CanGrabArmed || GrabTarget() == null))
                return;
            if (held != null)
            {
                if (fighter.State == FighterState.Ready || fighter.State == FighterState.Recovery)
                    routine = StartCoroutine(JudoThrow());
                return;
            }
            bool canGrab =
                fighter.State == FighterState.Ready
                || fighter.State == FighterState.Blocking
                || fighter.State == FighterState.Recovery && clock >= move.ChainAt;
            if (canGrab)
                routine = StartCoroutine(Grab());
        }

        private IEnumerator Grab()
        {
            DropStrike();
            isBuffered = false;
            side = picked = BlockSide.None;
            fighter.State = FighterState.Grabbing;
            guardUntil = Time.time + settings.GuardTime;
            EnemyReactions aimed = GrabTarget();
            target = aimed;
            if (aimed != null && aimed.CanBeHauled)
            {
                yield return Haul(aimed);
                yield break;
            }
            arms.CameraReturn = 18f;
            arms.PushCamera(new Vector3(0.6f, 1.6f, 1.2f) * settings.Camera);
            Play(settings.Whoosh, 0.55f, 1.15f);

            for (float time = 0f; time < GrabTime; time += Time.deltaTime)
            {
                float t = Mathf.Clamp01(time / GrabTime);
                arms.Grip = ThroatGrip(aimed);
                arms.GripWeight = Mathf.Max(arms.GripWeight, t * t);
                if (aimed != null)
                {
                    Vector3 way = aimed.transform.position - transform.position;
                    way.y = 0f;
                    float gap = way.magnitude - HoldDistance;
                    body.Lunge = gap > 0f ? way.normalized * Mathf.Min(gap / Mathf.Max(0.03f, GrabTime - time), MaxLungeSpeed) : Vector3.zero;
                    Look(aimed.CollarPoint, 9f, 0f);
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

            TakeHold(aimed, wasDazed);
            fighter.State = FighterState.Ready;
            routine = null;
            CatchHeld();
        }

        private void TakeHold(EnemyReactions enemy, bool isHelpless)
        {
            held = enemy;
            isSure = isHelpless;
            holdUntil = Time.time + settings.HoldTime * (IsEnraged ? 2f : 1f) * (isSure ? SureTime : 1f);
            holdsDone++;
            Tell(MeleeDeed.Grabbed);
            holdHits = 0;
            isFolded = false;
            arms.GripWeight = 1f;
            ReadShots();
        }

        private HandPose GripAt(EnemyReactions enemy)
        {
            return enemy == null ? settings.Grip : HandGrips.Collar(settings.Grip, view.ToCamera(enemy.CollarPoint));
        }

        // pitch: aşağı yukarı dönme payı; 0 ise bakışın eğimi oyuncuda kalır
        private void Look(Vector3 point, float speed, float pitch = 1f)
        {
            Quaternion look = Quaternion.LookRotation(point - view.EyePosition);
            Vector3 now = view.EyeAngles;
            float ease = 1f - Mathf.Exp(-speed * Time.deltaTime);
            body.Turn(
                Mathf.DeltaAngle(now.y, look.eulerAngles.y) * ease,
                Mathf.DeltaAngle(now.x, look.eulerAngles.x) * ease * pitch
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
            // Judo atışında ve infazda düşmanı kendi hareketleri taşır
            if (fighter.State == FighterState.Finishing || fighter.State == FighterState.Grabbing)
            {
                SteadyHeld(held);
                return;
            }
            // Öldü ya da başka bir sebeple elden kaydı
            if (!held.IsHeld)
            {
                SteadyHeld(held);
                held = null;
                routine = StartCoroutine(OpenGrip());
                return;
            }
            guardUntil = Time.time + settings.GuardTime;
            if (fighter.State != FighterState.Strike)
                body.Lunge = Vector3.zero;
            SwingHeld(Time.deltaTime);
            arms.Grip = ThroatGrip(held);
            FeelShots();
            // İterek bırakırken sol el de yakadan çıkıp avuç olur
            arms.GripWeight = move != null && move.IsTwoHanded && fighter.State == FighterState.Strike ? 1f - clock : 1f;

            if (isFolded && Time.time >= foldUntil)
            {
                isFolded = false;
                held.FightPose.MoveTo(HeldPose, 0.3f);
            }

            bool isIdle = fighter.State == FighterState.Ready || fighter.State == FighterState.Recovery;
            if (holdHits >= (isSure ? SureStrikes : HoldStrikes) && isIdle)
            {
                // Vuruşlar yetti: iki eliyle göğsünden fırlatırcasına iter
                Begin(new Order { Kind = StrikeKind.Shove, IsRight = true, IsRightKey = true, PressedAt = Time.time });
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
            Jerk(new Vector3(-7f, 3f, 3f), new Vector3(0f, -0.03f, -0.07f), 0.06f);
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
            SteadyHeld(enemy);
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
    }
}
