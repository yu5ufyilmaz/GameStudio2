using UnityEngine;
using System.Collections.Generic;

namespace Gelibolu.Actors
{
    // Contact targets are world-space points. Raising the pelvis must not raise
    // a planted boot, and rotating the shin must not spin the ankle freely.
    internal sealed class ActorGrounding
    {
        sealed class SoleProbe
        {
            public int side;
            public Transform[] bones;
            public FootSoleProfile.Influence[] influences;
            public Vector3 Position
            {
                get { Vector3 p = Vector3.zero; for (int i = 0; i < bones.Length; i++) p += bones[i].TransformPoint(influences[i].localPosition) * influences[i].weight; return p; }
            }
        }
        readonly List<SoleProbe> soleProbes = new List<SoleProbe>();
        readonly Transform actor, hips;
        readonly ActorLimbAnatomy anatomy;
        readonly Transform[] thighs = new Transform[2], knees = new Transform[2], feet = new Transform[2], hands = new Transform[2], fingers = new Transform[2];
        readonly Quaternion[] footBasis = new Quaternion[2], capturedFootRotation = new Quaternion[2];
        readonly Vector3[] neutralFoot = new Vector3[2], kneeLocal = new Vector3[2], ankleLocal = new Vector3[2];
        readonly Vector3[] capturedFoot = new Vector3[2], capturedPalm = new Vector3[2], capturedPole = new Vector3[2], goals = new Vector3[2];
        readonly Vector3[] previousPole = new Vector3[2];
        readonly float[] clearance = new float[2];
        readonly bool[] planted = new bool[2];
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly CapsuleCollider[] capsules;
        readonly SphereCollider[] spheres;
        readonly CapsuleCollider[] boots = new CapsuleCollider[2];
        Vector3 capturedHip;
        Quaternion capturedHipRotation, neutralHip;
        float standingHeight, scale = 1f, legBlend, floorOffset;
        int mask = ~0;
        bool recovering;
        public Vector3 LeftPalm { get; private set; }
        public Vector3 RightPalm { get; private set; }
        public float HandWeight { get; private set; }
        public bool Unsafe { get; private set; }
        public float FootError { get; private set; }
        public float FloorCorrection { get; private set; }
        public int Supports { get; private set; }
        public string Failure { get; private set; }
        public string FloorPart { get; private set; }
        float largestFloorPass;
        readonly Vector3[] clipPreviousFeet = new Vector3[2];
        bool clipHasPrevious;

        public ActorGrounding(Animator animator, Transform root, ActorLimbAnatomy solver)
        {
            actor = root; anatomy = solver; hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            capsules = animator.GetComponentsInChildren<CapsuleCollider>(true);
            spheres = animator.GetComponentsInChildren<SphereCollider>(true);
            var soles = root.GetComponent<ActorLocomotion>()?.Profile?.FootSoles;
            if (soles != null && soles.avatar == animator.avatar)
                for (int side = 0; side < 2; side++)
                    foreach (var point in side == 0 ? soles.left : soles.right)
                    {
                        var bones = new Transform[point.influences.Length]; bool valid = true;
                        for (int i = 0; i < bones.Length; i++) { bones[i] = animator.transform.Find(point.influences[i].bonePath); valid &= bones[i] != null; }
                        if (valid) soleProbes.Add(new SoleProbe { side = side, bones = bones, influences = point.influences });
                    }
            bool rebind = animator.runtimeAnimatorController != null && animator.enabled;
            if (rebind) animator.Rebind();
            for (int i = 0; i < 2; i++)
            {
                bool left = i == 0;
                thighs[i] = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                knees[i] = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                feet[i] = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                hands[i] = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                fingers[i] = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
                var toe = animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                Vector3 toeDirection = toe != null ? toe.position - feet[i].position : actor.forward;
                Vector3 heading = Vector3.ProjectOnPlane(toeDirection, actor.up);
                if (heading.sqrMagnitude < .0001f) heading = actor.forward;
                footBasis[i] = Quaternion.Inverse(Quaternion.LookRotation(heading.normalized, actor.up)) * feet[i].rotation;
                clearance[i] = .065f;
                var volume = feet[i].GetComponent<CapsuleCollider>();
                boots[i] = volume;
                if (volume != null)
                {
                    Capsule(volume, out var a, out var b, out float radius);
                    clearance[i] = Mathf.Clamp(feet[i].position.y - Mathf.Min(a.y, b.y) + radius, .035f, .15f);
                }
            }
            if (rebind) animator.Update(0f);
        }
        public void Reset() { recovering = Unsafe = false; Failure = null; Supports = 0; FootError = FloorCorrection = floorOffset = 0f; }
        public void Capture()
        {
            capturedHip = hips.position; capturedHipRotation = hips.rotation;
            for (int i = 0; i < 2; i++)
            {
                capturedFoot[i] = feet[i].position; capturedFootRotation[i] = feet[i].rotation;
                capturedPalm[i] = fingers[i] != null ? Vector3.Lerp(hands[i].position, fingers[i].position, .45f) : hands[i].position;
                capturedPole[i] = Vector3.ProjectOnPlane(knees[i].position - thighs[i].position, (feet[i].position - thighs[i].position).normalized).normalized;
                if (capturedPole[i].sqrMagnitude < .1f) capturedPole[i] = actor.forward;
                previousPole[i] = capturedPole[i];
            }
        }
        public void Begin(int worldMask)
        {
            mask = worldMask; recovering = true; Unsafe = false; Failure = null; floorOffset = 0f;
            clipHasPrevious = false; planted[0] = planted[1] = false;
            standingHeight = hips.position.y - actor.position.y;
            neutralHip = Quaternion.Inverse(actor.rotation) * hips.rotation;
            float legLength = 0f;
            for (int i = 0; i < 2; i++)
            {
                neutralFoot[i] = actor.InverseTransformPoint(feet[i].position);
                kneeLocal[i] = knees[i].localPosition; ankleLocal[i] = feet[i].localPosition;
                legLength += Vector3.Distance(thighs[i].position, knees[i].position) + Vector3.Distance(knees[i].position, feet[i].position);
            }
            scale = legLength / 1.8f;
        }
        bool Ground(Vector3 point, float lift, float depth, out RaycastHit result)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * lift, Vector3.down, hits, lift + depth, mask, QueryTriggerInteraction.Ignore);
            result = default; float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(actor) && hits[i].collider.GetComponentInParent<ActorPhysicsRig>() == null
                    && hits[i].normal.y > .6f && hits[i].distance < nearest)
                { nearest = hits[i].distance; result = hits[i]; }
            return nearest < float.PositiveInfinity;
        }
        Vector3 OnFloor(Vector3 point, float height)
        {
            if (Ground(point, .65f * scale, 1.8f * scale, out var floor)) point.y = floor.point.y + height;
            else { Unsafe = true; Failure = "NoGround"; }
            return point;
        }
        public void Recovery(float settle, float kneel, float stand, bool leftInjured)
        {
            if (!recovering) return;
            kneel = Mathf.SmoothStep(0f, 1f, kneel); stand = Mathf.SmoothStep(0f, 1f, stand);
            Vector3 forward = actor.forward, right = actor.right;
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, 1f, settle));
            legBlend = rise;
            floorOffset = Mathf.MoveTowards(floorOffset, 0f, .02f * scale);
            Vector3 plannedHip = actor.position - forward * (.22f * scale * (1f - stand));
            plannedHip = OnFloor(plannedHip, Mathf.Lerp(Mathf.Lerp(.48f * scale, .59f * scale, kneel), standingHeight, stand));
            hips.position = Vector3.Lerp(capturedHip, plannedHip, rise) + Vector3.up * (floorOffset * (1f - stand));
            float lean = Mathf.Lerp(Mathf.Lerp(52f, 26f, kneel), 0f, stand);
            hips.rotation = Quaternion.Slerp(capturedHipRotation, Quaternion.AngleAxis(lean * .35f, right) * actor.rotation * neutralHip, rise);
            FootError = FloorCorrection = largestFloorPass = 0f; FloorPart = null; Supports = 0;
            int healthy = leftInjured ? 1 : 0;
            for (int i = 0; i < 2; i++)
            {
                bool strong = i == healthy;
                float step = strong ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, .68f, kneel))
                    : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, .7f, stand));
                Vector3 rear = actor.position + right * ((i == 0 ? -.13f : .13f) * scale) - forward * .54f * scale;
                Vector3 stance = actor.TransformPoint(neutralFoot[i]);
                Vector3 goal = Vector3.Lerp(rear, stance, step);
                goal = OnFloor(goal, clearance[i]);
                planted[i] = step < .001f || step > .999f;
                goal += Vector3.up * (Mathf.Sin(step * Mathf.PI) * (strong ? .13f : .09f) * scale);
                goals[i] = Vector3.Lerp(capturedFoot[i], goal, legBlend);
                if (Ground(goals[i], .3f * scale, 1f * scale, out var footFloor))
                    goals[i].y = Mathf.Max(goals[i].y, footFloor.point.y + clearance[i]);
            }
            SolveFeet();
            Vector3 leftPalm = OnFloor(actor.position + forward * .25f * scale - right * .24f * scale, .075f * scale);
            Vector3 rightPalm = OnFloor(actor.position + forward * .25f * scale + right * .24f * scale, .075f * scale);
            if (stand > .05f)
            {
                float transfer = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.05f, .25f, stand));
                Vector3 knee = knees[healthy].position + Vector3.up * .09f * scale;
                leftPalm = Vector3.Lerp(leftPalm, knee - right * .065f * scale, transfer);
                rightPalm = Vector3.Lerp(rightPalm, knee + right * .065f * scale, transfer);
            }
            float handPlant = Mathf.SmoothStep(0f, 1f, settle / .6f);
            LeftPalm = Vector3.Lerp(capturedPalm[0], leftPalm, handPlant);
            RightPalm = Vector3.Lerp(capturedPalm[1], rightPalm, handPlant);
            HandWeight = Mathf.SmoothStep(0f, 1f, settle / .3f) * (1f - Mathf.SmoothStep(0f, 1f, stand / .55f));
        }
        void SolveFeet()
        {
            FootError = 0f; Supports = 0;
            for (int i = 0; i < 2; i++)
            {
                knees[i].localPosition = kneeLocal[i]; feet[i].localPosition = ankleLocal[i];
                Vector3 normal = Vector3.up;
                bool onFloor = Ground(goals[i], .3f * scale, 1f * scale, out var floor);
                if (onFloor) normal = floor.normal;
                Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(actor.forward, normal), normal);
                Quaternion rotation = Quaternion.Slerp(capturedFootRotation[i], facing * footBasis[i], legBlend);
                // A boot on its side is taller than the same boot lying flat.
                // Use the current boot orientation, not a fixed ankle height.
                if (onFloor) goals[i].y = Mathf.Max(goals[i].y, floor.point.y + BootClearance(i, rotation, normal) / normal.y);
                anatomy.Solve(i == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg,
                    i == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, thighs[i], knees[i], feet[i], goals[i],
                    GroundedPole(i, Vector3.Slerp(capturedPole[i], actor.forward, legBlend)), 1f, false);
                feet[i].rotation = rotation;
                float error = Vector3.Distance(feet[i].position, goals[i]);
                if (planted[i] && legBlend > .95f)
                { FootError = Mathf.Max(FootError, error); if (error < .035f * scale) Supports++; }
            }
        }
        Vector3 GroundedPole(int i, Vector3 requested)
        {
            Vector3 start = thighs[i].position, delta = goals[i] - start, direction = delta.normalized;
            float upper = Vector3.Distance(start, knees[i].position), lower = Vector3.Distance(knees[i].position, feet[i].position);
            float minimum = Mathf.Sqrt(Mathf.Max(.0001f, upper * upper + lower * lower + 2f * upper * lower * Mathf.Cos(125f * Mathf.Deg2Rad)));
            float distance = Mathf.Clamp(delta.magnitude, minimum, upper + lower - .001f);
            float along = (upper * upper + distance * distance - lower * lower) / (2f * distance);
            float radius = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            Vector3 pole = Vector3.ProjectOnPlane(requested, direction).normalized;
            if (pole.sqrMagnitude < .1f) pole = Vector3.ProjectOnPlane(actor.forward, direction).normalized;
            if (pole.sqrMagnitude < .1f) pole = Vector3.ProjectOnPlane(Vector3.up, direction).normalized;
            Vector3 center = start + direction * along;
            Vector3 requestedKnee = center + pole * radius;
            Vector3 best = pole;
            if (radius > .001f && Ground(requestedKnee, .65f * scale, 1.2f * scale, out var floor))
            {
                Vector3 upward = Vector3.ProjectOnPlane(floor.normal, direction);
                float capacity = radius * upward.magnitude;
                if (capacity > .001f)
                {
                    upward.Normalize();
                    float required = (.08f * scale - Vector3.Dot(center - floor.point, floor.normal)) / capacity;
                    float angle = Vector3.SignedAngle(upward, pole, direction);
                    float limit = Mathf.Acos(Mathf.Clamp(required, -1f, 1f)) * Mathf.Rad2Deg;
                    // Clamp on the knee's continuous reachable circle. A
                    // discrete pole search can pop the knee (and pelvis) up.
                    if (Mathf.Abs(angle) > limit)
                    {
                        float target = Mathf.Clamp(angle, -limit, limit);
                        if (Mathf.Abs(angle) > 150f)
                        {
                            Vector3 positive = Quaternion.AngleAxis(limit, direction) * upward;
                            Vector3 negative = Quaternion.AngleAxis(-limit, direction) * upward;
                            target = Vector3.Dot(previousPole[i], positive) >= Vector3.Dot(previousPole[i], negative) ? limit : -limit;
                        }
                        best = Quaternion.AngleAxis(target, direction) * upward;
                    }
                }
            }
            previousPole[i] = best;
            return best;
        }
        float BootClearance(int i, Quaternion rotation, Vector3 normal)
        {
            var volume = boots[i];
            if (volume == null) return clearance[i];
            var t = volume.transform;
            Vector3 axis = volume.direction == 0 ? Vector3.right : volume.direction == 1 ? Vector3.up : Vector3.forward;
            float size = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y), Mathf.Abs(t.lossyScale.z));
            float radius = volume.radius * size, half = Mathf.Max(0f, volume.height * size * .5f - radius);
            return -Vector3.Dot(rotation * Vector3.Scale(volume.center, t.lossyScale), normal)
                + Mathf.Abs(Vector3.Dot(rotation * axis, normal)) * half + radius + .003f;
        }
        public void ValidateRecovery() { if (FootError > .08f * scale) { Unsafe = true; Failure = "FootReach " + FootError.ToString("F3"); } }
        public void ClipRecovery(float blend)
        {
            if (!recovering) return;
            FootError = FloorCorrection = 0f; Supports = 0; FloorPart = null;
            // The clip supplies every joint angle. Only protect terrain contact
            // after a hit; do not impose the procedural kneel pose on this clip.
            float penetration = Penetration(out string part);
            if (penetration > .25f * scale) { Unsafe = true; Failure = "ClipFloor " + penetration.ToString("F3"); return; }
            if (penetration > 0f) { hips.position += Vector3.up * penetration; FloorCorrection = penetration; FloorPart = part; }
            for (int i = 0; i < 2; i++)
            {
                Vector3 animated = feet[i].position; Quaternion rotation = feet[i].rotation;
                if (!Ground(animated, .6f, 1.5f, out var floor)) { Unsafe = true; Failure = "NoGround"; continue; }
                float height = BootClearance(i, rotation, floor.normal) / floor.normal.y;
                foreach (var probe in soleProbes)
                    if (probe.side == i) height = Mathf.Max(height, animated.y - floor.point.y - Vector3.Dot(probe.Position - floor.point, floor.normal) / floor.normal.y + .003f);
                float gap = animated.y - floor.point.y - height;
                float speed = clipHasPrevious ? Vector3.Distance(animated, clipPreviousFeet[i]) / Mathf.Max(.01f, Time.deltaTime) : 0f;
                clipPreviousFeet[i] = animated;
                if (blend < .999f || gap > .055f || Vector3.Distance(animated, goals[i]) > .16f) planted[i] = false;
                if (!planted[i] && blend > .999f && gap < .025f && speed < .25f)
                { goals[i] = animated; planted[i] = true; }
                if (planted[i])
                {
                    goals[i].y = floor.point.y + height;
                    float upper = Vector3.Distance(thighs[i].position, knees[i].position), lower = Vector3.Distance(knees[i].position, feet[i].position);
                    float reach = Vector3.Distance(thighs[i].position, goals[i]);
                    // Weight transfer ends a contact. Do not stretch a straight
                    // leg or abort the get-up to preserve an obsolete anchor.
                    if (reach > upper + lower - .002f || reach < Mathf.Abs(upper - lower) + .002f) planted[i] = false;
                    else
                    {
                        SolveClipFoot(i, goals[i]);
                        feet[i].rotation = rotation;
                        FootError = Mathf.Max(FootError, Vector3.Distance(feet[i].position, goals[i]));
                    }
                }
                if (gap < .045f) Supports++;
            }
            clipHasPrevious = true;
            // Prone get-ups can be supported by hands/knees before a boot plants.
            if (Supports == 0 && Penetration(out _) > -.025f) Supports = 1;
            float remaining = Penetration(out part);
            if (remaining > .002f) { hips.position += Vector3.up * remaining; FloorCorrection += remaining; FloorPart = part; }
            for (int i = 0; i < 2; i++) if (planted[i]) FootError = Mathf.Max(FootError, Vector3.Distance(feet[i].position, goals[i]));
            ValidateRecovery();
        }

        void SolveClipFoot(int i, Vector3 target)
        {
            Vector3 start = thighs[i].position, delta = target - start;
            float upper = Vector3.Distance(start, knees[i].position), lower = Vector3.Distance(knees[i].position, feet[i].position);
            if (delta.sqrMagnitude < .000001f) return;
            Vector3 direction = delta.normalized;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(upper - lower) + .001f, upper + lower - .001f);
            Vector3 pole = Vector3.ProjectOnPlane(knees[i].position - start, direction).normalized;
            if (pole.sqrMagnitude < .01f) pole = Vector3.ProjectOnPlane(actor.forward, direction).normalized;
            float along = (upper * upper + distance * distance - lower * lower) / (2f * distance);
            Vector3 knee = start + direction * along + pole * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            thighs[i].rotation = Quaternion.FromToRotation(knees[i].position - start, knee - start) * thighs[i].rotation;
            target = start + direction * distance;
            knees[i].rotation = Quaternion.FromToRotation(feet[i].position - knees[i].position, target - knees[i].position) * knees[i].rotation;
        }

        float Penetration(out string part)
        {
            float penetration = float.NegativeInfinity; part = null;
            foreach (var volume in capsules)
            {
                if (!volume.enabled || volume.isTrigger) continue;
                Capsule(volume, out var a, out var b, out float radius);
                for (int endpoint = 0; endpoint < 2; endpoint++)
                {
                    Vector3 point = endpoint == 0 ? a : b;
                    if (Ground(point, .8f, 2f, out var floor) && floor.point.y + radius / floor.normal.y - point.y > penetration)
                    { penetration = floor.point.y + radius / floor.normal.y - point.y; part = volume.name; }
                }
            }
            foreach (var volume in spheres)
            {
                if (!volume.enabled || volume.isTrigger) continue;
                Vector3 center = volume.transform.TransformPoint(volume.center), size = volume.transform.lossyScale;
                float radius = volume.radius * Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                if (Ground(center, .8f, 2f, out var floor) && floor.point.y + radius / floor.normal.y - center.y > penetration)
                { penetration = floor.point.y + radius / floor.normal.y - center.y; part = volume.name; }
            }
            foreach (var probe in soleProbes)
            {
                Vector3 point = probe.Position;
                if (Ground(point, .8f, 2f, out var floor) && floor.point.y + .003f - point.y > penetration)
                { penetration = floor.point.y + .003f - point.y; part = probe.side == 0 ? "LeftBootMesh" : "RightBootMesh"; }
            }
            return float.IsNegativeInfinity(penetration) ? 0f : penetration;
        }
        public bool CorrectFloor()
        {
            float penetration = 0f; string part = null;
            foreach (var volume in capsules)
            {
                if (!volume.enabled || volume.isTrigger) continue;
                Capsule(volume, out var a, out var b, out float radius);
                if (Ground(a, .45f * scale, 1f * scale, out var floor) && floor.point.y + radius / floor.normal.y - a.y > penetration)
                { penetration = floor.point.y + radius / floor.normal.y - a.y; part = volume.name; }
                if (Ground(b, .45f * scale, 1f * scale, out floor) && floor.point.y + radius / floor.normal.y - b.y > penetration)
                { penetration = floor.point.y + radius / floor.normal.y - b.y; part = volume.name; }
            }
            foreach (var volume in spheres)
            {
                if (!volume.enabled || volume.isTrigger) continue;
                Vector3 center = volume.transform.TransformPoint(volume.center), size = volume.transform.lossyScale;
                float radius = volume.radius * Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                if (Ground(center, .45f * scale, 1f * scale, out var floor) && floor.point.y + radius / floor.normal.y - center.y > penetration)
                { penetration = floor.point.y + radius / floor.normal.y - center.y; part = volume.name; }
            }
            if (penetration <= .002f) return false;
            FloorCorrection += penetration;
            if (penetration > largestFloorPass) { largestFloorPass = penetration; FloorPart = part; }
            if (penetration > .16f * scale)
            { Unsafe = true; Failure = "FloorCorrection " + penetration.ToString("F3"); return false; }
            hips.position += Vector3.up * penetration;
            floorOffset = Mathf.Min(.16f * scale, floorOffset + penetration);
            SolveFeet();
            return true;
        }
        static void Capsule(CapsuleCollider volume, out Vector3 a, out Vector3 b, out float radius)
        {
            var t = volume.transform;
            Vector3 axis = volume.direction == 0 ? Vector3.right : volume.direction == 1 ? Vector3.up : Vector3.forward;
            float size = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y), Mathf.Abs(t.lossyScale.z));
            radius = volume.radius * size;
            float half = Mathf.Max(0f, volume.height * t.TransformVector(axis).magnitude * .5f - radius);
            Vector3 center = t.TransformPoint(volume.center), direction = t.TransformDirection(axis).normalized;
            a = center + direction * half; b = center - direction * half;
        }
    }
}
