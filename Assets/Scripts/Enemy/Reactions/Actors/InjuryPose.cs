using System.Collections.Generic;
using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    // Rotates rigid humanoid bones only. The same solver shapes the animated
    // skeleton and the separate joint target; it never teleports dynamic bones.
    internal sealed class InjuryPose
    {
        sealed class Skeleton
        {
            public readonly Transform[] bones = new Transform[(int)HumanBodyBones.LastBone];
            public readonly Quaternion[] baseline = new Quaternion[(int)HumanBodyBones.LastBone];
            public Vector3 hipsLocalPosition;
            public bool saved;
            public Transform Get(HumanBodyBones bone) => bones[(int)bone];
            public void Save()
            {
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null) baseline[i] = bones[i].localRotation;
                if (bones[(int)HumanBodyBones.Hips] != null)
                    hipsLocalPosition = bones[(int)HumanBodyBones.Hips].localPosition;
                saved = true;
            }
            public void Restore()
            {
                if (!saved) return;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null) bones[i].localRotation = baseline[i];
                if (bones[(int)HumanBodyBones.Hips] != null)
                    bones[(int)HumanBodyBones.Hips].localPosition = hipsLocalPosition;
                saved = false;
            }
        }

        readonly Skeleton animated = new Skeleton(), physical = new Skeleton();
        readonly Quaternion[] initialRotations = new Quaternion[(int)HumanBodyBones.LastBone];
        readonly Vector3 hipsRight, hipsUp, hipsForward;
        readonly Vector3 leftElbowAxis, rightElbowAxis;
        public ProtectiveReaction Reaction { get; private set; }
        public BodyRegion Region { get; private set; }
        public float Weight { get; private set; }
        public bool HasHumanoid { get; }
        Transform wound;
        Rigidbody woundBody;
        readonly Rigidbody leftForearm, rightForearm;
        readonly CapsuleCollider[] torsoColliders = new CapsuleCollider[4];
        readonly Vector3[] safetyStart = new Vector3[4], safetyEnd = new Vector3[4];
        readonly float[] safetyRadius = new float[4];
        readonly Vector3[] previousPoles = new Vector3[4];
        readonly bool[] poleSaved = new bool[4];
        readonly ActorLimbAnatomy anatomy;
        readonly ActorGrounding grounding;
        readonly ActorInjuryGrounding injuryGrounding;
        readonly PhysicalReactionController reactions;
        readonly ActorStaggerSteps staggerSteps;
        readonly StandingHitPose hitPose;
        public ArmReach Arms { get; }
        readonly Transform actor;
        float standingPoseTime, standingPoseDelta;
        int standingPoseSequence = -1;
        bool standingPrimaryLeft;
        float swayAngle, swayVelocity, pitchAngle, pitchVelocity;
        readonly Quaternion[] standingArms = new Quaternion[4];
        readonly bool[] standingArmSaved = new bool[2];
        public int StumbleSteps => staggerSteps != null ? staggerSteps.Steps : 0;
        public float StumbleFootError => staggerSteps != null ? staggerSteps.FootError : 0f;
        public Vector3 StumbleSupportAcceleration => staggerSteps != null ? staggerSteps.SupportAcceleration : Vector3.zero;
        public float StumbleSupportLoad => staggerSteps != null ? staggerSteps.SupportLoad : 0f;
        public int StumbleContactMask => staggerSteps != null ? staggerSteps.ContactMask : 0;
        public bool StumbleLastContactLeft => staggerSteps != null && staggerSteps.LastContactLeft;
        public Vector3 StumbleBalanceDirection => staggerSteps != null ? staggerSteps.BalanceDirection : Vector3.zero;
        public float StumbleBalanceDemand => staggerSteps != null ? staggerSteps.BalanceDemand : 0f;
        public float StumbleRecoveryEffort => staggerSteps != null ? staggerSteps.RecoveryEffort : 0f;
        public float StumbleSupportFailure => staggerSteps != null ? staggerSteps.SupportFailure : 0f;
        public float StumbleSupportSide => staggerSteps != null ? staggerSteps.SupportSide : 0f;
        public void CaptureStandingStumble()
        {
            staggerSteps?.Capture();
            standingPoseSequence = -1;
            for (int side = 0; side < 2; side++)
            {
                var upper = animated.Get(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = animated.Get(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                standingArmSaved[side] = upper != null && lower != null;
                if (!standingArmSaved[side]) continue;
                standingArms[side * 2] = upper.localRotation; standingArms[side * 2 + 1] = lower.localRotation;
            }
        }
        ActorFallReflex fallTask;
        bool clutchHandSelected, clutchLeft;
        bool Bracing => fallTask != null && fallTask.Weight > .001f && fallTask.Phase != FallReflexPhase.None;
        bool Supporting => fallTask != null && fallTask.Phase == FallReflexPhase.ProtectWound && Reaction == ProtectiveReaction.ClutchLeg;
        public bool IsSupportArm(BodyRegion region)
        {
            if (!Supporting) return false;
            bool primaryLeft = ClutchHandLeft();
            return primaryLeft ? region == BodyRegion.RightUpperArm || region == BodyRegion.RightForearm
                : region == BodyRegion.LeftUpperArm || region == BodyRegion.LeftForearm;
        }
        public void SetFallTask(ActorFallReflex task) => fallTask = task;
        Vector3 woundPoint, woundNormal;
        float leftArmCapacity = 1f, rightArmCapacity = 1f;

        public InjuryPose(Animator animator, Transform actor)
        {
            this.actor = actor;
            HasHumanoid = animator != null && animator.avatar != null && animator.avatar.isValid && animator.isHuman;
            if (!HasHumanoid) return;
            reactions = actor.GetComponent<PhysicalReactionController>();
            anatomy = new ActorLimbAnatomy(animator);
            for (int i = 0; i < animated.bones.Length; i++)
            {
                animated.bones[i] = animator.GetBoneTransform((HumanBodyBones)i);
                if (animated.bones[i] != null) initialRotations[i] = animated.bones[i].localRotation;
            }
            Transform hips = animated.Get(HumanBodyBones.Hips);
            Quaternion inverse = hips != null ? Quaternion.Inverse(hips.rotation) : Quaternion.identity;
            hipsRight = inverse * actor.right;
            hipsUp = inverse * actor.up;
            hipsForward = inverse * actor.forward;
            leftElbowAxis = ElbowAxis(animated.Get(HumanBodyBones.LeftLowerArm));
            rightElbowAxis = ElbowAxis(animated.Get(HumanBodyBones.RightLowerArm));
            leftForearm = animated.Get(HumanBodyBones.LeftLowerArm)?.GetComponent<Rigidbody>();
            rightForearm = animated.Get(HumanBodyBones.RightLowerArm)?.GetComponent<Rigidbody>();
            for (int i = 0; i < TorsoBones.Length; i++)
                torsoColliders[i] = animated.Get(TorsoBones[i])?.GetComponent<CapsuleCollider>();
            grounding = new ActorGrounding(animator, actor, anatomy);
            injuryGrounding = new ActorInjuryGrounding(animator, actor);
            staggerSteps = new ActorStaggerSteps(animator, actor, anatomy, reactions);
            Arms = new ArmReach(animated.bones, anatomy);
            hitPose = new StandingHitPose(actor, animated.bones, Arms, reactions);
        }

        static Vector3 ElbowAxis(Transform elbow)
        {
            var joint = elbow != null ? elbow.GetComponent<ConfigurableJoint>() : null;
            return joint != null ? joint.axis : Vector3.right;
        }

        public void BindTargets(Dictionary<Transform, Transform> map)
        {
            for (int i = 0; i < animated.bones.Length; i++)
                if (animated.bones[i] != null) map.TryGetValue(animated.bones[i], out physical.bones[i]);
        }

        public void Set(ProtectiveReaction reaction, BodyRegion region, Transform anchor, Vector3 localPoint,
            Vector3 localNormal, float weight, float leftCapacity, float rightCapacity)
        {
            if (Reaction != reaction || Region != region || wound != anchor)
            {
                System.Array.Clear(poleSaved, 0, poleSaved.Length);
                clutchHandSelected = false;
                ReleasePhysicalHands();
            }
            Reaction = reaction; Region = region;
            if (wound != anchor) woundBody = anchor != null ? anchor.GetComponentInParent<Rigidbody>() : null;
            wound = anchor;
            woundPoint = localPoint; woundNormal = localNormal;
            Weight = Mathf.Clamp01(weight);
            if ((Weight <= 0f || reaction == ProtectiveReaction.None) && !Bracing) ReleasePhysicalHands();
            leftArmCapacity = Mathf.Clamp01(leftCapacity); rightArmCapacity = Mathf.Clamp01(rightCapacity);
        }

        public void SaveAnimated() => animated.Save();
        public void RestoreAnimated() => animated.Restore();
        public void ForgetAnimated() => animated.saved = false;
        public void RestorePhysical() => physical.Restore();
        public void ResetAnimated()
        {
            grounding?.Reset();
            staggerSteps?.Reset();
            hitPose?.Reset();
            animated.Restore();
            for (int i = 0; i < animated.bones.Length; i++)
                if (animated.bones[i] != null) animated.bones[i].localRotation = initialRotations[i];
        }

        public Vector3 WorldWound => wound != null ? wound.TransformPoint(woundPoint) : Vector3.zero;
        Vector3 PalmGoal(ReactionProfile settings)
        {
            return WorldWound + wound.TransformDirection(woundNormal).normalized * settings.HandSurfaceOffset;
        }
        bool ClutchHandLeft()
        {
            bool left = Region.IsLeftLeg();
            if (clutchHandSelected && (clutchLeft ? leftArmCapacity : rightArmCapacity) >= .2f) return clutchLeft;
            if (leftArmCapacity < .2f) left = false;
            else if (rightArmCapacity < .2f) left = true;
            else if (fallTask != null && fallTask.Phase == FallReflexPhase.ProtectWound && fallTask.Weight < .05f)
            {
                // The lower arm can be pinned beneath a side-lying torso.
                // Choose the free upper arm once landing has settled, then
                // keep that choice stable instead of swapping hands each tick.
                var leftShoulder = animated.Get(HumanBodyBones.LeftUpperArm);
                var rightShoulder = animated.Get(HumanBodyBones.RightUpperArm);
                float tilt = leftShoulder.position.y - rightShoulder.position.y;
                if (Mathf.Abs(tilt) > .1f) left = tilt > 0f;
            }
            if (fallTask == null || fallTask.Phase == FallReflexPhase.ProtectWound && fallTask.Weight < .05f)
            { clutchHandSelected = true; clutchLeft = left; }
            return left;
        }
        public Transform Hand(bool left) => animated.Get(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);

        public void CaptureRecovery() => grounding?.Capture();
        public void SupportInjuredFeet(int mask, float speed, float left, float right)
        {
            if (reactions != null && reactions.IsStumbling) return; // Standing reflex owns its planted contacts.
            // A trunk casualty also needs planted feet beneath its lowered hips.
            float trunk = reactions != null && reactions.IsTrunkStumbling ? reactions.TrunkStumbleWeight * .1f : 0f;
            injuryGrounding?.Solve(mask, speed, Mathf.Max(left, trunk), Mathf.Max(right, trunk));
        }
        public void BeginRecovery(int mask) => grounding?.Begin(mask);
        public bool RecoveryUnsafe => grounding != null && grounding.Unsafe;
        public float RecoveryFootError => grounding != null ? grounding.FootError : 0f;
        public float RecoveryFloorCorrection => grounding != null ? grounding.FloorCorrection : 0f;
        public int RecoverySupports => grounding != null ? grounding.Supports : 0;
        public string RecoveryFailure => grounding != null ? grounding.Failure : null;
        public string RecoveryFloorPart => grounding != null ? grounding.FloorPart : null;
        public void ClipRecovery(float blend) => grounding?.ClipRecovery(blend);
        public void UnarmedRecovery(Transform actor, float settle, float kneel, float stand, bool leftInjured)
        {
            if (grounding == null) return;
            grounding.Recovery(settle, kneel, stand, leftInjured);
            float torsoLean = Mathf.Lerp(Mathf.Lerp(52f, 26f, Mathf.SmoothStep(0f, 1f, kneel)), 0f, Mathf.SmoothStep(0f, 1f, stand))
                * .65f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, 1f, settle));
            Bend(animated.Get(HumanBodyBones.Spine), actor.right, torsoLean * .5f);
            Bend(animated.Get(HumanBodyBones.Chest), actor.right, torsoLean * .5f);
            Reach(animated, true, grounding.LeftPalm, Vector3.up, actor.right, Vector3.up, actor.forward, grounding.HandWeight, true, true);
            Reach(animated, false, grounding.RightPalm, Vector3.up, actor.right, Vector3.up, actor.forward, grounding.HandWeight, true, true);
            // Contact correction is the final operation: another arm IK pass
            // afterward can put an elbow straight back below the floor.
            for (int pass = 0; pass < 6 && grounding.CorrectFloor(); pass++) { }
            grounding.ValidateRecovery();
        }

        public void FollowPhysicalHands(float deltaTime)
        {
            if (!Bracing && (Weight <= 0f || Reaction == ProtectiveReaction.None)) return;
            FollowHand(HumanBodyBones.LeftHand, deltaTime);
            FollowHand(HumanBodyBones.RightHand, deltaTime);
        }

        public void DrivePhysicalHands(ReactionProfile settings)
        {
            if (settings != null && Bracing)
            {
                DriveHand(true, leftForearm, leftArmCapacity, settings, true);
                DriveHand(false, rightForearm, rightArmCapacity, settings, true);
                return;
            }
            if (settings == null || Weight <= 0f || Reaction == ProtectiveReaction.None || woundBody == null || woundBody.isKinematic) return;
            bool leftWound = Region == BodyRegion.LeftUpperArm || Region == BodyRegion.LeftForearm;
            bool leg = Reaction == ProtectiveReaction.ClutchLeg;
            bool primaryLeft = ClutchHandLeft();
            if ((!leg || primaryLeft) && (Reaction != ProtectiveReaction.GuardArm || !leftWound)) DriveHand(true, leftForearm, leftArmCapacity, settings);
            else ReleaseHand(0);
            if ((!leg || !primaryLeft) && (Reaction != ProtectiveReaction.GuardArm || leftWound)) DriveHand(false, rightForearm, rightArmCapacity, settings);
            else ReleaseHand(1);
        }

        readonly ConfigurableJoint[] handContacts = new ConfigurableJoint[2];
        void DriveHand(bool left, Rigidbody forearm, float capacity, ReactionProfile settings, bool brace = false, bool support = false)
        {
            int side = left ? 0 : 1;
            Transform hand = Hand(left);
            Rigidbody anchorBody = brace || support ? fallTask.Chest : woundBody;
            if (hand == null || forearm == null || anchorBody == null || forearm.isKinematic || forearm == anchorBody || capacity <= 0f) { ReleaseHand(side); return; }
            Transform finger = animated.Get(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Vector3 palm = finger != null ? Vector3.Lerp(hand.position, finger.position, .45f) : hand.position;
            Vector3 goal = brace || support ? (left ? fallTask.LeftGoal : fallTask.RightGoal)
                : PalmGoal(settings);
            if (brace && wound != null) goal = Vector3.Lerp(PalmGoal(settings), goal, fallTask.Weight);
            if (Reaction != ProtectiveReaction.ClutchLeg) goal = OutsideTorso(animated, goal, (hand.position - anchorBody.worldCenterOfMass).normalized, .035f);
            var contact = handContacts[side];
            if (contact == null)
            {
                contact = forearm.gameObject.AddComponent<ConfigurableJoint>();
                contact.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
                contact.autoConfigureConnectedAnchor = false;
                contact.xMotion = contact.yMotion = contact.zMotion = ConfigurableJointMotion.Free;
                contact.angularXMotion = contact.angularYMotion = contact.angularZMotion = ConfigurableJointMotion.Free;
                contact.enableCollision = true;
                handContacts[side] = contact;
            }
            if (contact.connectedBody != anchorBody) contact.connectedBody = anchorBody;
            contact.anchor = forearm.transform.InverseTransformPoint(palm);
            contact.connectedAnchor = anchorBody.transform.InverseTransformPoint(goal);
            contact.targetPosition = contact.targetVelocity = Vector3.zero;
            float strength = (brace ? Mathf.Max(Weight, fallTask.Weight) : Weight) * capacity * (support ? .4f : 1f);
            float contactStiffness = !brace && !support && Reaction == ProtectiveReaction.ClutchLeg ? 2f : 1f;
            var drive = new JointDrive {
                positionSpring = settings.HandReachSpring * strength * contactStiffness,
                positionDamper = settings.HandReachDamping * strength * Mathf.Sqrt(contactStiffness),
                maximumForce = settings.MaximumHandReachForce * strength * (contactStiffness > 1f ? 1.25f : 1f)
            };
            contact.xDrive = contact.yDrive = contact.zDrive = drive;
        }

        public void ReleasePhysicalHands() { ReleaseHand(0); ReleaseHand(1); }
        void ReleaseHand(int side)
        {
            var contact = handContacts[side];
            if (contact == null) return;
            // Destroy is deferred; remove drive forces immediately on death/reset.
            contact.xDrive = contact.yDrive = contact.zDrive = new JointDrive();
            if (Application.isPlaying) Object.Destroy(contact); else Object.DestroyImmediate(contact);
            handContacts[side] = null;
        }
        void FollowHand(HumanBodyBones bone, float deltaTime)
        {
            Transform visible = animated.Get(bone), target = physical.Get(bone);
            // Hands without bodies are leaf presentation transforms. Never
            // rotate a custom dynamic hand or a parent of a dynamic finger.
            if (visible == null || target == null || visible.GetComponentInChildren<Rigidbody>() != null) return;
            visible.localRotation = Quaternion.RotateTowards(visible.localRotation, target.localRotation, 240f * deltaTime);
        }

        public void Apply(bool proxy, ReactionProfile settings)
        {
            if (!HasHumanoid || settings == null || (!Bracing && (Reaction == ProtectiveReaction.None || Weight <= 0f || wound == null)))
            {
                if (!proxy) hitPose?.Reset();
                return;
            }
            Skeleton skeleton = proxy ? physical : animated;
            Transform hips = skeleton.Get(HumanBodyBones.Hips);
            if (hips == null) return;
            if (!proxy && !Bracing && reactions != null)
            {
                hitPose.Apply(Region, WorldWound, Weight, settings,
                    () => { if (reactions.IsStumbling) staggerSteps?.Solve(settings); });
                return;
            }
            if (proxy) skeleton.Save();
            bool standing = !proxy && reactions != null && reactions.IsStumbling;
            if (standing) ApplyStandingStumble(skeleton, settings);
            Vector3 right = hips.rotation * hipsRight, up = hips.rotation * hipsUp, forward = hips.rotation * hipsForward;
            float handWeightScale = Mathf.Clamp01(settings.PainHandWeight);
            float flinchScale = Mathf.Clamp(settings.FlinchIntensity, 0f, 3f);
            if (!proxy && Reaction == ProtectiveReaction.ClutchLeg)
            {
                // First try to keep balance with spread arms, then reflexively grab the wounded segment.
                float painReflex = standing ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.06f, .32f, reactions.StumbleElapsed))
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.2f, .8f, Weight));
                if (!standing)
                {
                    Bend(skeleton.Get(HumanBodyBones.Spine), right, Mathf.Lerp(4f, 11f, painReflex) * Weight * flinchScale);
                    Bend(skeleton.Get(HumanBodyBones.Head), right, Mathf.Lerp(2f, -6f, painReflex) * Weight * flinchScale);
                }
                if (reactions != null && reactions.IsStumbling) staggerSteps?.Solve(settings);
                bool left = Region.IsLeftLeg();
                bool shinHit = Region == BodyRegion.LeftShin || Region == BodyRegion.RightShin || Region.IsFoot();
                var targetBone = skeleton.Get(left
                    ? (shinHit ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.LeftUpperLeg)
                    : (shinHit ? HumanBodyBones.RightLowerLeg : HumanBodyBones.RightUpperLeg));
                var primaryShoulder = skeleton.Get(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var oppositeShoulder = skeleton.Get(left ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
                float demand = standing ? staggerSteps.BalanceDemand : .4f;
                Vector3 balanceGoal = primaryShoulder.position + right * (left ? -.3f : .3f) - up * .24f + forward * .22f;
                Vector3 painGoal = targetBone.position - up * .1f + forward * .12f;
                Reach(skeleton, left, Vector3.Lerp(balanceGoal, painGoal, painReflex * .75f), forward, right, up, forward, Weight * .68f * handWeightScale, true);
                Reach(skeleton, !left, oppositeShoulder.position + right * (left ? .22f + demand * .22f : -.22f - demand * .22f)
                    - up * .28f + forward * .2f, (forward - up * .45f).normalized,
                    right, up, forward, Weight * .8f * (standing ? Mathf.Max(.45f, handWeightScale) : handWeightScale), true);
                return;
            }
            if (Bracing)
            {
                Vector3 left = fallTask.LeftGoal, rightGoal = fallTask.RightGoal;
                if (wound != null)
                {
                    Vector3 guard = PalmGoal(settings);
                    left = Vector3.Lerp(guard, left, fallTask.Weight); rightGoal = Vector3.Lerp(guard, rightGoal, fallTask.Weight);
                }
                if (proxy)
                {
                    Transform source = animated.Get(HumanBodyBones.Chest) ?? animated.Get(HumanBodyBones.Spine);
                    Transform destination = physical.Get(HumanBodyBones.Chest) ?? physical.Get(HumanBodyBones.Spine);
                    if (source != null && destination != null)
                    { left = destination.TransformPoint(source.InverseTransformPoint(left)); rightGoal = destination.TransformPoint(source.InverseTransformPoint(rightGoal)); }
                    if (fallTask.Phase == FallReflexPhase.RecoverBalance)
                    {
                        bool side = fallTask.StepLeft;
                        anatomy.Solve(side ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg,
                            side ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg,
                            skeleton.Get(side ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg),
                            skeleton.Get(side ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg),
                            skeleton.Get(side ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot), fallTask.StepGoal, forward, .45f);
                    }
                }
                Reach(skeleton, true, left, Vector3.up, right, up, forward, Mathf.Max(Weight, fallTask.Weight) * leftArmCapacity, true, true);
                Reach(skeleton, false, rightGoal, Vector3.up, right, up, forward, Mathf.Max(Weight, fallTask.Weight) * rightArmCapacity, true, true);
                return;
            }
            float agony = Mathf.Sin(Time.time * 2.5f), slowAgony = Mathf.Sin(Time.time * 1.5f);
            bool trunkAgony = Reaction == ProtectiveReaction.CurlAbdomen || Reaction == ProtectiveReaction.GuardChest;
            float curl = Reaction == ProtectiveReaction.CurlAbdomen ? settings.AbdomenCurlAngle
                : Reaction == ProtectiveReaction.ClutchLeg ? 38f : Reaction == ProtectiveReaction.GuardChest ? (proxy ? 34f : 14f) : 4f;
            if (proxy && trunkAgony) curl *= 1f + .18f * agony;
            if (!proxy && (Reaction == ProtectiveReaction.CurlAbdomen || Reaction == ProtectiveReaction.ClutchLeg)) curl *= .4f;
            Vector3 curlAxis = right;
            if (!proxy && trunkAgony)
            {
                Vector3 towardWound = Vector3.ProjectOnPlane(WorldWound - hips.position, up).normalized;
                if (towardWound.sqrMagnitude > .5f) curlAxis = Vector3.Cross(up, towardWound).normalized;
            }
            if (!standing)
            {
                float torsoScale = proxy ? 1f : flinchScale;
                Bend(skeleton.Get(HumanBodyBones.Spine), curlAxis, curl * .55f * Weight * torsoScale);
                if (proxy && trunkAgony) Bend(skeleton.Get(HumanBodyBones.Spine), up, slowAgony * 9f * Weight);
                Bend(skeleton.Get(HumanBodyBones.Chest), curlAxis, curl * .45f * Weight * torsoScale);
                Bend(skeleton.Get(HumanBodyBones.Head), right, (Reaction == ProtectiveReaction.GuardHead ? 22f : curl * .4f + slowAgony * 9f) * Weight * torsoScale);
                if (Reaction != ProtectiveReaction.GuardArm) Bend(skeleton.Get(HumanBodyBones.Head), up, agony * 16f * Weight * torsoScale);
            }
            if (!proxy && reactions != null && reactions.IsStumbling) staggerSteps?.Solve(settings);
            bool leftWound = Region == BodyRegion.LeftUpperArm || Region == BodyRegion.LeftForearm
                || Region.IsLeftLeg();
            if (proxy && (trunkAgony || Reaction == ProtectiveReaction.ClutchLeg))
            {
                float leftTuck = trunkAgony ? .85f + .15f * agony : leftWound ? 1f : .45f + .22f * slowAgony;
                float rightTuck = trunkAgony ? .8f - .15f * agony : !leftWound ? .9f : .45f - .22f * slowAgony;
                Tuck(skeleton, true, right, forward, settings, leftTuck);
                Tuck(skeleton, false, right, forward, settings, rightTuck);
            }
            if (Reaction == ProtectiveReaction.GuardArm)
            {
                Transform upper = skeleton.Get(leftWound ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                Transform elbow = skeleton.Get(leftWound ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                Transform hand = skeleton.Get(leftWound ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                // Bring the injured forearm forward and up into the healthy
                // hand's reach instead of asking that hand to cross the chest
                // and reach down to an arm still hanging beside the hip.
                Aim(upper, elbow, -up + forward * .5f + right * (leftWound ? .18f : -.18f), Weight * .75f);
                anatomy.SetFlex(leftWound ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, upper, elbow, hand, 80f);
                // Constrain the wounded shoulder before sampling its wound.
                // Clamping it after the opposite hand reaches moves the target
                // away again and leaves that hand visibly short of the injury.
                if (upper != null) upper.localRotation = anatomy.Clamp(leftWound ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, upper.localRotation);
            }
            Vector3 pointLeft = PalmGoal(settings), pointRight = pointLeft;
            bool primaryLeft = ClutchHandLeft();
            if (Supporting)
            {
                if (primaryLeft) pointRight = fallTask.RightGoal; else pointLeft = fallTask.LeftGoal;
            }
            Vector3 normal = wound.TransformDirection(woundNormal).normalized;
            if (proxy)
            {
                // Reach for the actual injured limb, even if a floor contact
                // prevents its joint from attaining the desired tuck angle.
                // Express that feedback in the desired chest frame so torso
                // tracking error does not become hand tracking error as well.
                Transform actualChest = animated.Get(HumanBodyBones.Chest) ?? animated.Get(HumanBodyBones.Spine);
                Transform desiredChest = physical.Get(HumanBodyBones.Chest) ?? physical.Get(HumanBodyBones.Spine);
                if (actualChest != null && desiredChest != null)
                {
                    pointLeft = desiredChest.TransformPoint(actualChest.InverseTransformPoint(pointLeft));
                    pointRight = desiredChest.TransformPoint(actualChest.InverseTransformPoint(pointRight));
                    normal = desiredChest.TransformDirection(actualChest.InverseTransformDirection(normal)).normalized;
                }
            }
            if (normal.sqrMagnitude < .5f) normal = forward;
            Vector3 leftNormal = normal, rightNormal = normal;
            float leftWeight = Weight * leftArmCapacity * handWeightScale, rightWeight = Weight * rightArmCapacity * handWeightScale;
            if (standing && trunkAgony)
            {
                // One hand finds the wound first. The second joins from a different
                // angle, and only leaves it when the support actually needs help.
                float arrival = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.1f, .32f, reactions.StumbleElapsed));
                Vector3 lateral = actor.right;
                pointLeft += lateral * -.045f + actor.up * (standingPrimaryLeft ? -.015f : .045f);
                pointRight += lateral * .045f + actor.up * (standingPrimaryLeft ? .045f : -.015f);
                if (standingPrimaryLeft) rightWeight *= arrival; else leftWeight *= arrival;
                bool balanceLeft = !standingPrimaryLeft;
                float available = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.22f, .5f, reactions.StumbleElapsed));
                float flight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.02f, .28f, staggerSteps.SwingProgress))
                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, .95f, staggerSteps.SwingProgress)));
                float balance = available * flight * Mathf.Clamp01(staggerSteps.BalanceDemand * .85f + staggerSteps.SupportFailure * .3f)
                    * (1f - Mathf.SmoothStep(0f, 1f, reactions.GiveWayProgress));
                Transform shoulder = skeleton.Get(balanceLeft ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                Vector3 reachDirection = Vector3.ProjectOnPlane(staggerSteps.BalanceDirection, Vector3.up);
                Vector3 goal = shoulder.position + lateral * (balanceLeft ? -.18f : .18f) - actor.up * .4f
                    + actor.forward * .28f - reachDirection * .14f;
                Vector3 balanceNormal = (actor.forward - actor.up * .65f + lateral * (balanceLeft ? -.25f : .25f)).normalized;
                if (balanceLeft) { pointLeft = Vector3.Lerp(pointLeft, goal, balance); leftNormal = Vector3.Slerp(normal, balanceNormal, balance); }
                else { pointRight = Vector3.Lerp(pointRight, goal, balance); rightNormal = Vector3.Slerp(normal, balanceNormal, balance); }
            }
            if (Reaction == ProtectiveReaction.GuardArm)
                Reach(skeleton, !leftWound, leftWound ? pointRight : pointLeft, normal, right, up, forward, Weight * handWeightScale * (!leftWound ? leftArmCapacity : rightArmCapacity), proxy);
            else
            {
                float separation = Reaction == ProtectiveReaction.ClutchLeg ? 0f : .035f;
                Reach(skeleton, true, pointLeft - right * separation, Supporting && !primaryLeft ? Vector3.up : leftNormal, right, up, forward, leftWeight, proxy, Supporting && !primaryLeft);
                Reach(skeleton, false, pointRight + right * separation, Supporting && primaryLeft ? Vector3.up : rightNormal, right, up, forward, rightWeight, proxy, Supporting && primaryLeft);
            }
            foreach (var bone in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
            {
                Transform joint = skeleton.Get(bone);
                if (joint != null) joint.localRotation = anatomy.Clamp(bone, joint.localRotation);
            }
        }

        void ApplyStandingStumble(Skeleton skeleton, ReactionProfile settings)
        {
            Transform hips = skeleton.Get(HumanBodyBones.Hips);
            Vector3 up = actor.up, right = actor.right, forward = actor.forward;
            float time = reactions.StumbleElapsed;
            Vector3 toward = reactions.WoundRegion.IsLeg()
                ? forward * .3f + right * (reactions.WoundRegion.IsLeftLeg() ? -.9f : .9f)
                : Vector3.ProjectOnPlane(reactions.TrunkWoundDirection, up).normalized;
            if (toward.sqrMagnitude < .1f) toward = forward;
            Vector3 pushDir = reactions.StumbleHitDirection.sqrMagnitude > .01f ? reactions.StumbleHitDirection : -toward;

            if (standingPoseSequence != reactions.StumbleSequence)
            {
                standingPoseSequence = reactions.StumbleSequence;
                standingPoseTime = 0f;
                float side = Vector3.Dot(WorldWound - hips.position, right);
                standingPrimaryLeft = side <= .025f;
                // Vuruş anında gövdeye mermi/darbe yönünde devrilme açısal hızı ver (ters sarkaç fiziği)
                float hitLateral = Vector3.Dot(pushDir, right);
                swayAngle = hitLateral * 4f;
                swayVelocity = hitLateral * 85f;
                pitchAngle = 3f;
                pitchVelocity = Mathf.Clamp(Vector3.Dot(pushDir, forward), -.8f, 1f) * 55f;
            }
            standingPoseDelta = Mathf.Clamp(time - standingPoseTime, 0f, .05f);
            standingPoseTime = time;
            float dt = standingPoseDelta;

            bool leg = reactions.WoundRegion.IsLeg();
            float onset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.015f, .18f, time));
            float shock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .08f, time))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .52f, time)));
            float collapse = Mathf.SmoothStep(0f, 1f, reactions.GiveWayProgress);
            float effort = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .48f, staggerSteps.RecoveryEffort))
                * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.22f, .5f, time)) * (1f - collapse);
            float failure = staggerSteps.SupportFailure;
            float landing = staggerSteps.LandingImpact;

            float swayAmount = Mathf.Clamp(settings.TorsoSwayAmount, 0f, 45f);
            float intensity = reactions.WillCollapse ? 1f : .88f;
            float release = reactions.WillCollapse ? 1f : 1f - Mathf.SmoothStep(.55f, 1f, reactions.StruggleProgress);

            // Support error and the loading foot steer the torso. Alternating a
            // timed target creates a wobble even after a successful catch step.
            float lateralError = Vector3.Dot(staggerSteps.BalanceDirection, right) * staggerSteps.BalanceDemand;
            float loadingCorrection = staggerSteps.SupportSide * landing * settings.BalanceRecoveryEffort;
            float targetRoll = Mathf.Clamp(lateralError * (1f - staggerSteps.SupportLoad) - loadingCorrection * .35f, -1f, 1f) * swayAmount;
            float spring = Mathf.Lerp(26f, 42f, staggerSteps.SupportLoad);
            float damping = Mathf.Lerp(4f, 8f, staggerSteps.SupportLoad);
            swayVelocity += (targetRoll - swayAngle) * spring * dt - swayVelocity * damping * dt;
            swayAngle = Mathf.Clamp(swayAngle + swayVelocity * dt, -48f, 48f);

            float forwardError = Vector3.Dot(staggerSteps.BalanceDirection, forward) * staggerSteps.BalanceDemand;
            float targetPitch = forwardError * (1f - staggerSteps.SupportLoad) * swayAmount * .7f + collapse * 16f - effort * 6f;
            pitchVelocity += (targetPitch - pitchAngle) * 32f * dt - pitchVelocity * 5f * dt;
            pitchAngle = Mathf.Clamp(pitchAngle + pitchVelocity * dt, -25f, 45f);

            float lateralRoll = swayAngle * onset * intensity * release;
            Vector3 axis = Vector3.Cross(up, toward).normalized;
            float lean = pitchAngle * onset * intensity * release;
            float drop = Mathf.Lerp(onset * (leg ? .04f : .06f) + landing * .025f + failure * .035f + Mathf.Abs(swayAngle / 45f) * .045f,
                leg ? .15f : settings.TrunkStumbleDrop + .11f, collapse) * intensity * release;

            // Gövde devrildiği yöne doğru kalça ve üst vücut gerçekten ağırlık merkezini kaydırır
            float hipLateralShift = (swayAngle / 30f) * .085f * onset * release;
            hips.position += right * hipLateralShift - up * drop;
            Bend(hips, right, lean * .55f);
            Bend(hips, forward, -lateralRoll * .38f);

            float contraction = (settings.PainContractionAngle * (.65f * onset + .35f * shock)
                - settings.RecoveryEffortAngle * effort + failure * 8f + landing * 4f) * intensity * release;
            contraction *= leg ? .45f : Reaction == ProtectiveReaction.GuardChest ? .8f : 1f;
            contraction = Mathf.Lerp(contraction, leg ? 14f : settings.PainContractionAngle * .82f, collapse);

            // Omurga ve göğüs sağa sola devrilirken kademeli olarak bükülür (gerçek devrilme hissi)
            Bend(skeleton.Get(HumanBodyBones.Spine), axis, contraction * .55f);
            Bend(skeleton.Get(HumanBodyBones.Spine), right, lean * .25f);
            Bend(skeleton.Get(HumanBodyBones.Spine), forward, -lateralRoll * .52f);
            Bend(skeleton.Get(HumanBodyBones.Chest), axis, contraction * .45f);
            Bend(skeleton.Get(HumanBodyBones.Chest), right, lean * .2f);
            Bend(skeleton.Get(HumanBodyBones.Chest), forward, -lateralRoll * .65f);

            float woundSide = Mathf.Clamp(Vector3.Dot(toward, right), -1f, 1f);
            float twist = (woundSide * (shock * 11f + onset * 5f) + lateralRoll * .35f) * onset * release;
            Bend(skeleton.Get(HumanBodyBones.Chest), up, twist);
            Bend(skeleton.Get(HumanBodyBones.Head), right, (onset * 12f + shock * 9f - effort * 5f + collapse * 8f) * intensity * release);
            Bend(skeleton.Get(HumanBodyBones.Head), forward, -lateralRoll * .45f);
            Bend(skeleton.Get(HumanBodyBones.Head), up, (woundSide * 10f - lateralRoll * .25f) * onset * release);
            foreach (bool left in new[] { true, false })
            {
                float side = left ? -1f : 1f;
                float primary = left == standingPrimaryLeft ? 1f : .7f;
                Transform shoulder = skeleton.Get(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
                Bend(shoulder, forward, (side * (onset * 7f + shock * 5f) * primary - lateralRoll * .32f) * intensity * release);
                Bend(shoulder, up, (-side * onset * 5f * primary) * intensity * release);
            }
        }

        void Tuck(Skeleton skeleton, bool left, Vector3 right, Vector3 forward, ReactionProfile settings, float amount)
        {
            Transform thigh = skeleton.Get(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            Transform shin = skeleton.Get(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            Bend(thigh, right, -(Reaction == ProtectiveReaction.ClutchLeg ? Mathf.Max(95f, settings.HipTuckAngle) : settings.HipTuckAngle) * amount * Weight);
            // Leave room beside the pelvis for the forearm to reach the shin.
            // Folding both knees tightly together blocks the palm with the torso.
            float opening = Reaction == ProtectiveReaction.ClutchLeg ? 22f : 8f;
            Bend(thigh, forward, (left ? -opening : opening) * Weight);
            anatomy.SetFlex(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, thigh, shin,
                skeleton.Get(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot), settings.KneeTuckAngle * amount * Weight);
        }

        static void Bend(Transform bone, Vector3 axis, float angle)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(angle, axis) * bone.rotation;
        }
        static void Aim(Transform bone, Transform end, Vector3 direction, float weight)
        {
            if (bone == null || end == null || (end.position - bone.position).sqrMagnitude < .000001f) return;
            bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(end.position - bone.position, direction), weight) * bone.rotation;
        }

        void Reach(Skeleton skeleton, bool left, Vector3 target, Vector3 normal,
            Vector3 right, Vector3 up, Vector3 forward, float weight, bool respectHinge, bool groundSupport = false)
        {
            Transform upper = skeleton.Get(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            Transform lower = skeleton.Get(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform hand = skeleton.Get(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (upper == null || lower == null || hand == null || weight <= 0f) return;
            bool standing = skeleton == animated && reactions != null && reactions.IsStumbling;
            // Palm contact, rather than putting the wrist inside the body.
            Transform finger = skeleton.Get(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Vector3 palm = finger != null ? (finger.position - hand.position) * .45f : Vector3.zero;
            bool acrossChest = Reaction == ProtectiveReaction.GuardArm;
            Vector3 hint = upper.position + right * (left ? -.45f : .45f) - up * .4f
                + forward * (acrossChest ? .7f : .18f);
            if (standing && !acrossChest && Reaction != ProtectiveReaction.ClutchLeg)
                hint = upper.position + actor.right * (left ? -.2f : .2f) - actor.up * .55f + actor.forward * .24f;
            if (groundSupport) hint = upper.position + right * (left ? -.4f : .4f) + Vector3.up * .18f + forward * .18f;
            Vector3 wrist = OutsideTorso(skeleton, target - palm, forward, .035f);
            SolveLimb(skeleton, upper, lower, hand, wrist, hint, left ? leftElbowAxis : rightElbowAxis, weight, true);
            // Keep wrist twist modest; uncalibrated humanoid hands have different local axes.
            if (finger != null)
            {
                Transform index = skeleton.Get(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
                Transform little = skeleton.Get(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
                if (index != null && little != null)
                {
                    Vector3 palmNormal = Vector3.Cross(index.position - hand.position, little.position - hand.position) * (left ? -1f : 1f);
                    if (palmNormal.sqrMagnitude > .00000001f)
                        hand.rotation = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(palmNormal, -normal), 55f * weight) * hand.rotation;
                }
            }
            if (standing)
            {
                // Orient the palm before the final endpoint correction. Rotating
                // the wrist after solving a pre-rotation palm offset loses contact.
                Quaternion palmRotation = hand.rotation;
                Vector3 correctedPalm = finger != null ? (finger.position - hand.position) * .45f : Vector3.zero;
                Vector3 correctedWrist = OutsideTorso(skeleton, target - correctedPalm, forward, .035f);
                if ((correctedWrist - hand.position).sqrMagnitude > .000025f)
                {
                    SolveLimb(skeleton, upper, lower, hand, correctedWrist, hint, left ? leftElbowAxis : rightElbowAxis, weight, true);
                    hand.rotation = palmRotation;
                }
                SmoothStandingArm(skeleton, left, upper, lower, hand);
            }
        }

        void SmoothStandingArm(Skeleton skeleton, bool left, Transform upper, Transform lower, Transform hand)
        {
            int side = left ? 0 : 1, index = side * 2;
            Quaternion desiredUpper = upper.localRotation, desiredLower = lower.localRotation;
            if (standingArmSaved[side] && standingPoseDelta > 0f)
            {
                float allowance = standingPoseDelta * (reactions.StumbleElapsed < .25f ? 600f : 300f);
                upper.localRotation = anatomy.Clamp(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm,
                    Quaternion.RotateTowards(standingArms[index], desiredUpper, allowance));
                lower.localRotation = anatomy.Clamp(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm,
                    Quaternion.RotateTowards(standingArms[index + 1], desiredLower, allowance));
                // Safety takes precedence when the contracting torso has moved
                // into the previous arm pose. Use the collision-checked solution.
                for (int i = 0; i < TorsoBones.Length; i++)
                    safetyRadius[i] = TorsoCapsule(skeleton, TorsoBones[i], out safetyStart[i], out safetyEnd[i], out float radius) ? radius : 0f;
                if (ArmPenetration(skeleton, upper, lower, hand) > .004f)
                { upper.localRotation = desiredUpper; lower.localRotation = desiredLower; }
            }
            standingArms[index] = upper.localRotation; standingArms[index + 1] = lower.localRotation;
            standingArmSaved[side] = true;
        }

        // Analytic two-bone IK with a stable elbow pole and a clamped reach.
        // Only rotations are written: unreachable wounds cannot stretch limbs.
        void SolveLimb(Skeleton skeleton, Transform root, Transform mid, Transform tip, Vector3 target, Vector3 hint, Vector3 hingeAxis, float weight, bool respectHinge)
        {
            if (Reaction == ProtectiveReaction.ClutchLeg)
            {
                // This task also includes a planted support hand. Its conservative
                // pole selection preserves that support and the subsequent get-up.
                SolveLegGuardArm(skeleton, root, mid, tip, target, hint, hingeAxis, weight, respectHinge);
                return;
            }
            Vector3 a = root.position, ab = mid.position - a, bc = tip.position - mid.position;
            float upper = ab.magnitude, lower = bc.magnitude;
            if (upper < .00001f || lower < .00001f) return;
            bool left = tip == skeleton.Get(HumanBodyBones.LeftHand);
            Quaternion rootBefore = anatomy.Clamp(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, root.localRotation);
            Quaternion midBefore = anatomy.Clamp(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, mid.localRotation);
            root.localRotation = rootBefore; mid.localRotation = midBefore;
            Vector3 goal = target - a;
            if (goal.sqrMagnitude < .000001f) return;
            Vector3 direction = goal.normalized;
            Vector3 pole = Vector3.ProjectOnPlane(hint - a, direction).normalized;
            if (pole.sqrMagnitude < .5f) pole = Vector3.ProjectOnPlane(ab, direction).normalized;
            if (pole.sqrMagnitude < .5f) pole = Vector3.Cross(direction, Vector3.right).normalized;
            if (pole.sqrMagnitude < .5f) pole = Vector3.Cross(direction, Vector3.up).normalized;
            Vector3 bestPole = pole;
            Quaternion bestRoot = rootBefore, bestMid = midBefore;
            int poleIndex = (skeleton == physical ? 2 : 0) + (tip == skeleton.Get(HumanBodyBones.LeftHand) ? 0 : 1);
            Transform frame = root.parent;
            Vector3 previousPole = frame != null ? frame.TransformDirection(previousPoles[poleIndex]) : previousPoles[poleIndex];
            float bestScore = float.PositiveInfinity;
            // Search around the shoulder-wrist axis. The shortest IK solution
            // alone knows nothing about the chest between the arm and a wound.
            // The torso does not move while testing arm candidates. Cache its
            // world capsules once instead of repeatedly reading bone transforms.
            for (int i = 0; i < TorsoBones.Length; i++)
                safetyRadius[i] = TorsoCapsule(skeleton, TorsoBones[i], out safetyStart[i], out safetyEnd[i], out float radius) ? radius : 0f;
            float initialPenetration = ArmPenetration(skeleton, root, mid, tip);
            for (int i = 0; i < 25; i++)
            {
                Vector3 candidate = Quaternion.AngleAxis((i - 12) * 15f, direction) * pole;
                root.localRotation = rootBefore; mid.localRotation = midBefore;
                anatomy.Solve(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm,
                    left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, root, mid, tip, target, candidate, weight);
                // Score the actual constrained solution, not an ideal triangle
                // that shoulder/elbow limits will subsequently change.
                bool standing = skeleton == animated && reactions != null && reactions.IsStumbling;
                float score = (1f - Vector3.Dot(candidate, pole)) * (standing ? .06f : .002f);
                if (poleSaved[poleIndex]) score += (1f - Vector3.Dot(candidate, previousPole)) * (standing ? .09f : .004f);
                score += ArmPenetration(skeleton, root, mid, tip) * 100f + Vector3.Distance(tip.position, target);
                if (score < bestScore) { bestScore = score; bestPole = candidate; bestRoot = root.localRotation; bestMid = mid.localRotation; }
            }
            root.localRotation = bestRoot; mid.localRotation = bestMid;
            // An inaccessible wound must not pull a limb through the torso.
            // Reduce reach until the final pose is no deeper than its starting pose.
            for (int attempt = 1; attempt <= 6 && ArmPenetration(skeleton, root, mid, tip) > Mathf.Max(.004f, initialPenetration); attempt++)
            {
                float blend = 1f - attempt / 6f;
                root.localRotation = Quaternion.Slerp(rootBefore, bestRoot, blend);
                mid.localRotation = Quaternion.Slerp(midBefore, bestMid, blend);
            }
            previousPoles[poleIndex] = frame != null ? frame.InverseTransformDirection(bestPole) : bestPole;
            poleSaved[poleIndex] = true;
        }

        float ArmPenetration(Skeleton skeleton, Transform root, Transform mid, Transform tip)
        {
            float depth = 0f;
            for (int sample = 1; sample <= 7; sample++)
            {
                float t = sample / 8f;
                depth = Mathf.Max(depth, TorsoPenetration(skeleton, Vector3.Lerp(root.position, mid.position, t), .03f));
                depth = Mathf.Max(depth, TorsoPenetration(skeleton, Vector3.Lerp(mid.position, tip.position, t), .025f));
            }
            return depth;
        }

        void SolveLegGuardArm(Skeleton skeleton, Transform root, Transform mid, Transform tip, Vector3 target, Vector3 hint, Vector3 hingeAxis, float weight, bool respectHinge)
        {
            Vector3 a = root.position, ab = mid.position - a, bc = tip.position - mid.position;
            float upper = ab.magnitude, lower = bc.magnitude;
            if (upper < .00001f || lower < .00001f) return;
            Vector3 goal = target - a;
            if (goal.sqrMagnitude < .000001f) return;
            Vector3 direction = goal.normalized;
            float distance = Mathf.Clamp(goal.magnitude, Mathf.Abs(upper - lower) + .001f, upper + lower - .001f);
            Vector3 pole = Vector3.ProjectOnPlane(hint - a, direction).normalized;
            if (pole.sqrMagnitude < .5f) pole = Vector3.ProjectOnPlane(ab, direction).normalized;
            if (pole.sqrMagnitude < .5f) pole = Vector3.Cross(direction, Vector3.right).normalized;
            if (pole.sqrMagnitude < .5f) pole = Vector3.Cross(direction, Vector3.up).normalized;
            float along = (upper * upper + distance * distance - lower * lower) / (2f * distance);
            float elbowRadius = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            Vector3 wrist = a + direction * distance;
            for (int i = 0; i < TorsoBones.Length; i++)
                safetyRadius[i] = TorsoCapsule(skeleton, TorsoBones[i], out safetyStart[i], out safetyEnd[i], out float radius) ? radius : 0f;
            Vector3 bestPole = pole;
            int poleIndex = (skeleton == physical ? 2 : 0) + (tip == skeleton.Get(HumanBodyBones.LeftHand) ? 0 : 1);
            Transform frame = root.parent;
            Vector3 previousPole = frame != null ? frame.TransformDirection(previousPoles[poleIndex]) : previousPoles[poleIndex];
            float bestScore = float.PositiveInfinity;
            // Search around the shoulder-wrist axis. The shortest IK solution
            // alone knows nothing about the chest between the arm and a wound.
            for (int i = 0; i < 9; i++)
            {
                Vector3 candidate = Quaternion.AngleAxis((i - 4) * 15f, direction) * pole;
                Vector3 bend = a + direction * along + candidate * elbowRadius;
                float score = (1f - Vector3.Dot(candidate, pole)) * .002f;
                if (poleSaved[poleIndex]) score += (1f - Vector3.Dot(candidate, previousPole)) * .004f;
                for (int sample = 1; sample <= 5; sample++)
                {
                    float t = sample / 6f;
                    score += TorsoPenetration(skeleton, Vector3.Lerp(a, bend, t), .045f) * 10f;
                    score += TorsoPenetration(skeleton, Vector3.Lerp(bend, wrist, t), .04f) * 10f;
                }
                if (score < bestScore) { bestScore = score; bestPole = candidate; }
                if (bestScore <= 0f) break;
            }
            previousPoles[poleIndex] = frame != null ? frame.InverseTransformDirection(bestPole) : bestPole;
            poleSaved[poleIndex] = true;
            bool left = tip == skeleton.Get(HumanBodyBones.LeftHand);
            anatomy.Solve(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm,
                left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, root, mid, tip, target, bestPole, weight);
        }

        Vector3 OutsideTorso(Skeleton skeleton, Vector3 point, Vector3 fallback, float padding)
        {
            for (int pass = 0; pass < 3; pass++)
                foreach (var bone in TorsoBones)
                    if (TorsoCapsule(skeleton, bone, out var a, out var b, out var radius))
                    {
                        Vector3 nearest = SegmentPoint(a, b, point), offset = point - nearest;
                        if (offset.magnitude < radius + padding)
                            point = nearest + (offset.sqrMagnitude > .000001f ? offset.normalized : fallback) * (radius + padding);
                    }
            return point;
        }
        static readonly HumanBodyBones[] TorsoBones = { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest };
        float TorsoPenetration(Skeleton skeleton, Vector3 point, float padding)
        {
            float depth = 0f;
            for (int i = 0; i < TorsoBones.Length; i++)
                if (safetyRadius[i] > 0f)
                    depth = Mathf.Max(depth, safetyRadius[i] + padding - Vector3.Distance(point, SegmentPoint(safetyStart[i], safetyEnd[i], point)));
            return depth;
        }
        bool TorsoCapsule(Skeleton skeleton, HumanBodyBones bone, out Vector3 a, out Vector3 b, out float radius)
        {
            a = b = Vector3.zero; radius = 0f;
            Transform source = animated.Get(bone), target = skeleton.Get(bone);
            int index = System.Array.IndexOf(TorsoBones, bone);
            CapsuleCollider collider = index >= 0 ? torsoColliders[index] : null;
            if (collider == null || target == null) return false;
            Vector3 axis = collider.direction == 0 ? Vector3.right : collider.direction == 1 ? Vector3.up : Vector3.forward;
            Vector3 scale = source.lossyScale;
            radius = collider.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            float length = Mathf.Max(0f, collider.height * source.TransformVector(axis).magnitude * .5f - radius);
            Vector3 center = target.TransformPoint(collider.center);
            a = center + target.TransformDirection(axis).normalized * length;
            b = center - target.TransformDirection(axis).normalized * length;
            return true;
        }
        static Vector3 SegmentPoint(Vector3 a, Vector3 b, Vector3 point)
        {
            Vector3 ab = b - a;
            return a + ab * Mathf.Clamp01(Vector3.Dot(point - a, ab) / Mathf.Max(.000001f, ab.sqrMagnitude));
        }
    }
}
