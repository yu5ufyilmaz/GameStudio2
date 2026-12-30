using System;
using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    public enum ActorMobilityState { Moving, Running, Stumbling, Down, WaitingForSpace, GettingUp, Dead, Incapacitated }
    public enum ActorRecoveryBlock { None, Moving, NoGround, NoSpace }

    /// <summary>
    /// Moves the actor only while it stumbles or gets up. At any other time the enemy AI
    /// (NavMeshAgent and Animator Controller) owns it and reports its speed here.
    /// </summary>
    [DefaultExecutionOrder(550), DisallowMultipleComponent]
    public sealed class ActorLocomotion : MonoBehaviour
    {
        public ActorMobilityProfile Profile;
        public ActorPhysicsRig Rig;
        public DamageReceiver Damage;
        public PhysicalReactionController Reactions;
        /// <summary>World size relative to the actor the profile was measured with.</summary>
        [NonSerialized] public float BodyScale = 1f;
        /// <summary>Velocity of the AI's own movement, used as the momentum of a hit actor.</summary>
        [NonSerialized] public Vector3 AgentVelocity;

        public ActorMobilityState State { get; private set; }
        public float CurrentSpeed { get; private set; }
        public Vector3 TravelDirection => travelDirection.sqrMagnitude > .01f ? travelDirection.normalized : transform.forward;
        public Vector3 MomentumVelocity => TravelDirection * CurrentSpeed;
        public Vector3 StumbleDesiredVelocity
        {
            get
            {
                if (Reactions == null || !Reactions.IsStumbling) return Vector3.zero;
                // A moving casualty still tries to finish its stride. This is an
                // intention for loaded feet to act on, never an imposed root speed.
                Vector3 incoming = Vector3.ProjectOnPlane(Reactions.StumbleStartVelocity, Vector3.up);
                float effort = Reactions.Profile != null ? Mathf.Clamp01(Reactions.Profile.BalanceRecoveryEffort) : .65f;
                float continuation = Mathf.Lerp(.65f, .85f, effort);
                return incoming * continuation * (1f - Reactions.GiveWayProgress * .65f);
            }
        }
        public bool IsRecovering { get; private set; }
        /// <summary>The get-up clip has ended and is fading into the normal animation.</summary>
        public bool IsReleasing => releasing;
        public float RecoveryProgress { get; private set; }
        public float DownTime => downClock;
        public ActorRecoveryBlock RecoveryBlock { get; private set; }

        // A body that cannot find a free spot must not stay on the floor forever.
        // Darbeler bu saati sıfırlamaz.
        const float ForcedRecoveryTime = 3f;
        // Yerdeyken gelen darbe kalkışı en çok bu kadar geciktirir (EnemyReactions.DownTime'dan geriye kalan, saniye).
        const float HitDelay = 1f;
        // Kökün oturacağı yer doluysa bu uzaklıklarda boş yer aranır (metre)
        static readonly float[] Shifts = { 0f, .2f, .4f, .6f, .85f, 1.05f };

        /// <summary>Yerde bu kadar yattıktan sonra kalkmak ister (saniye).</summary>
        [NonSerialized] public float RestTime = 2f;
        /// <summary>Kalkış hareketinin hız çarpanı.</summary>
        [NonSerialized] public float Hurry = 1f;

        ActorMotionPlayer motion;
        GetUpPose getUp;
        float getUpSpeed = 1f;
        AnimationClip recoveryClip;
        DamageReceiver subscribed;
        readonly RaycastHit[] hits = new RaycastHit[64];
        readonly Collider[] overlaps = new Collider[32];
        Transform[] blendBones = Array.Empty<Transform>();
        Vector3[] blendPositions = Array.Empty<Vector3>();
        Quaternion[] blendRotations = Array.Empty<Quaternion>();
        Vector3 travelDirection, stumbleVelocity, consumedStumbleImpact;
        int movementStumbleSequence = -1;
        float downClock, waitClock, retryClock, recoveryClock, releaseClock;
        float releaseTime; // 0 ise profildeki süre
        float ReleaseTime => releaseTime > 0f ? releaseTime : Profile.ReleaseDuration;
        bool wasPhysical, wantsGetUp, releasing;
        BodyRegion recoveryWound;

        void OnEnable()
        {
            Rig = Rig != null ? Rig : GetComponent<ActorPhysicsRig>();
            Damage = Damage != null ? Damage : GetComponent<DamageReceiver>();
            Reactions = Reactions != null ? Reactions : GetComponent<PhysicalReactionController>();
            if (Rig != null) { Rig.Locomotion = this; Rig.FreezeTargetAnimation = true; }
            subscribed = Damage;
            if (subscribed != null) { subscribed.HitReceived += OnHit; subscribed.ResetPerformed += ResetMovement; }
            ResetMovement();
        }

        public void RequestGetUp()
        {
            if (Damage != null && !Damage.IsDead && !Damage.IsDying && Rig != null && Rig.IsPhysical) wantsGetUp = true;
        }

        public void ResetMovement()
        {
            StopRecovery();
            wasPhysical = wantsGetUp = false;
            downClock = waitClock = retryClock = CurrentSpeed = 0f;
            RecoveryBlock = ActorRecoveryBlock.None;
            State = ActorMobilityState.Moving;
            travelDirection = transform.forward;
            AgentVelocity = stumbleVelocity = consumedStumbleImpact = Vector3.zero;
            movementStumbleSequence = -1;
        }

        /// <summary>Darbenin donduğu anda kalkış da donar.</summary>
        public bool IsHalted { get; set; }

        /// <summary>Kalkarken yere serildi; bir süre yeniden denemez.</summary>
        public void AbortRecovery()
        {
            if (!IsRecovering) return;
            StopRecovery();
            wantsGetUp = false;
            retryClock = Profile.RetryDelay;
        }

        /// <summary>Yakasından çekiliyor: yatıyorsa kendi kalkışını beklemeden doğrulmaya başlar.</summary>
        public bool RiseNow()
        {
            if (IsRecovering) return true;
            if (!isActiveAndEnabled || Rig == null || !Rig.IsPhysical || Damage.IsDead || Damage.IsDying || Reactions.IsIncapacitated || !Profile.HasGetUp) return false;
            waitClock = ForcedRecoveryTime + 1f;
            TryBeginRecovery();
            return IsRecovering;
        }

        /// <summary>Kalkışı keser: gövde bulunduğu duruştan verilen sürede ayaktaki duruşa çekilir.</summary>
        public bool StandNow(float seconds)
        {
            if (!IsRecovering) return false;
            IsHalted = false;
            BeginRelease();
            releaseTime = seconds;
            Reactions.CompleteGetUp();
            return true;
        }

        void StopRecovery()
        {
            IsRecovering = releasing = false;
            recoveryClock = releaseClock = releaseTime = RecoveryProgress = 0f;
            blendBones = Array.Empty<Transform>();
            motion?.Dispose(); motion = null;
            getUp = null;
        }

        void OnHit(DamageHit hit, DamageHitbox box)
        {
            downClock = Mathf.Min(downClock, Mathf.Max(0f, RestTime - HitDelay));
            wantsGetUp = false;
            if (!IsRecovering) return;
            StopRecovery();
            if (Damage.IsDead || Reactions.IsIncapacitated) return;
            Reactions.FailGetUp(recoveryWound);
            retryClock = Profile.RetryDelay;
        }

        void Update() => Tick(Time.deltaTime);

        public void Tick(float deltaTime)
        {
            if (!isActiveAndEnabled || !float.IsFinite(deltaTime) || deltaTime <= 0f) return;
            if (Rig == null || Damage == null || Reactions == null || Profile == null || !Rig.HasBodies) return;
            if (Damage.IsDead) { if (motion != null) StopRecovery(); CurrentSpeed = 0f; State = ActorMobilityState.Dead; return; }
            if (Reactions.IsIncapacitated) { if (motion != null) StopRecovery(); CurrentSpeed = 0f; State = ActorMobilityState.Incapacitated; return; }
            if (Rig.IsPhysical)
            {
                if (IsRecovering) StopRecovery();
                if (!wasPhysical) { downClock = waitClock = 0f; wantsGetUp = false; }
                wasPhysical = true; CurrentSpeed = 0f; State = ActorMobilityState.Down;
                downClock += deltaTime; retryClock = Mathf.Max(0f, retryClock - deltaTime);
                if (wantsGetUp && !Damage.IsDying && retryClock <= 0f && Profile.HasGetUp) { waitClock += deltaTime; TryBeginRecovery(); }
                return;
            }
            wasPhysical = false;
            if (IsRecovering)
            {
                if (IsHalted) return;
                recoveryClock += deltaTime;
                float total = getUp != null ? getUp.Duration / getUpSpeed : ActorMotionPlayer.Duration(Profile, recoveryClip);
                RecoveryProgress = Mathf.Clamp01(recoveryClock / total);
                State = ActorMobilityState.GettingUp;
                if (recoveryClock < total) return;
                BeginRelease();
                Reactions.CompleteGetUp();
            }
            if (releasing)
            {
                releaseClock += deltaTime;
                if (releaseClock >= ReleaseTime) { releasing = false; blendBones = Array.Empty<Transform>(); }
            }
            if (Reactions.IsStumbling) { UpdateStandingBalance(Mathf.Min(deltaTime, .1f)); return; }
            Vector3 planar = Vector3.ProjectOnPlane(AgentVelocity, Vector3.up);
            CurrentSpeed = planar.magnitude;
            if (CurrentSpeed > .05f) travelDirection = planar / CurrentSpeed;
            State = CurrentSpeed > Profile.RunSpeed * .6f ? ActorMobilityState.Running : ActorMobilityState.Moving;
        }

        void UpdateStandingBalance(float dt)
        {
            if (movementStumbleSequence != Reactions.StumbleSequence)
            {
                movementStumbleSequence = Reactions.StumbleSequence;
                stumbleVelocity = Vector3.ProjectOnPlane(Reactions.StumbleStartVelocity, Vector3.up);
            }
            stumbleVelocity += Vector3.ProjectOnPlane(Reactions.StumbleImpactVelocity - consumedStumbleImpact, Vector3.up);
            consumedStumbleImpact = Reactions.StumbleImpactVelocity;
            // Loaded feet may continue the interrupted gait as well as brake it.
            // Stationary actors have no moving intention; neither case imposes
            // a minimum root speed or bypasses collision and support checks.
            Vector3 tipping = Vector3.ProjectOnPlane(Rig.StumbleBalanceDirection, Vector3.up)
                * Rig.StumbleBalanceDemand * .9f * (1f - Rig.StumbleSupportLoad);
            Vector3 acceleration = Rig.StumbleSupportAcceleration + tipping - stumbleVelocity * .6f;
            stumbleVelocity += Vector3.ClampMagnitude(acceleration, 8f) * dt;
            if (stumbleVelocity.sqrMagnitude < .0004f && Rig.StumbleBalanceDemand < .1f) stumbleVelocity = Vector3.zero;
            float speed = stumbleVelocity.magnitude;
            Vector3 direction = speed > .0001f ? stumbleVelocity / speed : TravelDirection;
            float distance = FreeDistance(direction, speed * dt);
            Vector3 next = transform.position + direction * distance;
            if (FindGround(next + Vector3.up * .35f, .9f, out var ground) && ground.normal.y > .65f)
            {
                next.y = ground.point.y; transform.position = next;
                CurrentSpeed = distance / Mathf.Max(.0001f, dt);
                stumbleVelocity = direction * CurrentSpeed;
            }
            else { stumbleVelocity = Vector3.zero; CurrentSpeed = 0f; }
            if (CurrentSpeed > .001f) travelDirection = direction;
            State = ActorMobilityState.Stumbling;
        }

        float FreeDistance(Vector3 direction, float distance)
        {
            float radius = Profile.CapsuleRadius * BodyScale;
            Vector3 bottom = transform.position + Vector3.up * (radius + .045f);
            Vector3 top = transform.position + Vector3.up * (Profile.StandingHeight * BodyScale - radius);
            int count = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction, hits, distance + .04f, Profile.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!IsActor(hits[i].collider)) distance = Mathf.Min(distance, Mathf.Max(0f, hits[i].distance - .04f));
            return distance;
        }

        bool FindGround(Vector3 origin, float distance, out RaycastHit ground)
        {
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, distance, Profile.WorldMask, QueryTriggerInteraction.Ignore);
            ground = default; float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
                if (hits[i].normal.y > .65f && hits[i].distance < nearest && !IsActor(hits[i].collider))
                { nearest = hits[i].distance; ground = hits[i]; }
            return nearest < float.PositiveInfinity;
        }
        static bool IsActor(Collider collider) => collider.GetComponentInParent<ActorPhysicsRig>() != null;

        void TryBeginRecovery()
        {
            bool forced = waitClock > ForcedRecoveryTime;
            Rigidbody hips = Rig.Hips != null ? Rig.Hips.GetComponent<Rigidbody>() : null;
            if (hips == null) return;
            if (!forced && (Rig.FallPhase == FallReflexPhase.RecoverBalance || Rig.FallPhase == FallReflexPhase.BraceImpact
                || hips.linearVelocity.magnitude > Profile.SettleSpeed || hips.angularVelocity.magnitude > 2f))
            { RecoveryBlock = ActorRecoveryBlock.Moving; return; }
            Transform head = Rig.Animator.GetBoneTransform(HumanBodyBones.Head);
            Vector3 forward = head != null ? Vector3.ProjectOnPlane(head.position - hips.position, Vector3.up) : transform.forward;
            if (forward.sqrMagnitude < .0001f) forward = transform.forward;
            forward.Normalize();
            bool faceUp = Rig.IsFaceUp;
            // The profile's points are in metres for its own actor; this actor may be
            // smaller or larger and its root may carry a scale.
            float local = BodyScale / Mathf.Max(.0001f, transform.lossyScale.y);
            Vector3 startHip = (faceUp ? Profile.FaceUpStartHip : Profile.FaceDownStartHip) * local;
            Vector3 startHead = (faceUp ? Profile.FaceUpStartHead : Profile.FaceDownStartHead) * local;
            GetUpPose authored = GetUpPose.Create(Rig.Animator, transform, Rig.Arms, faceUp);
            Vector3 sourceAxis = Vector3.ProjectOnPlane(ActorRecoveryAlignment.Offset(transform, Quaternion.identity, startHead - startHip), Vector3.up);
            Quaternion facing = sourceAxis.sqrMagnitude > .0001f
                ? Quaternion.AngleAxis(Vector3.SignedAngle(sourceAxis, forward, Vector3.up), Vector3.up)
                : Quaternion.LookRotation(forward);
            Vector3 startOffset = ActorRecoveryAlignment.Offset(transform, facing, startHip);
            if (authored != null)
            {
                // On its back the actor sits up toward its feet, so it faces away from its head.
                facing = Quaternion.LookRotation(faceUp ? -forward : forward);
                startOffset = facing * GetUpPose.StartHips(Rig.Animator, faceUp);
            }
            Vector3 root = hips.position - startOffset;
            if (!FindGround(root + Vector3.up, 2.5f, out var landing))
            { RecoveryBlock = ActorRecoveryBlock.NoGround; return; }
            root.y = landing.point.y;
            if (!FindRoom(ref root, hips.position) && !forced) { RecoveryBlock = ActorRecoveryBlock.NoSpace; State = ActorMobilityState.WaitingForSpace; return; }
            RecoveryBlock = ActorRecoveryBlock.None;
            recoveryWound = Reactions.WoundRegion;
            // Only the skeleton blends. Other children, such as the map icon, keep their place on the root.
            var bones = Rig.Hips.GetComponentsInChildren<Transform>();
            var worldPositions = new Vector3[bones.Length]; var worldRotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) { worldPositions[i] = bones[i].position; worldRotations[i] = bones[i].rotation; }
            Rig.CaptureRecoveryContacts();
            if (!Reactions.BeginGetUp()) return;
            Rig.SetRagdoll(false);
            transform.SetPositionAndRotation(root, facing);
            StopRecovery();
            getUp = authored;
            getUpSpeed = UnityEngine.Random.Range(1.1f, 1.3f) * Hurry;
            if (getUp == null)
            {
                recoveryClip = faceUp ? Profile.FaceUpGetUp : Profile.FaceDownGetUp;
                motion = new ActorMotionPlayer(Rig.Animator, recoveryClip);
                motion.Evaluate(0f, Profile);
            }
            // Rebase the skeleton in hierarchy order without a visible snap.
            for (int i = 0; i < bones.Length; i++) bones[i].SetPositionAndRotation(worldPositions[i], worldRotations[i]);
            CaptureBlend(bones);
            IsRecovering = true; wantsGetUp = false;
            State = ActorMobilityState.GettingUp; CurrentSpeed = 0f;
            Physics.SyncTransforms();
        }

        // Duvar dibinde yatan, köküne en yakın boş yerde doğrulur; kemikler oraya PoseBlendDuration içinde kayar.
        bool FindRoom(ref Vector3 root, Vector3 hips)
        {
            Vector3 inward = Vector3.ProjectOnPlane(hips - root, Vector3.up);
            inward = inward.sqrMagnitude > .0001f ? inward.normalized : transform.forward;
            foreach (float shift in Shifts)
                for (int i = 0; i < (shift > 0f ? 8 : 1); i++)
                {
                    // Önce gövdenin olduğu yana, sonra sırayla iki yana açılır
                    float angle = (i + 1) / 2 * 45f * (i % 2 == 0 ? 1f : -1f);
                    Vector3 spot = root + Quaternion.AngleAxis(angle, Vector3.up) * inward * shift;
                    if (!IsFree(spot) || !FindGround(spot + Vector3.up * .5f, 1f, out var ground)) continue;
                    // Duvarın öbür yanında kalkmasın
                    Vector3 from = new Vector3(hips.x, ground.point.y + .5f, hips.z), to = new Vector3(spot.x, ground.point.y + .5f, spot.z);
                    if (Physics.Linecast(from, to, Profile.WorldMask, QueryTriggerInteraction.Ignore)) continue;
                    root = new Vector3(spot.x, ground.point.y, spot.z);
                    return true;
                }
            return false;
        }

        bool IsFree(Vector3 spot)
        {
            float radius = Profile.CapsuleRadius * BodyScale;
            int count = Physics.OverlapCapsuleNonAlloc(spot + Vector3.up * (radius + .1f),
                spot + Vector3.up * (Profile.StandingHeight * BodyScale - radius), radius, overlaps, Profile.WorldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (!IsActor(overlaps[i])) return false;
            return true;
        }

        void BeginRelease()
        {
            // Hold the last get-up pose and fade it into the controller's own animation.
            Transform[] bones = Rig.Hips.GetComponentsInChildren<Transform>();
            StopRecovery();
            CaptureBlend(bones);
            releasing = true;
        }

        void CaptureBlend(Transform[] bones)
        {
            blendBones = bones;
            blendPositions = new Vector3[bones.Length]; blendRotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) { blendPositions[i] = bones[i].localPosition; blendRotations[i] = bones[i].localRotation; }
        }

        // Called by the rig after animation and before the wound/flinch layer.
        public void EvaluatePose()
        {
            if (!IsRecovering || Rig.IsPhysical || Damage.IsDead) return;
            if (getUp != null) { getUp.Evaluate(recoveryClock * getUpSpeed); return; }
            if (motion == null) return;
            Rig.RestoreAnimatedOffsets();
            motion.Evaluate(recoveryClock, Profile);
        }

        public void ApplyPresentation()
        {
            if (!IsRecovering && !releasing || Rig == null || Rig.IsPhysical || Damage == null || Damage.IsDead) return;
            float progress = IsRecovering ? recoveryClock / Mathf.Max(.05f, Profile.PoseBlendDuration)
                : releaseClock / Mathf.Max(.05f, ReleaseTime);
            if (progress >= 1f) return;
            float t = Mathf.SmoothStep(0f, 1f, progress);
            for (int i = 0; i < blendBones.Length; i++)
                if (blendBones[i] != null)
                {
                    blendBones[i].localPosition = Vector3.Lerp(blendPositions[i], blendBones[i].localPosition, t);
                    blendBones[i].localRotation = Quaternion.Slerp(blendRotations[i], blendBones[i].localRotation, t);
                }
        }

        void OnDisable()
        {
            if (subscribed != null) { subscribed.HitReceived -= OnHit; subscribed.ResetPerformed -= ResetMovement; }
            subscribed = null; StopRecovery();
            CurrentSpeed = 0f;
        }
    }
}
