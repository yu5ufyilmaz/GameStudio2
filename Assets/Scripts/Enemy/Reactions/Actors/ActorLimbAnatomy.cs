using System.Collections.Generic;
using UnityEngine;

namespace Gelibolu.Actors
{
    // Limits are expressed in the authored joint frame, never in world Euler axes.
    internal sealed class ActorLimbAnatomy
    {
        sealed class Limit
        {
            public Quaternion reference, frame;
            public Vector3 axis;
            public float low, high, y, z, restFlex;
            public bool hinge;
            public bool shoulder;
            public Vector3 lengthAxis;
        }
        readonly Dictionary<HumanBodyBones, Limit> limits = new Dictionary<HumanBodyBones, Limit>();
        public ActorLimbAnatomy(Animator animator)
        {
            foreach (var bone in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
                HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftUpperLeg,
                HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg })
            {
                var transform = animator.GetBoneTransform(bone);
                var joint = transform != null ? transform.GetComponent<ConfigurableJoint>() : null;
                if (joint == null) continue;
                Vector3 x = joint.axis.normalized;
                Vector3 y = Vector3.ProjectOnPlane(joint.secondaryAxis, x).normalized;
                bool elbow = bone == HumanBodyBones.LeftLowerArm || bone == HumanBodyBones.RightLowerArm;
                bool knee = bone == HumanBodyBones.LeftLowerLeg || bone == HumanBodyBones.RightLowerLeg;
                bool shoulder = bone == HumanBodyBones.LeftUpperArm || bone == HumanBodyBones.RightUpperArm;
                bool hip = bone == HumanBodyBones.LeftUpperLeg || bone == HumanBodyBones.RightUpperLeg;
                float rest = 0f;
                if (elbow || knee)
                {
                    Transform tip = animator.GetBoneTransform(bone == HumanBodyBones.LeftLowerArm ? HumanBodyBones.LeftHand : bone == HumanBodyBones.RightLowerArm ? HumanBodyBones.RightHand : bone == HumanBodyBones.LeftLowerLeg ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                    rest = Vector3.SignedAngle(transform.position - joint.connectedBody.position, tip.position - transform.position, transform.TransformDirection(x));
                }
                limits[bone] = new Limit { reference = transform.localRotation, axis = x,
                    frame = Quaternion.LookRotation(Vector3.Cross(x, y), y),
                    low = elbow || knee ? 2f - rest : hip ? -120f : joint.lowAngularXLimit.limit,
                    high = elbow || knee ? (elbow ? 130f : 125f) - rest : hip ? 30f : joint.highAngularXLimit.limit,
                    restFlex = rest,
                    y = elbow || knee ? 0f : Mathf.Min(65f, joint.angularYLimit.limit),
                    z = elbow || knee ? 0f : Mathf.Min(70f, joint.angularZLimit.limit), hinge = elbow || knee,
                    shoulder = shoulder, lengthAxis = shoulder ? animator.GetBoneTransform(bone == HumanBodyBones.LeftUpperArm ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm).localPosition.normalized : Vector3.right };
            }
        }
        public static void Calibrate(Animator animator)
        {
            if (animator == null || !animator.isHuman) return;
            foreach (var bone in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
            {
                var joint = animator.GetBoneTransform(bone)?.GetComponent<ConfigurableJoint>();
                if (joint == null) continue;
                joint.lowAngularXLimit = new SoftJointLimit { limit = -30f };
                joint.highAngularXLimit = new SoftJointLimit { limit = 120f };
                joint.angularYLimit = new SoftJointLimit { limit = 40f };
                joint.angularZLimit = new SoftJointLimit { limit = 45f };
            }
            foreach (var bone in new[] { HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg })
            {
                Transform mid = animator.GetBoneTransform(bone);
                var joint = mid != null ? mid.GetComponent<ConfigurableJoint>() : null;
                if (joint == null || joint.connectedBody == null) continue;
                bool arm = bone == HumanBodyBones.LeftLowerArm || bone == HumanBodyBones.RightLowerArm;
                Transform tip = animator.GetBoneTransform(bone == HumanBodyBones.LeftLowerArm ? HumanBodyBones.LeftHand
                    : bone == HumanBodyBones.RightLowerArm ? HumanBodyBones.RightHand
                    : bone == HumanBodyBones.LeftLowerLeg ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                if (tip == null) continue;
                Vector3 upper = mid.position - joint.connectedBody.position, lower = tip.position - mid.position;
                Vector3 axis = arm && Vector3.Angle(upper, lower) > 10f ? Vector3.Cross(upper, lower)
                    : arm ? Vector3.Cross(lower, animator.transform.forward) : Vector3.Cross(animator.transform.forward, upper);
                if (axis.sqrMagnitude < .000001f) axis = arm ? Vector3.Cross(lower, animator.transform.forward) : Vector3.Cross(animator.transform.forward, lower);
                if (axis.sqrMagnitude < .000001f) axis = animator.transform.right;
                axis.Normalize();
                // Preserve the authored zero around the hinge. Replacing the
                // secondary axis with the limb direction rotates that zero by
                // roughly 90 degrees, shifting the physical flexion limits.
                Vector3 secondary = Vector3.ProjectOnPlane(mid.TransformDirection(joint.secondaryAxis), axis).normalized;
                if (secondary.sqrMagnitude < .1f) secondary = Vector3.ProjectOnPlane(animator.transform.forward, axis).normalized;
                if (secondary.sqrMagnitude < .1f) secondary = Vector3.ProjectOnPlane(lower, axis).normalized;
                joint.axis = mid.InverseTransformDirection(axis);
                joint.secondaryAxis = mid.InverseTransformDirection(secondary);
                var connected = joint.connectedBody;
                joint.autoConfigureConnectedAnchor = false;
                joint.connectedAnchor = connected.transform.InverseTransformPoint(mid.TransformPoint(joint.anchor));
                joint.connectedBody = null;
                joint.connectedBody = connected;
                // ConfigurableJoint's body-to-connected-body X frame has the
                // opposite sign from the visible upper/lower limb bend.
                joint.lowAngularXLimit = new SoftJointLimit { limit = arm ? -130f : -125f };
                joint.highAngularXLimit = new SoftJointLimit { limit = 0f };
                joint.angularYLimit = new SoftJointLimit { limit = arm ? 2f : 3f };
                joint.angularZLimit = new SoftJointLimit { limit = arm ? 2f : 3f };
            }
        }
        public Quaternion Clamp(HumanBodyBones bone, Quaternion rotation)
        {
            if (!limits.TryGetValue(bone, out var limit)) return rotation;
            Quaternion delta = Quaternion.Inverse(limit.reference) * rotation;
            if (limit.shoulder)
            {
                float projected = Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), limit.lengthAxis);
                Quaternion twist = Quaternion.AngleAxis(Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(projected, delta.w) * Mathf.Rad2Deg), limit.lengthAxis);
                Quaternion swing = delta * Quaternion.Inverse(twist);
                float twistAngle = Mathf.Clamp(Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(projected, delta.w) * Mathf.Rad2Deg), -75f, 75f);
                return limit.reference * Quaternion.RotateTowards(Quaternion.identity, swing, 130f) * Quaternion.AngleAxis(twistAngle, limit.lengthAxis);
            }
            if (limit.hinge)
            {
                Vector3 vector = new Vector3(delta.x, delta.y, delta.z);
                float along = Vector3.Dot(vector, limit.axis);
                float angle = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(along, delta.w) * Mathf.Rad2Deg);
                return limit.reference * Quaternion.AngleAxis(Mathf.Clamp(angle, limit.low, limit.high), limit.axis);
            }
            Quaternion joint = Quaternion.Inverse(limit.frame) * delta * limit.frame;
            Vector3 angles = joint.eulerAngles;
            angles = new Vector3(Mathf.Clamp(Mathf.DeltaAngle(0f, angles.x), limit.low, limit.high),
                Mathf.Clamp(Mathf.DeltaAngle(0f, angles.y), -limit.y, limit.y),
                Mathf.Clamp(Mathf.DeltaAngle(0f, angles.z), -limit.z, limit.z));
            return limit.reference * limit.frame * Quaternion.Euler(angles) * Quaternion.Inverse(limit.frame);
        }
        public void Apply(Animator animator)
        {
            foreach (var item in limits)
            {
                Transform bone = animator.GetBoneTransform(item.Key);
                if (bone != null) bone.localRotation = Clamp(item.Key, bone.localRotation);
            }
        }
        public void Solve(HumanBodyBones upperBone, HumanBodyBones lowerBone, Transform root, Transform mid, Transform tip,
            Vector3 target, Vector3 pole, float weight, bool limitUpper = true)
        {
            if (root == null || mid == null || tip == null || !limits.TryGetValue(lowerBone, out var limit)) return;
            Quaternion rootBefore = root.localRotation, midBefore = mid.localRotation;
            float upper = Vector3.Distance(root.position, mid.position), lower = Vector3.Distance(mid.position, tip.position);
            Vector3 offset = target - root.position;
            if (offset.sqrMagnitude < .00001f || upper < .001f || lower < .001f) return;
            float distance = Mathf.Clamp(offset.magnitude, Mathf.Abs(upper - lower) + .015f, upper + lower - .015f);
            float flex = Mathf.Clamp(180f - Mathf.Acos(Mathf.Clamp((upper * upper + lower * lower - distance * distance) / (2f * upper * lower), -1f, 1f)) * Mathf.Rad2Deg, 3f, limit.high + limit.restFlex);
            mid.localRotation = limit.reference * Quaternion.AngleAxis(flex - limit.restFlex, limit.axis);
            ClampGeometricHinge(root, mid, tip, limit.axis, flex);
            // Recompute the reachable triangle after the anatomical flex clamp.
            distance = Mathf.Sqrt(Mathf.Max(.0001f, upper * upper + lower * lower + 2f * upper * lower * Mathf.Cos(flex * Mathf.Deg2Rad)));
            Vector3 direction = offset.normalized;
            pole = Vector3.ProjectOnPlane(pole, direction).normalized;
            if (pole.sqrMagnitude < .1f) pole = Vector3.ProjectOnPlane(root.up, direction).normalized;
            float along = (upper * upper + distance * distance - lower * lower) / (2f * distance);
            Vector3 elbow = root.position + direction * along + pole * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            root.rotation = Quaternion.FromToRotation(mid.position - root.position, elbow - root.position) * root.rotation;
            Vector3 axis = (mid.position - root.position).normalized;
            Vector3 current = Vector3.ProjectOnPlane(tip.position - mid.position, axis);
            Vector3 desired = Vector3.ProjectOnPlane(root.position + direction * distance - mid.position, axis);
            if (current.sqrMagnitude > .000001f && desired.sqrMagnitude > .000001f)
                root.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(current, desired, axis), axis) * root.rotation;
            Quaternion solved = limitUpper ? Clamp(upperBone, root.localRotation) : root.localRotation;
            root.localRotation = Quaternion.Slerp(rootBefore, solved, weight);
            mid.localRotation = Quaternion.Slerp(midBefore, mid.localRotation, weight);
            ClampGeometricHinge(root, mid, tip, limit.axis, Mathf.Clamp(SignedFlex(root, mid, tip, limit.axis), 2f, 130f));
        }
        static float SignedFlex(Transform root, Transform mid, Transform tip, Vector3 localAxis)
        {
            Vector3 axis = mid.TransformDirection(localAxis);
            return Vector3.SignedAngle(mid.position - root.position, tip.position - mid.position, axis);
        }
        static void ClampGeometricHinge(Transform root, Transform mid, Transform tip, Vector3 localAxis, float flex)
        {
            mid.rotation = Quaternion.AngleAxis(flex - SignedFlex(root, mid, tip, localAxis), mid.TransformDirection(localAxis)) * mid.rotation;
        }
        public void SetFlex(HumanBodyBones lowerBone, Transform root, Transform mid, Transform tip, float flex)
        {
            if (root != null && mid != null && tip != null && limits.TryGetValue(lowerBone, out var limit))
            {
                flex = Mathf.Clamp(flex, 2f, limit.high + limit.restFlex);
                // Retargeted clips can carry twist/swing into the knee. Build
                // the hinge pose from its calibrated frame before bending;
                // correcting the visible angle alone preserves that twist and
                // asks the physical joint to drive outside its lateral limits.
                if (lowerBone == HumanBodyBones.LeftLowerLeg || lowerBone == HumanBodyBones.RightLowerLeg)
                    mid.localRotation = limit.reference * Quaternion.AngleAxis(flex - limit.restFlex, limit.axis);
                ClampGeometricHinge(root, mid, tip, limit.axis, flex);
            }
        }
    }
}
