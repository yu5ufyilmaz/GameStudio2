using System;
using System.Collections.Generic;
using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    /// <summary>Owns animation/physics handoff; damage and actor decisions live elsewhere.</summary>
    [DefaultExecutionOrder(500), DisallowMultipleComponent]
    public sealed class ActorPhysicsRig : MonoBehaviour
    {
        public Animator Animator;
        public PhysicalBone[] Bones = Array.Empty<PhysicalBone>();
        public Transform Hips;
        [Tooltip("Movement capsule/controller, disabled while the body is physical. Keep it outside projectile hit layers.")]
        public Collider RootCollider;
        [Tooltip("Navigation/movement behaviours to suspend during a physical fall. Do not include this rig or its damage receiver.")]
        public Behaviour[] DisableWhenPhysical = Array.Empty<Behaviour>();

        public bool IsPhysical { get; private set; }
        public bool HasBodies { get { Initialize(); return states != null && states.Length > 0; } }
        public float MuscleStrength { get; private set; }
        [NonSerialized] public ActorLocomotion Locomotion;
        public bool FreezeTargetAnimation { get; set; }
        /// <summary>The Animator has written this frame's pose; reactions are added after this.</summary>
        public event Action PoseReady;
        /// <summary>The pose is back to what PoseReady left; undo what was added there.</summary>
        public event Action PoseRestored;
        internal ArmReach Arms { get { Initialize(); return injuryPose?.Arms; } }
        public bool SupportsProtectivePoses { get { Initialize(); return injuryPose != null && injuryPose.HasHumanoid; } }
        public Vector3 ProtectiveWoundPoint => injuryPose != null ? injuryPose.WorldWound : Vector3.zero;
        public void CaptureStandingStumble() => injuryPose?.CaptureStandingStumble();
        public int StumbleSteps => injuryPose != null ? injuryPose.StumbleSteps : 0;
        public float StumbleFootError => injuryPose != null ? injuryPose.StumbleFootError : 0f;
        public Vector3 StumbleBalanceDirection => injuryPose != null ? injuryPose.StumbleBalanceDirection : Vector3.zero;
        public float StumbleBalanceDemand => injuryPose != null ? injuryPose.StumbleBalanceDemand : 0f;
        public float StumbleRecoveryEffort => injuryPose != null ? injuryPose.StumbleRecoveryEffort : 0f;
        public float StumbleSupportFailure => injuryPose != null ? injuryPose.StumbleSupportFailure : 0f;
        public float StumbleSupportSide => injuryPose != null ? injuryPose.StumbleSupportSide : 0f;
        public Vector3 StumbleSupportAcceleration => injuryPose != null ? injuryPose.StumbleSupportAcceleration : Vector3.zero;
        public float StumbleSupportLoad => injuryPose != null ? injuryPose.StumbleSupportLoad : 0f;
        public int StumbleContactMask => injuryPose != null ? injuryPose.StumbleContactMask : 0;
        public bool StumbleLastContactLeft => injuryPose != null && injuryPose.StumbleLastContactLeft;
        Transform recoveryTorso;
        Vector3 torsoFrontAxis;
        public bool IsFaceUp => recoveryTorso != null && Vector3.Dot(recoveryTorso.rotation * torsoFrontAxis, Vector3.up) > 0f;
        public void CaptureRecoveryContacts() { if (damage != null && damage.HasReceivedHit) injuryPose?.CaptureRecovery(); }
        public void BeginRecoveryContacts(int mask) { if (damage != null && damage.HasReceivedHit) injuryPose?.BeginRecovery(mask); }
        public void ApplyUnarmedRecovery(float settle, float kneel, float stand, bool leftInjured)
        { if (damage != null && damage.HasReceivedHit) injuryPose?.UnarmedRecovery(transform, settle, kneel, stand, leftInjured); }
        public void ApplyClipRecovery(float blend)
        { if (damage != null && damage.HasReceivedHit) injuryPose?.ClipRecovery(blend); }
        public bool RecoveryUnsafe => injuryPose != null && injuryPose.RecoveryUnsafe;
        public float RecoveryFootError => injuryPose != null ? injuryPose.RecoveryFootError : 0f;
        public float RecoveryFloorCorrection => injuryPose != null ? injuryPose.RecoveryFloorCorrection : 0f;
        public int RecoverySupports => injuryPose != null ? injuryPose.RecoverySupports : 0;
        public string RecoveryFailure => injuryPose != null ? injuryPose.RecoveryFailure : null;
        public string RecoveryFloorPart => injuryPose != null ? injuryPose.RecoveryFloorPart : null;

        sealed class BoneState
        {
            public PhysicalBone binding;
            public Vector3 initialPosition;
            public Quaternion initialRotation, animatedRotation, jointSpace, initialRelativeRotation;
            public Vector3 angle, angularVelocity;
            public Vector3 previousPosition, inheritedVelocity, inheritedAngularVelocity;
            public Quaternion previousRotation;
            public bool hasMotionSample;
            public RigidbodyInterpolation physicalInterpolation;
            public bool offsetApplied;
            public Transform target, connectedTarget;
        }

        BoneState[] states;
        PhysicalBone[] boundBones;
        Animator boundAnimator;
        Behaviour[] suspendedBehaviours;
        bool[] suspendedEnabled;
        bool animatorWasEnabled, rootColliderWasEnabled;
        bool initialized;
        ReactionProfile settings;
        DamageReceiver damage;
        GameObject poseRoot;
        Animator poseAnimator;
        Rigidbody hipsBody;
        Vector3 hipsUpAxis;
        Vector3 hipsRightAxis;
        float curlRollSide = 1f;
        InjuryPose injuryPose;
        ActorFallReflex fallReflex;
        public FallReflexPhase FallPhase => fallReflex != null ? fallReflex.Phase : FallReflexPhase.None;
        public bool HasBraceContact => fallReflex != null && fallReflex.TouchedWithHand;
        public void BeginLivingFall(Gelibolu.Combat.BodyRegion region) { fallReflex?.Begin(region); }
        public float GetLimbFunction(BodyRegion region)
        {
            if (damage == null) damage = GetComponent<DamageReceiver>();
            if (damage == null) return 1f;
            float threshold = settings != null ? Mathf.Max(.08f, settings.LegCollapseImpairment) : .18f;
            float impairment = damage.GetImpairment(region);
            if (region == BodyRegion.LeftShin || region == BodyRegion.RightShin)
                impairment = Mathf.Max(impairment, damage.GetImpairment(region == BodyRegion.LeftShin ? BodyRegion.LeftFoot : BodyRegion.RightFoot));
            return Mathf.Clamp01(1f - impairment / threshold);
        }
        readonly Dictionary<Transform, Transform> poseMap = new Dictionary<Transform, Transform>();

        void Awake() => Initialize();
        void OnEnable()
        {
            Initialize();
            IgnoreSelfCollisions(); // Reactivated pooled colliders must restore their collision pairs.
        }

        public void Initialize()
        {
            if (initialized && ReferenceEquals(boundBones, Bones) && boundAnimator == Animator) return;
            // Bones are bound at runtime; until then there is nothing to calibrate.
            if (IsPhysical || Bones == null || Bones.Length == 0) return;
            RestoreAnimatedOffsets();
            injuryPose?.ReleasePhysicalHands();
            DestroyPoseTarget();
            hipsBody = null;
            damage = GetComponent<DamageReceiver>();
            if (Animator == null) Animator = GetComponentInChildren<Animator>();
            damage?.ConfigureAnatomy(Animator, settings != null ? settings.AbdomenHeight : .48f);
            if (Hips == null && Animator != null && Animator.isHuman) Hips = Animator.GetBoneTransform(HumanBodyBones.Hips);
            if (Animator != null && Animator.isHuman && Animator.runtimeAnimatorController != null)
            { Animator.Rebind(); Animator.Update(0f); }
            ActorLimbAnatomy.Calibrate(Animator);
            var valid = new List<BoneState>();
            var bodies = new HashSet<Rigidbody>();
            foreach (PhysicalBone bone in Bones ?? Array.Empty<PhysicalBone>())
            {
                if (bone == null || bone.Body == null || !bodies.Add(bone.Body)) continue;
                if (bone.Transform == null) bone.Transform = bone.Body.transform;
                bone.Body.solverIterations = Mathf.Max(bone.Body.solverIterations, 12);
                bone.Body.solverVelocityIterations = Mathf.Max(bone.Body.solverVelocityIterations, 4);
                if (bone.Transform != bone.Body.transform)
                {
                    Debug.LogError("A physical bone must reference its Rigidbody's Transform.", this);
                    continue;
                }
                var state = new BoneState
                {
                    binding = bone,
                    initialPosition = bone.Transform.localPosition,
                    initialRotation = bone.Transform.localRotation,
                    physicalInterpolation = bone.Body.interpolation
                };
                if (bone.Joint != null)
                {
                    Vector3 right = bone.Joint.axis.normalized;
                    Vector3 forward = Vector3.Cross(right, bone.Joint.secondaryAxis).normalized;
                    if (right.sqrMagnitude < .5f || forward.sqrMagnitude < .5f)
                        state.jointSpace = Quaternion.identity;
                    else state.jointSpace = Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
                    state.initialRelativeRotation = RelativeRotation(bone.Body, bone.Joint.connectedBody);
                    bone.Joint.configuredInWorldSpace = false;
                    bone.Joint.rotationDriveMode = RotationDriveMode.Slerp;
                }
                valid.Add(state);
                if (bone.Transform == Hips || bone.Bone == HumanBodyBones.Hips) hipsBody = bone.Body;
            }
            states = valid.ToArray();
            // A body hit volume is never a movement controller capsule. Old
            // prefabs may have accidentally assigned their pelvis collider here.
            if (RootCollider != null && RootCollider.attachedRigidbody != null && bodies.Contains(RootCollider.attachedRigidbody))
                RootCollider = null;
            boundBones = Bones;
            boundAnimator = Animator;
            hipsUpAxis = Hips != null ? Quaternion.Inverse(Hips.rotation) * transform.up : Vector3.up;
            hipsRightAxis = Hips != null ? Quaternion.Inverse(Hips.rotation) * transform.right : Vector3.right;
            recoveryTorso = Animator != null && Animator.isHuman ? Animator.GetBoneTransform(HumanBodyBones.Chest) : Hips;
            if (recoveryTorso == null) recoveryTorso = Hips;
            torsoFrontAxis = recoveryTorso != null ? Quaternion.Inverse(recoveryTorso.rotation) * transform.forward : Vector3.forward;
            injuryPose = new InjuryPose(Animator, transform);
            initialized = true;
            fallReflex = new ActorFallReflex(this);
            IgnoreSelfCollisions();
            SetBodiesKinematic(true);
        }

        public void Configure(ReactionProfile profile)
        {
            settings = profile;
            if (damage == null) damage = GetComponent<DamageReceiver>();
            damage?.ConfigureAnatomy(Animator, profile != null ? profile.AbdomenHeight : .48f);
        }

        void IgnoreSelfCollisions()
        {
            if (states == null) return;
            var colliders = new List<Collider>();
            var regions = new Dictionary<Rigidbody, Gelibolu.Combat.BodyRegion>();
            foreach (var state in states)
            {
                regions[state.binding.Body] = state.binding.Region;
                foreach (var collider in state.binding.Body.GetComponentsInChildren<Collider>(true))
                    if (collider != null && collider.attachedRigidbody == state.binding.Body) colliders.Add(collider);
            }
            for (int i = 0; i < colliders.Count; i++)
            {
                if (RootCollider != null && colliders[i] != RootCollider)
                    Physics.IgnoreCollision(RootCollider, colliders[i]);
                for (int j = i + 1; j < colliders.Count; j++)
                {
                    bool barrier = regions.TryGetValue(colliders[i].attachedRigidbody, out var a)
                        && regions.TryGetValue(colliders[j].attachedRigidbody, out var b) && IsForearmCorePair(a, b);
                    Physics.IgnoreCollision(colliders[i], colliders[j], !barrier);
                }
            }
        }
        static bool IsForearmCorePair(Gelibolu.Combat.BodyRegion a, Gelibolu.Combat.BodyRegion b)
        {
            bool armA = a == Gelibolu.Combat.BodyRegion.LeftForearm || a == Gelibolu.Combat.BodyRegion.RightForearm;
            bool armB = b == Gelibolu.Combat.BodyRegion.LeftForearm || b == Gelibolu.Combat.BodyRegion.RightForearm;
            bool coreA = a == Gelibolu.Combat.BodyRegion.Torso || a == Gelibolu.Combat.BodyRegion.Pelvis;
            bool coreB = b == Gelibolu.Combat.BodyRegion.Torso || b == Gelibolu.Combat.BodyRegion.Pelvis;
            return armA && coreB || armB && coreA;
        }

        static Quaternion RelativeRotation(Rigidbody body, Rigidbody connected)
            => connected != null ? Quaternion.Inverse(connected.rotation) * body.rotation : body.rotation;

        public void SetRagdoll(bool value)
        {
            Initialize();
            if (states == null || IsPhysical == value) return;
            if (value)
            {
                CaptureAnimatedPose();
                injuryPose?.ForgetAnimated();
                foreach (var state in states) state.offsetApplied = false;
                animatorWasEnabled = Animator != null && Animator.enabled;
                if (Animator != null) Animator.enabled = false;
                rootColliderWasEnabled = RootCollider != null && RootCollider.enabled;
                if (RootCollider != null) RootCollider.enabled = false;
                suspendedBehaviours = DisableWhenPhysical != null ? (Behaviour[])DisableWhenPhysical.Clone() : Array.Empty<Behaviour>();
                suspendedEnabled = new bool[suspendedBehaviours.Length];
                for (int i = 0; i < suspendedEnabled.Length; i++)
                {
                    Behaviour behaviour = suspendedBehaviours[i];
                    if (behaviour == null || behaviour == this || behaviour == Animator
                        || behaviour is Gelibolu.Combat.DamageReceiver || behaviour is PhysicalReactionController || behaviour is ActorLocomotion)
                    {
                        suspendedBehaviours[i] = null;
                        continue;
                    }
                    suspendedEnabled[i] = behaviour.enabled;
                    behaviour.enabled = false;
                }
                IsPhysical = true;
                SetBodiesKinematic(false);
            }
            else
            {
                fallReflex?.Stop();
                injuryPose?.ReleasePhysicalHands();
                SetBodiesKinematic(true);
                foreach (var state in states)
                {
                    state.hasMotionSample = false;
                    state.inheritedVelocity = state.inheritedAngularVelocity = Vector3.zero;
                }
                IsPhysical = false;
                SetMuscleStrength(0f);
                if (Animator != null) Animator.enabled = animatorWasEnabled;
                if (RootCollider != null) RootCollider.enabled = rootColliderWasEnabled;
                for (int i = 0; i < (suspendedEnabled?.Length ?? 0); i++)
                    if (suspendedBehaviours[i] != null) suspendedBehaviours[i].enabled = suspendedEnabled[i];
            }
        }

        void SetBodiesKinematic(bool value)
        {
            foreach (var state in states)
            {
                Rigidbody body = state.binding.Body;
                if (body == null) continue;
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                body.isKinematic = value;
                // Interpolation must not overwrite animation/late procedural
                // transforms with the preceding kinematic physics pose.
                body.interpolation = value ? RigidbodyInterpolation.None : state.physicalInterpolation;
                body.useGravity = !value;
                body.detectCollisions = true;
                if (!value && state.hasMotionSample)
                {
                    // Continue the movement visible before the hit. A death
                    // should not first stop the body in mid stride.
                    body.linearVelocity = Vector3.ClampMagnitude(state.inheritedVelocity, 6f);
                    body.angularVelocity = Vector3.ClampMagnitude(state.inheritedAngularVelocity, body.maxAngularVelocity);
                }
            }
        }

        /// <summary>Rebuilds a transform-only target skeleton, never cloning gameplay scripts or colliders.</summary>
        public void CaptureAnimatedPose()
        {
            Initialize();
            if (Animator == null) return;
            injuryPose?.RestorePhysical();
            if (poseRoot == null)
            {
                poseMap.Clear();
                Transform copy = CopyTransforms(Animator.transform, null);
                poseRoot = copy.gameObject;
                poseRoot.name = Animator.name + " (Physical Pose Target)";
                poseAnimator = poseRoot.AddComponent<Animator>();
                poseAnimator.enabled = false;
                poseAnimator.avatar = Animator.avatar;
                poseAnimator.runtimeAnimatorController = Animator.runtimeAnimatorController;
                poseAnimator.applyRootMotion = false;
                poseAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                poseAnimator.fireEvents = false;
                injuryPose?.BindTargets(poseMap);
                foreach (var state in states)
                {
                    poseMap.TryGetValue(state.binding.Transform, out state.target);
                    if (state.binding.Joint != null && state.binding.Joint.connectedBody != null)
                        poseMap.TryGetValue(state.binding.Joint.connectedBody.transform, out state.connectedTarget);
                }
            }
            poseRoot.transform.SetPositionAndRotation(Animator.transform.position, Animator.transform.rotation);
            poseRoot.transform.localScale = Animator.transform.lossyScale;
            foreach (var pair in poseMap)
                // Wound/equipment attachments can be removed by a pooled-life
                // reset. Their optional proxy transforms never own a body.
                if (pair.Key != null && pair.Value != null && pair.Key != Animator.transform)
                {
                    pair.Value.localPosition = pair.Key.localPosition;
                    pair.Value.localRotation = pair.Key.localRotation;
                    pair.Value.localScale = pair.Key.localScale;
                }
            // ActorDefinition may replace animation between pooled lives while
            // keeping the same visual model and reusable physical target.
            if (poseAnimator.avatar != Animator.avatar) poseAnimator.avatar = Animator.avatar;
            if (poseAnimator.runtimeAnimatorController != Animator.runtimeAnimatorController)
                poseAnimator.runtimeAnimatorController = Animator.runtimeAnimatorController;
            if (poseAnimator.runtimeAnimatorController == null || FreezeTargetAnimation) return;
            poseAnimator.Rebind();
            foreach (AnimatorControllerParameter parameter in Animator.parameters)
            {
                switch (parameter.type)
                {
                    case AnimatorControllerParameterType.Float: poseAnimator.SetFloat(parameter.nameHash, Animator.GetFloat(parameter.nameHash)); break;
                    case AnimatorControllerParameterType.Int: poseAnimator.SetInteger(parameter.nameHash, Animator.GetInteger(parameter.nameHash)); break;
                    case AnimatorControllerParameterType.Bool: poseAnimator.SetBool(parameter.nameHash, Animator.GetBool(parameter.nameHash)); break;
                }
            }
            for (int i = 0; i < Animator.layerCount; i++)
            {
                AnimatorStateInfo state = Animator.GetCurrentAnimatorStateInfo(i);
                poseAnimator.SetLayerWeight(i, Animator.GetLayerWeight(i));
                if (state.fullPathHash != 0) poseAnimator.Play(state.fullPathHash, i, state.normalizedTime);
            }
            poseAnimator.Update(0f);
        }

        Transform CopyTransforms(Transform source, Transform parent)
        {
            var target = new GameObject(source.name) { hideFlags = HideFlags.HideAndDontSave }.transform;
            target.SetParent(parent, false);
            target.localPosition = source.localPosition;
            target.localRotation = source.localRotation;
            target.localScale = source.localScale;
            poseMap.Add(source, target);
            foreach (Transform child in source) CopyTransforms(child, target);
            return target;
        }

        public void SetMuscleStrength(float value)
        {
            MuscleStrength = float.IsFinite(value) ? Mathf.Clamp01(value) : 0f;
            if (MuscleStrength <= 0f) { fallReflex?.Stop(); injuryPose?.ReleasePhysicalHands(); }
            foreach (var state in states ?? Array.Empty<BoneState>())
            {
                if (state.binding.Joint == null) continue;
                bool reaching = injuryPose != null && injuryPose.Weight > 0f && injuryPose.Reaction != ProtectiveReaction.None
                    && state.binding.Region >= BodyRegion.LeftUpperArm && state.binding.Region <= BodyRegion.RightForearm;
                float multiplier = reaching && settings != null ? Mathf.Lerp(1f, settings.ReachingDriveMultiplier, injuryPose.Weight) : 1f;
                // A resting support arm must yield to the torso and the injured
                // leg. A rigid support target can lever the body over the knee.
                if (injuryPose != null && injuryPose.IsSupportArm(state.binding.Region)) multiplier = .3f;
                else if (reaching && injuryPose.Reaction == ProtectiveReaction.ClutchLeg
                    && fallReflex != null && fallReflex.Phase == FallReflexPhase.ProtectWound)
                    // The palm contact leads the clutch; orientation motors
                    // guide the elbow without pulling the hand off its wound.
                    multiplier *= .3f;
                if (state.binding.Region >= BodyRegion.LeftThigh && state.binding.Region <= BodyRegion.RightShin)
                {
                    float func = GetLimbFunction(state.binding.Region);
                    bool balancing = fallReflex == null || fallReflex.Phase == FallReflexPhase.RecoverBalance || fallReflex.Phase == FallReflexPhase.BraceImpact;
                    multiplier *= Mathf.Lerp(balancing ? .04f : .45f, 1f, func);
                }
                var drive = new JointDrive
                {
                    positionSpring = (settings != null ? settings.MuscleSpring : 220f) * MuscleStrength * multiplier,
                    positionDamper = (settings != null ? settings.MuscleDamper : 22f) * MuscleStrength,
                    maximumForce = (settings != null ? settings.MaximumMuscleForce : 140f) * MuscleStrength
                };
                state.binding.Joint.slerpDrive = drive;
            }
        }

        void FixedUpdate()
        {
            if (!IsPhysical || MuscleStrength <= 0f) return;
            fallReflex?.Tick(settings);
            injuryPose?.SetFallTask(fallReflex);
            injuryPose?.RestorePhysical();
            if (!FreezeTargetAnimation && poseAnimator != null && poseAnimator.runtimeAnimatorController != null) poseAnimator.Update(Time.fixedDeltaTime);
            // Follow the moving pelvis, including when the actor lies on a slope.
            if (Hips != null && poseRoot != null && poseMap.TryGetValue(Hips, out var targetHips))
            {
                poseRoot.transform.rotation = Hips.rotation * Quaternion.Inverse(targetHips.rotation) * poseRoot.transform.rotation;
                poseRoot.transform.position += Hips.position - targetHips.position;
            }
            injuryPose?.Apply(true, settings);
            injuryPose?.FollowPhysicalHands(Time.fixedDeltaTime);
            injuryPose?.DrivePhysicalHands(settings);
            foreach (var state in states)
            {
                ConfigurableJoint joint = state.binding.Joint;
                if (joint == null || state.target == null) continue;
                Quaternion target = state.connectedTarget != null
                    ? Quaternion.Inverse(state.connectedTarget.rotation) * state.target.rotation : state.target.rotation;
                Quaternion desired = Quaternion.Inverse(state.jointSpace) * Quaternion.Inverse(target)
                    * state.initialRelativeRotation * state.jointSpace;
                // Do not feed a moving wound's IK corrections straight back
                // into the arm drives at full gain on every contact tick.
                bool protectiveArm = injuryPose != null && injuryPose.Weight > 0f
                    && state.binding.Region >= BodyRegion.LeftUpperArm && state.binding.Region <= BodyRegion.RightForearm;
                joint.targetRotation = protectiveArm
                    ? Quaternion.Slerp(joint.targetRotation, desired, 1f - Mathf.Exp(-Time.fixedDeltaTime / .1f)) : desired;
            }
            bool tryingToBalance = fallReflex != null && fallReflex.Phase == FallReflexPhase.RecoverBalance;
            if (hipsBody != null && settings != null && (injuryPose == null || injuryPose.Reaction == ProtectiveReaction.None || tryingToBalance))
            {
                Vector3 up = hipsBody.rotation * hipsUpAxis;
                Vector3 torque = Vector3.Cross(up, transform.up) * settings.BalanceTorque
                    - hipsBody.angularVelocity * settings.BalanceAngularDamping;
                hipsBody.AddTorque(Vector3.ClampMagnitude(torque, settings.MaximumBalanceTorque) * MuscleStrength, ForceMode.Force);
            }
            else if (hipsBody != null && settings != null && injuryPose != null
                && (injuryPose.Reaction == ProtectiveReaction.CurlAbdomen || injuryPose.Reaction == ProtectiveReaction.GuardChest))
            {
                Vector3 rollAxis = hipsBody.rotation * hipsUpAxis;
                float agony = curlRollSide * (.7f + .3f * Mathf.Sin(Time.time * 2.2f));
                Vector3 side = hipsBody.rotation * hipsRightAxis * agony;
                float correction = Vector3.Dot(Vector3.Cross(side, Vector3.up), rollAxis);
                float torque = correction * settings.CurlRollTorque - Vector3.Dot(hipsBody.angularVelocity, rollAxis) * 4f;
                hipsBody.AddTorque(rollAxis * Mathf.Clamp(torque, -settings.CurlRollTorque, settings.CurlRollTorque)
                    * injuryPose.Weight, ForceMode.Force);
            }
        }

        public void SetProtection(ProtectiveReaction reaction, BodyRegion region, Transform anchor, Vector3 localPoint,
            Vector3 localNormal, float weight, float leftArmCapacity = 1f, float rightArmCapacity = 1f)
        {
            Initialize();
            injuryPose?.Set(reaction, region, anchor, localPoint, localNormal, weight, leftArmCapacity, rightArmCapacity);
        }

        public bool IsAbdominalHit(Vector3 point)
        {
            if (Animator == null || !Animator.isHuman || Hips == null) return false;
            Transform head = Animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return false;
            Vector3 axis = head.position - Hips.position;
            float height = Vector3.Dot(point - Hips.position, axis) / Mathf.Max(.0001f, axis.sqrMagnitude);
            return height <= (settings != null ? settings.AbdomenHeight : .48f);
        }

        public void AddAbdominalFallBias(Vector3 hitPoint)
        {
            if (!IsPhysical || hipsBody == null || settings == null || !Finite(hitPoint)) return;
            float side = Vector3.Dot(hitPoint - Hips.position, transform.right) >= 0f ? 1f : -1f;
            curlRollSide = side;
            hipsBody.AddTorque(transform.forward * side * Mathf.Clamp(settings.AbdomenSideFallImpulse, 0f, 8f), ForceMode.Impulse);
        }

        public Rigidbody FindBody(Gelibolu.Combat.BodyRegion region, Vector3 point)
        {
            Initialize();
            region = region.PhysicalRegion();
            Rigidbody closest = null; float distance = float.PositiveInfinity;
            foreach (var state in states)
            {
                if (state.binding.Region == region) return state.binding.Body;
                float candidate = (state.binding.Body.worldCenterOfMass - point).sqrMagnitude;
                if (candidate < distance) { distance = candidate; closest = state.binding.Body; }
            }
            return closest;
        }

        public void ApplyImpulse(Rigidbody body, Vector3 impulse, Vector3 point)
        {
            if (!IsPhysical || body == null || !Finite(impulse) || !Finite(point)) return;
            bool bound = false;
            foreach (var state in states) if (state.binding.Body == body) { bound = true; break; }
            if (!bound) return;
            if (settings != null && impulse.y > 0f)
                impulse.y = Mathf.Min(impulse.y, Mathf.Max(0f, settings.MaximumUpwardSpeed - body.linearVelocity.y) * body.mass);
            body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
        }

        public void AddAnimatedImpulse(Rigidbody body, Vector3 direction, float angularKick)
        {
            if (IsPhysical || body == null || !Finite(direction) || !float.IsFinite(angularKick)) return;
            bool isStumbling = Locomotion != null && Locomotion.Reactions != null && Locomotion.Reactions.IsStumbling;
            foreach (var state in states)
            {
                if (state.binding.Body != body) continue;
                BoneState targetState = state;
                if (!isStumbling && state.binding.Region >= BodyRegion.LeftThigh && state.binding.Region <= BodyRegion.RightFoot)
                {
                    foreach (var s in states)
                        if (s.binding.Region == BodyRegion.Torso) { targetState = s; break; }
                }
                Vector3 axis = Vector3.Cross(transform.up, direction);
                if (axis.sqrMagnitude < .0001f) axis = transform.right;
                targetState.angularVelocity = Vector3.ClampMagnitude(targetState.angularVelocity
                    + targetState.binding.Transform.InverseTransformDirection(axis.normalized) * angularKick, 1200f);
                break;
            }
        }

        void Update()
        {
            if (IsPhysical) return;
            RestoreAnimatedOffsets();
            PoseRestored?.Invoke();
        }

        /// <summary>Puts the bones where they were last drawn, outside LateUpdate; undo with HidePose.</summary>
        public void ShowPose()
        {
            if (!IsPhysical) PoseReady?.Invoke();
        }

        public void HidePose()
        {
            if (!IsPhysical) PoseRestored?.Invoke();
        }

        internal void RestoreAnimatedOffsets()
        {
            injuryPose?.RestoreAnimated();
            foreach (var state in states ?? Array.Empty<BoneState>())
                if (state.offsetApplied && state.binding.Transform != null)
                {
                    state.binding.Transform.localRotation = state.animatedRotation;
                    state.offsetApplied = false;
                }
        }

        void LateUpdate()
        {
            if (IsPhysical || states == null) return;
            PoseReady?.Invoke();
            // Fırlatılan düşman hiç yara almadan da yere düşer; kalkarken o da kalkış duruşunu göstermeli
            bool isGettingUp = Locomotion != null && (Locomotion.IsRecovering || Locomotion.IsReleasing);
            if (damage != null && !damage.HasReceivedHit && !isGettingUp)
            {
                SampleMotion(); // An unharmed actor costs nothing more than this.
                return;
            }
            Locomotion?.EvaluatePose();
            float dt = Mathf.Min(.05f, Mathf.Max(0f, Time.deltaTime));
            float spring = settings != null ? settings.FlinchSpring : 95f;
            float damping = settings != null ? settings.FlinchDamping : 19f;
            float limit = settings != null ? settings.MaximumFlinchAngle : 24f;
            // Bounded substeps keep a heavy frame from injecting spring energy.
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / .01f));
            float step = dt / steps;
            injuryPose?.SaveAnimated();
            bool isStumbling = Locomotion != null && Locomotion.Reactions != null && Locomotion.Reactions.IsStumbling;
            foreach (var state in states)
            {
                for (int i = 0; i < steps; i++)
                {
                    state.angularVelocity += (-state.angle * spring - state.angularVelocity * damping) * step;
                    state.angle = Vector3.ClampMagnitude(state.angle + state.angularVelocity * step, limit);
                }
                state.animatedRotation = state.binding.Transform.localRotation;
                bool isLeg = state.binding.Region >= BodyRegion.LeftThigh && state.binding.Region <= BodyRegion.RightFoot;
                if (isStumbling || !isLeg)
                    state.binding.Transform.localRotation = state.animatedRotation * Quaternion.Euler(state.angle);
                state.offsetApplied = true;
            }
            Locomotion?.ApplyPresentation();
            injuryPose?.Apply(false, settings);
            SampleMotion();
        }

        void SampleMotion()
        {
            float motionDelta = Time.deltaTime;
            foreach (var state in states)
            {
                Transform bone = state.binding.Transform;
                if (motionDelta > .00001f && state.hasMotionSample)
                {
                    state.inheritedVelocity = (bone.position - state.previousPosition) / motionDelta;
                    Quaternion delta = bone.rotation * Quaternion.Inverse(state.previousRotation);
                    if (delta.w < 0f) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
                    delta.ToAngleAxis(out float angle, out Vector3 axis);
                    state.inheritedAngularVelocity = Finite(axis) ? axis * (angle * Mathf.Deg2Rad / motionDelta) : Vector3.zero;
                }
                state.previousPosition = bone.position; state.previousRotation = bone.rotation;
                state.hasMotionSample = motionDelta > .00001f;
            }
        }

        /// <summary>Leaves the body in its current pose and stops all physics on it.</summary>
        public void Freeze()
        {
            enabled = false; // Also releases the hands and muscles.
            foreach (var state in states ?? Array.Empty<BoneState>())
            {
                Rigidbody body = state.binding.Body;
                if (body == null) continue;
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                body.interpolation = RigidbodyInterpolation.None;
                body.isKinematic = true;
                body.detectCollisions = false;
            }
        }

        /// <summary>Manual respawn/reset, not an automatic get-up animation.</summary>
        public void ResetRig()
        {
            Initialize();
            if (states == null) return;
            RestoreAnimatedOffsets();
            SetRagdoll(false);
            injuryPose?.ResetAnimated();
            injuryPose?.Set(ProtectiveReaction.None, BodyRegion.Torso, null, Vector3.zero, Vector3.zero, 0f, 1f, 1f);
            foreach (var state in states)
            {
                state.binding.Transform.SetLocalPositionAndRotation(state.initialPosition, state.initialRotation);
                state.angle = state.angularVelocity = Vector3.zero;
                state.inheritedVelocity = state.inheritedAngularVelocity = Vector3.zero;
                state.hasMotionSample = false;
            }
            // Rebinding would cut the constraints of an Animation Rigging setup loose.
            if (Animator != null && Animator.enabled && Animator.runtimeAnimatorController != null
                && Animator.GetComponent<UnityEngine.Animations.Rigging.RigBuilder>() == null)
            {
                Animator.Rebind(); Animator.Update(0f);
            }
            Physics.SyncTransforms();
        }

        static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

        void OnDisable()
        {
            RestoreAnimatedOffsets();
            injuryPose?.Set(ProtectiveReaction.None, BodyRegion.Torso, null, Vector3.zero, Vector3.zero, 0f, 1f, 1f);
            SetMuscleStrength(0f);
        }

        void DestroyPoseTarget()
        {
            if (poseRoot == null) return;
            if (Application.isPlaying) Destroy(poseRoot);
            else DestroyImmediate(poseRoot);
            poseRoot = null;
            poseAnimator = null;
            poseMap.Clear();
        }

        void OnDestroy() => DestroyPoseTarget();
    }
}
