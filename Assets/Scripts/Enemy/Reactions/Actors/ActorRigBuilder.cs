using System.Collections.Generic;
using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    /// <summary>
    /// Builds hit volumes and an active ragdoll on a humanoid when the game starts, so every
    /// enemy model gets the same body without editing its prefab.
    /// </summary>
    public static class ActorRigBuilder
    {
        readonly struct Part
        {
            public readonly HumanBodyBones Bone, End, Parent;
            public readonly BodyRegion Region;
            public readonly float Mass, Radius;
            public Part(HumanBodyBones bone, HumanBodyBones end, HumanBodyBones parent,
                BodyRegion region, float mass, float radius)
            { Bone = bone; End = end; Parent = parent; Region = region; Mass = mass; Radius = radius; }
        }

        static Part[] Parts(Animator animator)
        {
            HumanBodyBones torso = animator.GetBoneTransform(HumanBodyBones.Chest) != null
                ? HumanBodyBones.Chest : HumanBodyBones.Spine;
            return new[]
            {
                new Part(HumanBodyBones.Hips, torso, HumanBodyBones.LastBone, BodyRegion.Pelvis, 14, .085f),
                new Part(torso, HumanBodyBones.Neck, HumanBodyBones.Hips, BodyRegion.Torso, 24, .085f),
                new Part(HumanBodyBones.Head, HumanBodyBones.LastBone, torso, BodyRegion.Head, 5, .062f),
                new Part(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, torso, BodyRegion.LeftUpperArm, 2.5f, .029f),
                new Part(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftUpperArm, BodyRegion.LeftForearm, 1.8f, .024f),
                new Part(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, torso, BodyRegion.RightUpperArm, 2.5f, .029f),
                new Part(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HumanBodyBones.RightUpperArm, BodyRegion.RightForearm, 1.8f, .024f),
                new Part(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.Hips, BodyRegion.LeftThigh, 8, .043f),
                new Part(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftUpperLeg, BodyRegion.LeftShin, 4.2f, .032f),
                new Part(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.Hips, BodyRegion.RightThigh, 8, .043f),
                new Part(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightUpperLeg, BodyRegion.RightShin, 4.2f, .032f)
            };
        }

        public static bool Supports(Animator animator)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.isHuman) return false;
            foreach (var part in Parts(animator))
                if (animator.GetBoneTransform(part.Bone) == null
                    || part.End != HumanBodyBones.LastBone && part.End != HumanBodyBones.Neck && animator.GetBoneTransform(part.End) == null) return false;
            return true;
        }

        /// <summary>Length of the left leg in metres, the measure of an actor's size.</summary>
        public static float LegLength(Animator animator)
        {
            Vector3 thigh = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
            Vector3 knee = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position;
            return Vector3.Distance(thigh, knee) + Vector3.Distance(knee, animator.GetBoneTransform(HumanBodyBones.LeftFoot).position);
        }

        public static PhysicalBone[] Build(Animator animator, DamageReceiver damage, int layer, LayerMask excludedLayers)
        {
            RemovePhysics(animator.GetBoneTransform(HumanBodyBones.Hips));
            // Joint limits are measured from the pose the joint is created in.
            ApplyBindPose(animator);
            Physics.SyncTransforms();
            var colliders = new List<Collider>();
            var parts = Parts(animator);
            var bindings = new PhysicalBone[parts.Length];
            var bodies = new Dictionary<HumanBodyBones, Rigidbody>();
            float bodyHeight = EstimateHeight(animator), totalMass = 0f;
            foreach (var part in parts) totalMass += part.Mass;
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                Transform bone = animator.GetBoneTransform(part.Bone);
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.mass = part.Mass / totalMass * 75f;
                body.isKinematic = true; body.useGravity = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.solverIterations = 12; body.solverVelocityIterations = 6;
                bodies[part.Bone] = body;
                colliders.Add(CreateCollider(animator, part, bodyHeight));
                var hitbox = bone.gameObject.AddComponent<DamageHitbox>();
                hitbox.Receiver = damage; hitbox.Region = part.Region; hitbox.Body = body;
                bindings[i] = new PhysicalBone { Bone = part.Bone, Transform = bone, Body = body, Region = part.Region };
            }
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part.Parent == HumanBodyBones.LastBone) continue;
                var joint = bindings[i].Transform.gameObject.AddComponent<ConfigurableJoint>();
                bindings[i].Joint = joint;
                joint.anchor = Vector3.zero;
                ConfigureAxes(animator, part, joint);
                joint.autoConfigureConnectedAnchor = true;
                joint.connectedBody = bodies[part.Parent];
                joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
                ConfigureLimits(part.Region, joint);
                joint.enableCollision = false;
                joint.projectionMode = JointProjectionMode.PositionAndRotation;
                joint.projectionDistance = .035f; joint.projectionAngle = 12f;
                joint.rotationDriveMode = RotationDriveMode.Slerp;
                joint.slerpDrive = new JointDrive { positionSpring = 450f, positionDamper = 35f, maximumForce = 700f };
            }
            AddFootVolumes(animator, colliders);
            foreach (var collider in colliders)
            {
                collider.gameObject.layer = layer;
                collider.excludeLayers = excludedLayers;
            }
            return bindings;
        }

        static void RemovePhysics(Transform root)
        {
            // Immediately, because the replacements are added to the same objects right after this.
            foreach (var joint in root.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(joint);
            foreach (var body in root.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(body);
            foreach (var collider in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
        }

        static void ApplyBindPose(Animator animator)
        {
            var rotations = new Dictionary<string, Quaternion>();
            foreach (var bone in animator.avatar.humanDescription.skeleton ?? System.Array.Empty<SkeletonBone>())
                rotations[bone.name] = bone.rotation;
            foreach (var bone in animator.GetBoneTransform(HumanBodyBones.Hips).GetComponentsInChildren<Transform>(true))
                if (rotations.TryGetValue(bone.name, out var rotation)) bone.localRotation = rotation;
        }

        // Compound feet share the shin's Rigidbody and parent DamageHitbox.
        // DamageReceiver resolves separate foot injuries from the Humanoid mapping.
        static void AddFootVolumes(Animator animator, List<Collider> colliders)
        {
            float scale = EstimateHeight(animator) / 1.8f;
            foreach (bool left in new[] { true, false })
            {
                Transform foot = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                Transform toe = animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                Vector3 end = toe != null ? foot.InverseTransformPoint(toe.position)
                    : foot.InverseTransformVector(animator.transform.forward * (.15f * scale));
                int axis = Mathf.Abs(end.x) > Mathf.Abs(end.y) ? Mathf.Abs(end.x) > Mathf.Abs(end.z) ? 0 : 2
                    : Mathf.Abs(end.y) > Mathf.Abs(end.z) ? 1 : 2;
                var collider = foot.gameObject.AddComponent<CapsuleCollider>();
                collider.direction = axis; collider.center = end * .45f;
                collider.radius = .055f * scale / Mathf.Max(.0001f, foot.lossyScale.x);
                collider.height = Mathf.Max(collider.radius * 2f, end.magnitude + collider.radius * 2f);
                colliders.Add(collider);
            }
        }

        static float EstimateHeight(Animator animator)
        {
            Vector3 head = animator.GetBoneTransform(HumanBodyBones.Head).position;
            Vector3 feet = (animator.GetBoneTransform(HumanBodyBones.LeftFoot).position + animator.GetBoneTransform(HumanBodyBones.RightFoot).position) * .5f;
            return Mathf.Clamp(Vector3.Distance(head, feet) * 1.1f, .5f, 6f);
        }

        static Collider CreateCollider(Animator animator, Part part, float height)
        {
            Transform bone = animator.GetBoneTransform(part.Bone);
            Vector3 scale = bone.lossyScale;
            float uniform = Mathf.Max(.0001f, Mathf.Abs(scale.x));
            float radius = height * part.Radius / uniform;
            if (part.Region == BodyRegion.Head)
            {
                var sphere = bone.gameObject.AddComponent<SphereCollider>();
                sphere.radius = radius;
                sphere.center = bone.InverseTransformDirection(animator.transform.up) * radius * .45f;
                return sphere;
            }
            Transform end = animator.GetBoneTransform(part.End);
            if (end == null) end = animator.GetBoneTransform(HumanBodyBones.Head);
            Vector3 direction = bone.InverseTransformPoint(end.position);
            int axis = Mathf.Abs(direction.x) > Mathf.Abs(direction.y)
                ? Mathf.Abs(direction.x) > Mathf.Abs(direction.z) ? 0 : 2
                : Mathf.Abs(direction.y) > Mathf.Abs(direction.z) ? 1 : 2;
            var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = axis;
            capsule.center = direction * .5f;
            capsule.radius = radius;
            capsule.height = Mathf.Max(radius * 2f, direction.magnitude * .9f);
            return capsule;
        }

        static void ConfigureAxes(Animator animator, Part part, ConfigurableJoint joint)
        {
            Transform bone = joint.transform;
            Transform end = part.End != HumanBodyBones.LastBone ? animator.GetBoneTransform(part.End) : null;
            Vector3 direction = end != null ? (end.position - bone.position).normalized : animator.transform.up;
            bool arm = part.Region == BodyRegion.LeftUpperArm || part.Region == BodyRegion.LeftForearm
                || part.Region == BodyRegion.RightUpperArm || part.Region == BodyRegion.RightForearm;
            Vector3 axis = arm ? Vector3.Cross(direction, animator.transform.forward)
                : Vector3.Cross(animator.transform.forward, direction);
            if (axis.sqrMagnitude < .001f) axis = animator.transform.right;
            joint.axis = bone.InverseTransformDirection(axis.normalized);
            Vector3 secondary = Vector3.ProjectOnPlane(animator.transform.forward, axis).normalized;
            if (secondary.sqrMagnitude < .001f) secondary = animator.transform.up;
            joint.secondaryAxis = bone.InverseTransformDirection(secondary);
        }

        static void ConfigureLimits(BodyRegion region, ConfigurableJoint joint)
        {
            Vector4 limits;
            switch (region)
            {
                case BodyRegion.Head: limits = new Vector4(-40, 40, 35, 25); break;
                case BodyRegion.Torso: limits = new Vector4(-25, 25, 20, 20); break;
                case BodyRegion.LeftForearm:
                case BodyRegion.RightForearm: limits = new Vector4(-5, 135, 10, 10); break;
                case BodyRegion.LeftShin:
                case BodyRegion.RightShin: limits = new Vector4(-5, 130, 5, 5); break;
                case BodyRegion.LeftThigh:
                case BodyRegion.RightThigh: limits = new Vector4(-80, 70, 35, 45); break;
                default: limits = new Vector4(-70, 90, 65, 70); break;
            }
            joint.lowAngularXLimit = new SoftJointLimit { limit = limits.x };
            joint.highAngularXLimit = new SoftJointLimit { limit = limits.y };
            joint.angularYLimit = new SoftJointLimit { limit = limits.z };
            joint.angularZLimit = new SoftJointLimit { limit = limits.w };
        }
    }
}
