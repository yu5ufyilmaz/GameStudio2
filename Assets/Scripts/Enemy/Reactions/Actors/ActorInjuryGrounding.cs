using System.Collections.Generic;
using UnityEngine;

namespace Gelibolu.Actors
{
    // Preserve the wounded pose's support before a fall. Healthy locomotion
    // never uses this correction; its authored knee and ankle angles stay intact.
    internal sealed class ActorInjuryGrounding
    {
        sealed class Point
        {
            public Transform[] bones;
            public FootSoleProfile.Influence[] influences;
            public Vector3 Position
            {
                get
                {
                    Vector3 p = Vector3.zero;
                    for (int i = 0; i < bones.Length; i++) p += bones[i].TransformPoint(influences[i].localPosition) * influences[i].weight;
                    return p;
                }
            }
        }
        sealed class Leg
        {
            public Transform thigh, knee, foot;
            public Point[] points;
            public Quaternion boneToGoal, animated, rotation;
            public float fallback, height, stance, gap;
            public RaycastHit ground;
            public bool supported;
        }
        readonly Animator animator;
        readonly Transform actor, hips;
        readonly ActorLocomotion movement;
        readonly Leg[] legs = new Leg[2];
        readonly RaycastHit[] hits = new RaycastHit[32];
        FootSoleProfile bound;
        int mask;
        bool initialized;

        public ActorInjuryGrounding(Animator animator, Transform actor)
        {
            this.animator = animator; this.actor = actor;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips); movement = actor.GetComponent<ActorLocomotion>();
            for (int i = 0; i < 2; i++) legs[i] = new Leg {
                thigh = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg),
                knee = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg),
                foot = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot),
                fallback = Mathf.Max(.015f, i == 0 ? animator.leftFeetBottomHeight : animator.rightFeetBottomHeight)
            };
        }
        void Bind()
        {
            var profile = movement != null && movement.Profile != null ? movement.Profile.FootSoles : null;
            if (initialized && bound == profile) return;
            initialized = true; bound = profile;
            for (int side = 0; side < 2; side++)
            {
                legs[side].points = null;
                if (profile == null || profile.avatar != animator.avatar) continue;
                var points = new List<Point>();
                foreach (var source in side == 0 ? profile.left : profile.right)
                {
                    var bones = new Transform[source.influences.Length]; bool valid = true;
                    for (int i = 0; i < bones.Length; i++) { bones[i] = animator.transform.Find(source.influences[i].bonePath); valid &= bones[i] != null; }
                    if (valid) points.Add(new Point { bones = bones, influences = source.influences });
                }
                if (points.Count > 0) legs[side].points = points.ToArray();
                legs[side].boneToGoal = side == 0 ? profile.leftBoneToGoal : profile.rightBoneToGoal;
            }
        }
        bool Ground(Vector3 position, out RaycastHit ground)
        {
            int count = Physics.RaycastNonAlloc(position + Vector3.up * .5f, Vector3.down, hits, 1.2f, mask, QueryTriggerInteraction.Ignore);
            ground = default; float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(actor) && hits[i].collider.GetComponentInParent<ActorPhysicsRig>() == null
                    && hits[i].normal.y > .6f && hits[i].distance < nearest) { nearest = hits[i].distance; ground = hits[i]; }
            return nearest < float.PositiveInfinity;
        }
        static float Gap(Leg leg, Vector3 point, Vector3 normal)
        {
            if (leg.points == null) return Vector3.Dot(leg.foot.position - point, normal) - leg.fallback;
            float gap = float.PositiveInfinity;
            foreach (var probe in leg.points) gap = Mathf.Min(gap, Vector3.Dot(probe.Position - point, normal));
            return gap;
        }
        Quaternion Rotation(Leg leg, float speed)
        {
            Quaternion result = leg.animated;
            if (leg.points != null)
            {
                Quaternion frame = result * leg.boneToGoal;
                Vector3 forward = Vector3.ProjectOnPlane(actor.forward, Vector3.up).normalized;
                Vector3 heading = Vector3.ProjectOnPlane(frame * Vector3.forward, Vector3.up);
                float yaw = heading.sqrMagnitude > .0001f ? 15f * Mathf.Sin(Vector3.SignedAngle(forward, heading, Vector3.up) * Mathf.Deg2Rad) : 0f;
                Quaternion facing = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.LookRotation(forward, Vector3.up);
                float pitch = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(frame * Vector3.forward, Vector3.up), -1f, 1f)) * Mathf.Rad2Deg;
                pitch = Mathf.Clamp(pitch, -25f, 35f) * Mathf.Clamp01(speed / .2f) * (1f - leg.stance * .7f);
                result = Quaternion.AngleAxis(pitch, facing * Vector3.right) * facing * Quaternion.Inverse(leg.boneToGoal);
            }
            return Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, leg.ground.normal), leg.stance) * result;
        }
        public void Solve(int worldMask, float speed, float left, float right)
        {
            if (Mathf.Max(left, right) < .01f) return;
            Bind(); mask = worldMask;
            bool running = movement != null && movement.State == ActorMobilityState.Running;
            float lowest = float.PositiveInfinity, gap = float.PositiveInfinity, support = 0f;
            foreach (var leg in legs)
            {
                leg.supported = Ground(leg.foot.position, out leg.ground);
                leg.animated = leg.foot.rotation; leg.stance = 0f;
                if (leg.supported) leg.foot.rotation = Rotation(leg, speed);
                leg.height = Gap(leg, actor.position, Vector3.up); lowest = Mathf.Min(lowest, leg.height);
            }
            foreach (var leg in legs)
            {
                if (!leg.supported) continue;
                float lift = running ? leg.height : leg.height - lowest;
                leg.stance = speed < .05f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.015f, .075f, lift));
                leg.rotation = Rotation(leg, speed); leg.foot.rotation = leg.rotation;
                leg.gap = Gap(leg, leg.ground.point, leg.ground.normal) / leg.ground.normal.y;
                gap = Mathf.Min(gap, leg.gap); support = Mathf.Max(support, leg.stance);
            }
            if (gap < float.PositiveInfinity) hips.position += Vector3.up * (Mathf.Clamp(.003f - gap, -.14f, .1f) * (running ? support : 1f));
            for (int i = 0; i < 2; i++)
            {
                var leg = legs[i]; if (!leg.supported) continue;
                for (int pass = 0; pass < 2; pass++)
                {
                    float correction = .003f - Gap(leg, leg.ground.point, leg.ground.normal) / leg.ground.normal.y;
                    if (correction < 0f) correction *= leg.stance * (1f - Mathf.Clamp01(i == 0 ? left : right) * .85f);
                    correction = Mathf.Clamp(correction, -.14f, .14f);
                    if (Mathf.Abs(correction) < .0005f) break;
                    SolveLeg(leg, leg.foot.position + Vector3.up * correction); leg.foot.rotation = leg.rotation;
                }
            }
        }
        void SolveLeg(Leg leg, Vector3 goal)
        {
            Vector3 start = leg.thigh.position, offset = goal - start;
            float upper = Vector3.Distance(start, leg.knee.position), lower = Vector3.Distance(leg.knee.position, leg.foot.position);
            if (upper < .001f || lower < .001f || offset.sqrMagnitude < .000001f) return;
            Vector3 direction = offset.normalized;
            float distance = Mathf.Clamp(offset.magnitude, Mathf.Abs(upper - lower) + .001f, upper + lower - .001f);
            goal = start + direction * distance;
            Vector3 pole = Vector3.ProjectOnPlane(leg.knee.position - start, (leg.foot.position - start).normalized);
            if (pole.sqrMagnitude < .00001f) pole = Vector3.ProjectOnPlane(actor.forward, direction);
            pole = Vector3.ProjectOnPlane(pole, direction).normalized;
            float along = (upper * upper + distance * distance - lower * lower) / (2f * distance);
            Vector3 knee = start + direction * along + pole * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            leg.thigh.rotation = Quaternion.FromToRotation(leg.knee.position - start, knee - start) * leg.thigh.rotation;
            leg.knee.rotation = Quaternion.FromToRotation(leg.foot.position - leg.knee.position, goal - leg.knee.position) * leg.knee.rotation;
        }
    }
}
