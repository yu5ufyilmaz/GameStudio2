using System.Collections.Generic;
using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    // World contacts own standing recovery. A landing has to reach the floor
    // before it may support the body or start another recovery step.
    internal sealed class ActorStaggerSteps
    {
        sealed class Leg
        {
            public Transform thigh, knee, foot;
            public Vector3 anchor, start, goal, neutral, currentWorld, normal = Vector3.up;
            public Quaternion rotation, startRotation, neutralRotation, currentRotation;
            public Vector3[] sole;
            public float fallback, length, load, error;
            public bool contact;
        }
        readonly Transform actor, hips, chest;
        readonly ActorLimbAnatomy anatomy;
        readonly PhysicalReactionController reactions;
        readonly ActorLocomotion movement;
        readonly Leg[] legs = new Leg[2];
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly List<Vector2> footprint = new List<Vector2>(64), hull = new List<Vector2>(64);
        int sequence = -1, swing;
        float clock, duration, previousTime, plantRemaining, lift, supportOutside, pelvisDrop;
        Vector3 previousCenter, centerVelocity, capturePoint, bodyCenter;
        bool captured, stepping;
        public int Steps { get; private set; }
        public float FootError { get; private set; }
        public float SwingProgress => stepping ? Mathf.Clamp01(clock / Mathf.Max(.1f, duration)) : 0f;
        public bool SwingLeft => swing == 0;
        public bool IsStepping => stepping;
        public float SupportSide { get; private set; }
        public float BalanceDemand { get; private set; }
        public float LandingImpact { get; private set; }
        public float SupportFailure { get; private set; }
        public float RecoveryEffort { get; private set; }
        public Vector3 BalanceDirection { get; private set; }
        public float InitialSpeed { get; private set; }
        public Vector3 SupportAcceleration { get; private set; }
        public float SupportLoad { get; private set; }
        public int ContactMask => (legs[0] != null && legs[0].contact ? 1 : 0) | (legs[1] != null && legs[1].contact ? 2 : 0);
        public bool LastContactLeft { get; private set; }
        public int LostContacts { get; private set; }
        public float LastLostContactError { get; private set; }

        public void Reset()
        {
            sequence = -1; swing = Steps = LostContacts = 0;
            clock = duration = previousTime = plantRemaining = lift = supportOutside = pelvisDrop = 0f;
            FootError = InitialSpeed = LastLostContactError = 0f;
            SupportSide = BalanceDemand = LandingImpact = SupportFailure = RecoveryEffort = SupportLoad = 0f;
            previousCenter = centerVelocity = capturePoint = bodyCenter = SupportAcceleration = BalanceDirection = Vector3.zero;
            captured = stepping = LastContactLeft = false;
            foreach (var leg in legs)
                if (leg != null) { leg.contact = false; leg.load = leg.error = 0f; }
            footprint.Clear(); hull.Clear();
        }

        public ActorStaggerSteps(Animator animator, Transform actor, ActorLimbAnatomy anatomy, PhysicalReactionController reactions)
        {
            this.actor = actor; this.anatomy = anatomy; this.reactions = reactions;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            movement = actor.GetComponent<ActorLocomotion>();
            var soles = movement != null && movement.Profile != null ? movement.Profile.FootSoles : null;
            for (int i = 0; i < 2; i++)
            {
                var leg = legs[i] = new Leg {
                    thigh = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg),
                    knee = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg),
                    foot = animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot),
                    fallback = Mathf.Max(.02f, i == 0 ? animator.leftFeetBottomHeight : animator.rightFeetBottomHeight)
                };
                if (leg.foot == null) continue;
                if (leg.thigh != null && leg.knee != null)
                    leg.length = Vector3.Distance(leg.thigh.position, leg.knee.position) + Vector3.Distance(leg.knee.position, leg.foot.position);
                leg.neutral = actor.InverseTransformPoint(leg.foot.position);
                leg.neutralRotation = Quaternion.Inverse(actor.rotation) * leg.foot.rotation;
                if (soles == null || soles.avatar != animator.avatar) continue;
                var points = new List<Vector3>();
                foreach (var point in i == 0 ? soles.left : soles.right)
                {
                    Vector3 world = Vector3.zero; bool valid = true;
                    foreach (var influence in point.influences)
                    {
                        var bone = animator.transform.Find(influence.bonePath);
                        if (bone == null) { valid = false; break; }
                        world += bone.TransformPoint(influence.localPosition) * influence.weight;
                    }
                    if (valid) points.Add(leg.foot.InverseTransformPoint(world));
                }
                leg.sole = points.ToArray();
            }
        }
        static Vector3 Planar(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        static Vector2 Flat(Vector3 value) => new Vector2(value.x, value.z);
        static Vector3 World(Vector2 value) => new Vector3(value.x, 0f, value.y);
        static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        Vector3 Center() => hips != null ? Vector3.Lerp(hips.position, chest != null ? chest.position : hips.position, .3f) : actor.position;
        bool Injured(int side) => reactions.WoundRegion.IsLeg() && (side == 0) == reactions.WoundRegion.IsLeftLeg();
        int Mask => movement != null && movement.Profile != null ? movement.Profile.WorldMask : ~0;
        bool Ground(Vector3 point, out RaycastHit ground)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * .65f, Vector3.down, hits, 1.8f, Mask, QueryTriggerInteraction.Ignore);
            ground = default; float closest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
                if (hits[i].normal.y > .65f && !hits[i].transform.IsChildOf(actor)
                    && hits[i].collider.GetComponentInParent<ActorPhysicsRig>() == null
                    && hits[i].distance < closest)
                { closest = hits[i].distance; ground = hits[i]; }
            return closest < float.PositiveInfinity;
        }
        float SoleBottom(Leg leg, Quaternion rotation, Vector3 normal)
        {
            if (leg.sole == null || leg.sole.Length == 0) return -leg.fallback;
            float lowest = float.PositiveInfinity;
            foreach (var point in leg.sole)
                lowest = Mathf.Min(lowest, Vector3.Dot(rotation * Vector3.Scale(point, leg.foot.lossyScale), normal));
            return lowest;
        }
        bool Landing(Leg leg, Vector3 position, Quaternion rotation, out Vector3 goal)
        {
            goal = position;
            if (!Ground(position, out var floor)) return false;
            leg.normal = floor.normal;
            goal.y = floor.point.y + (.004f - SoleBottom(leg, rotation, floor.normal)) / floor.normal.y;
            return true;
        }
        public void Capture()
        {
            if (reactions == null) return;
            Reset();
            sequence = reactions.StumbleSequence; Steps = 0; FootError = clock = previousTime = plantRemaining = 0f;
            captured = true; stepping = false;
            SupportSide = BalanceDemand = LandingImpact = SupportFailure = RecoveryEffort = SupportLoad = 0f;
            SupportAcceleration = BalanceDirection = Vector3.zero;
            InitialSpeed = reactions.StumbleStartVelocity.magnitude;
            previousCenter = bodyCenter = Center(); centerVelocity = reactions.StumbleStartVelocity;
            for (int i = 0; i < 2; i++)
            {
                var leg = legs[i];
                if (leg.foot == null) { captured = false; continue; }
                leg.rotation = leg.currentRotation = leg.foot.rotation;
                leg.start = leg.currentWorld = leg.foot.position;
                bool floor = Landing(leg, leg.currentWorld, leg.rotation, out leg.anchor);
                leg.contact = floor && Mathf.Abs(Vector3.Dot(leg.currentWorld - leg.anchor, leg.normal)) < .065f;
                leg.load = leg.contact ? 1f : 0f; leg.error = 0f;
            }
        }
        void AddFootprint(Leg leg)
        {
            if (leg.sole != null && leg.sole.Length >= 3)
            {
                foreach (var point in leg.sole)
                    footprint.Add(Flat(leg.anchor + leg.rotation * Vector3.Scale(point, leg.foot.lossyScale)));
                return;
            }
            // Conservative heel/toe rectangle when this avatar has no calibrated sole.
            Vector3 forward = actor.forward, right = actor.right;
            foreach (float length in new[] { -.07f, .14f })
                foreach (float width in new[] { -.045f, .045f })
                    footprint.Add(Flat(leg.anchor + forward * length + right * width));
        }
        void BuildSupport()
        {
            footprint.Clear(); hull.Clear();
            for (int i = 0; i < 2; i++)
                if (legs[i].contact && (!stepping || i != swing)) AddFootprint(legs[i]);
            footprint.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            foreach (var point in footprint)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            int lower = hull.Count;
            for (int i = footprint.Count - 2; i >= 0; i--)
            {
                var point = footprint[i];
                while (hull.Count > lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
        }
        Vector3 NearestSupport(Vector3 point, out float outside)
        {
            if (hull.Count == 0) { outside = .5f; return Planar(bodyCenter); }
            Vector2 flat = Flat(point), nearest = hull[0];
            float closest = float.PositiveInfinity; bool inside = hull.Count >= 3;
            for (int i = 0; i < hull.Count; i++)
            {
                Vector2 a = hull[i], b = hull[(i + 1) % hull.Count], edge = b - a;
                if (Cross(a, b, flat) < 0f) inside = false;
                Vector2 contact = a + edge * (edge.sqrMagnitude > .000001f ? Mathf.Clamp01(Vector2.Dot(flat - a, edge) / edge.sqrMagnitude) : 0f);
                float distance = (flat - contact).sqrMagnitude;
                if (distance < closest) { closest = distance; nearest = contact; }
            }
            // Signed distance permits a real inward safety margin: entering
            // that margin asks for support before the projection leaves a sole.
            outside = (inside ? -1f : 1f) * Mathf.Sqrt(closest);
            return World(nearest);
        }
        float ReachPressure(int side)
        {
            var leg = legs[side];
            if (!leg.contact || leg.thigh == null || leg.length <= .05f) return 0f;
            float distance = Vector3.Distance(leg.thigh.position, leg.anchor);
            float horizontal = Planar(leg.thigh.position - leg.anchor).magnitude;
            return Mathf.Max(Mathf.InverseLerp(.92f, 1.02f, distance / leg.length) * Mathf.InverseLerp(.1f, .27f, horizontal), Mathf.Clamp01(leg.error / .06f));
        }
        void MeasureSupport(ReactionProfile settings, float dt)
        {
            bodyCenter = Center();
            Vector3 velocity = movement != null ? movement.MomentumVelocity : Vector3.zero;
            if (dt > 0f)
            {
                Vector3 poseVelocity = Vector3.ClampMagnitude(Planar((bodyCenter - previousCenter) / dt - velocity), .9f);
                centerVelocity = Vector3.Lerp(centerVelocity, velocity + poseVelocity * .35f, 1f - Mathf.Exp(-dt * 10f));
            }
            previousCenter = bodyCenter;
            float height = Mathf.Clamp(bodyCenter.y - actor.position.y, .45f, 1.3f);
            capturePoint = bodyCenter + Planar(centerVelocity) * Mathf.Sqrt(height / 9.81f);
            BuildSupport();
            Vector3 catchSupport = NearestSupport(capturePoint, out supportOutside);
            Vector3 bodySupport = NearestSupport(bodyCenter, out float bodyOutside);
            float margin = settings != null ? Mathf.Max(0f, settings.RecoverySupportMargin) : .025f;
            Vector3 imbalance = supportOutside >= 0f ? Planar(capturePoint - catchSupport) : Planar(catchSupport - capturePoint);
            if (supportOutside < -margin) imbalance = Vector3.zero;
            float demand = Mathf.InverseLerp(-margin, .25f, supportOutside);
            float reach = Mathf.Max(ReachPressure(0), ReachPressure(1));
            float response = 1f - Mathf.Exp(-dt * 12f);
            BalanceDemand = Mathf.Lerp(BalanceDemand, Mathf.Max(demand, reach), response);
            BalanceDirection = Vector3.Lerp(BalanceDirection, imbalance.sqrMagnitude > .00001f ? imbalance.normalized : Vector3.zero, response);
            float left = legs[0].contact && (!stepping || swing != 0) ? legs[0].load * (Injured(0) ? .55f : 1f) : 0f;
            float right = legs[1].contact && (!stepping || swing != 1) ? legs[1].load * (Injured(1) ? .55f : 1f) : 0f;
            float total = left + right;
            float load = Mathf.Clamp01(total * .7f) * (1f - reactions.GiveWayProgress * .8f);
            SupportLoad = Mathf.Lerp(SupportLoad, load, response);
            float side = total > .001f ? (right - left) / total : 0f;
            SupportSide = Mathf.Lerp(SupportSide, side, response);
            // Support regulates the interrupted gait, not always a complete stop.
            // Only an actor already moving has this intention; stationary recovery
            // keeps the original braking response. No load means no propulsive force.
            Vector3 positionError = Vector3.zero;
            if (bodyOutside > -margin && hull.Count > 0)
            {
                Vector3 outward = bodyOutside >= 0f ? Planar(bodyCenter - bodySupport) : Planar(bodySupport - bodyCenter);
                if (outward.sqrMagnitude < .000001f)
                {
                    Vector2 polygonCenter = Vector2.zero;
                    foreach (var point in hull) polygonCenter += point;
                    outward = bodySupport - World(polygonCenter / hull.Count);
                }
                positionError = -outward.normalized * (bodyOutside + margin);
            }
            Vector3 desiredVelocity = movement != null ? movement.StumbleDesiredVelocity : Vector3.zero;
            Vector3 acceleration = Vector3.ClampMagnitude(positionError * 12f - Planar(velocity - desiredVelocity) * 1.8f, 4f) * SupportLoad;
            SupportAcceleration = Vector3.Lerp(SupportAcceleration, acceleration, response);
            float failure = Mathf.Clamp01(reactions.GiveWayProgress * .85f + Mathf.Max(reach, demand * (1f - load)) * .55f);
            SupportFailure = Mathf.Lerp(SupportFailure, failure, response);
            LandingImpact = Mathf.MoveTowards(LandingImpact, 0f, dt * 4f);
            float effort = (LandingImpact + load * (1f - demand) * .25f) * (1f - SupportFailure * .75f);
            RecoveryEffort = Mathf.Lerp(RecoveryEffort, effort, response);
        }
        int ChooseStep()
        {
            if (!legs[0].contact && legs[1].contact) return 0;
            if (!legs[1].contact && legs[0].contact) return 1;
            if (!legs[0].contact && !legs[1].contact)
                return legs[0].currentWorld.y < legs[1].currentWorld.y ? 0 : 1;
            float left = ReachPressure(0), right = ReachPressure(1);
            if (Mathf.Abs(left - right) > .15f) return left > right ? 0 : 1;
            // Move the less loaded leg which can shorten the remaining capture error.
            float leftTravel = Planar(capturePoint - legs[0].anchor).magnitude + (Injured(0) ? .06f : 0f);
            float rightTravel = Planar(capturePoint - legs[1].anchor).magnitude + (Injured(1) ? .06f : 0f);
            return leftTravel > rightTravel ? 0 : 1;
        }
        Vector3 ReachableGoal(Leg leg, Vector3 target, Vector3 velocity, float prediction)
        {
            if (leg.thigh == null || leg.length <= .05f) return target;
            Vector3 futureHip = leg.thigh.position + Planar(velocity) * prediction;
            float height = Mathf.Abs(futureHip.y - target.y);
            float available = Mathf.Sqrt(Mathf.Max(.01f, leg.length * leg.length * .94f * .94f - height * height));
            Vector3 bounded = futureHip + Vector3.ClampMagnitude(Planar(target - futureHip), available);
            bounded.y = target.y;
            return bounded;
        }
        bool StartStep(ReactionProfile settings)
        {
            int chosen = ChooseStep();
            var leg = legs[chosen];
            Vector3 velocity = movement != null ? movement.MomentumVelocity : Vector3.zero;
            // SyncDerivedParameters has already applied BalanceStepSpeed to
            // StumbleStepDuration. Neither flight nor plant clocks rescale it.
            float nominal = settings != null ? settings.StumbleStepDuration : .44f;
            float length = settings != null ? Mathf.Clamp(settings.RecoveryStepLength, .15f, .85f) : .5f;
            // The first catch must land before incoming motion runs beyond its
            // available stride. Once braked, the same leg has time to accept load.
            float travelWindow = length * 1.8f / Mathf.Max(.3f, Planar(velocity).magnitude);
            duration = Mathf.Clamp(Mathf.Min(nominal, travelWindow), .24f, .9f);
            float sign = chosen == 0 ? -1f : 1f;
            float stance = Mathf.Clamp(Mathf.Abs(leg.neutral.x), .09f, .16f);
            Vector3 predictedHip = (leg.thigh != null ? leg.thigh.position : bodyCenter) + Planar(velocity) * duration;
            Vector3 target = capturePoint + Planar(velocity) * duration + actor.right * (sign * stance);
            // A running foot starts folded behind the body. The editable
            // reach bounds its landing around the future hip, not the distance
            // from that rearward airborne pose to a catch ahead of the body.
            target = predictedHip + Vector3.ClampMagnitude(Planar(target - predictedHip), length);
            float separation = Vector3.Dot(target - legs[1 - chosen].anchor, actor.right) * sign;
            if (legs[1 - chosen].contact && separation < .11f) target += actor.right * (sign * (.11f - separation));
            target.y = leg.anchor.y;
            Quaternion rotation = actor.rotation * leg.neutralRotation;
            target = ReachableGoal(leg, target, velocity, duration);
            if (!Landing(leg, target, rotation, out var goal)) return false;
            if (leg.contact && Planar(goal - leg.anchor).magnitude < .045f) return false;
            swing = chosen; leg.start = leg.currentWorld; leg.startRotation = leg.currentRotation;
            leg.rotation = rotation; leg.goal = goal; leg.contact = false; leg.load = 0f;
            lift = settings != null ? Mathf.Clamp(settings.RecoveryStepHeight, .02f, .18f) : .07f;
            if (Injured(swing)) lift *= .7f;
            clock = 0f; stepping = true;
            return true;
        }
        void CompensateSupport(float dt)
        {
            if (hips == null) return;
            float required = 0f;
            for (int i = 0; i < 2; i++)
            {
                var leg = legs[i];
                if (!leg.contact || leg.thigh == null || leg.length <= .05f) continue;
                float horizontal = Planar(leg.thigh.position - leg.anchor).sqrMagnitude;
                float reach = Mathf.Max(.05f, leg.length - .025f);
                float height = Mathf.Sqrt(Mathf.Max(0f, reach * reach - horizontal));
                required = Mathf.Max(required, leg.thigh.position.y - leg.anchor.y - height);
            }
            // Brief knee absorption keeps an otherwise reachable planted sole
            // down; it cannot rescue an anchor already left far behind.
            required = Mathf.Clamp(required, 0f, .08f);
            pelvisDrop = required > pelvisDrop ? required : Mathf.MoveTowards(pelvisDrop, required, dt * .6f);
            hips.position -= Vector3.up * pelvisDrop;
        }
        bool ActualContact(Leg leg, out float error)
        {
            error = leg.error;
            if (!Ground(leg.currentWorld, out var floor)) return false;
            float soleDistance = Mathf.Abs(Vector3.Dot(leg.currentWorld - floor.point, floor.normal) + SoleBottom(leg, leg.currentRotation, floor.normal));
            error = Mathf.Max(error, soleDistance);
            return leg.error <= .04f && soleDistance <= .035f;
        }
        void LoseContact(Leg leg, float error)
        {
            leg.contact = false; leg.load = 0f;
            LostContacts++; LastLostContactError = error;
        }
        void SolveLegs(float dt)
        {
            FootError = 0f;
            for (int i = 0; i < 2; i++)
            {
                var leg = legs[i];
                Vector3 goal = leg.contact ? leg.anchor : leg.currentWorld;
                Quaternion rotation = leg.contact ? leg.rotation : leg.currentRotation;
                if (stepping && i == swing)
                {
                    float t = SwingProgress;
                    goal = Vector3.Lerp(leg.start, leg.goal, t * t * (3f - 2f * t));
                    goal.y += 4f * t * (1f - t) * lift;
                    rotation = Quaternion.Slerp(leg.startRotation, leg.rotation, t);
                }
                else if (!leg.contact)
                {
                    // A released trailing leg is free, not a fictional anchor.
                    // Bring it under the moving pelvis before its next catch.
                    Vector3 free = actor.TransformPoint(leg.neutral) - actor.forward * .07f;
                    free.y = leg.anchor.y + Mathf.Max(.05f, lift * .8f);
                    goal = Vector3.MoveTowards(leg.currentWorld, free, dt * 4.5f);
                }
                anatomy.Solve(i == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg,
                    i == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg,
                    leg.thigh, leg.knee, leg.foot, goal, actor.forward + actor.right * (i == 0 ? -.12f : .12f), 1f, false);
                leg.foot.rotation = rotation;
                leg.currentWorld = leg.foot.position; leg.currentRotation = rotation;
                leg.error = Vector3.Distance(leg.currentWorld, goal);
                if (leg.contact)
                {
                    if (!ActualContact(leg, out float error)) LoseContact(leg, error);
                    else FootError = Mathf.Max(FootError, leg.error);
                }
            }
        }
        bool Touchdown(Leg leg)
        {
            if (clock < duration || leg.error > .035f || !Ground(leg.currentWorld, out var floor)) return false;
            float soleDistance = Vector3.Dot(leg.currentWorld - floor.point, floor.normal) + SoleBottom(leg, leg.currentRotation, floor.normal);
            return Mathf.Abs(soleDistance) <= .03f && floor.normal.y > .65f;
        }
        public void Solve(ReactionProfile settings)
        {
            if (reactions == null || !reactions.IsStumbling) { captured = false; return; }
            if (!captured || sequence != reactions.StumbleSequence) Capture();
            if (!captured) return;
            float elapsed = reactions.StumbleElapsed;
            float dt = Mathf.Clamp(elapsed - previousTime, 0f, .1f); previousTime = elapsed;
            float acceptance = settings != null ? Mathf.Clamp(settings.RecoveryPlantDuration, .04f, .3f) : .12f;
            plantRemaining = Mathf.Max(0f, plantRemaining - dt);
            for (int i = 0; i < 2; i++)
            {
                var leg = legs[i];
                if (!leg.contact) continue;
                if (!Ground(leg.anchor, out var floor) || Mathf.Abs(Vector3.Dot(leg.anchor - floor.point, floor.normal) + SoleBottom(leg, leg.rotation, floor.normal)) > .045f)
                { LoseContact(leg, leg.error); continue; }
                leg.load = Mathf.MoveTowards(leg.load, 1f, dt / acceptance);
            }
            CompensateSupport(dt);
            MeasureSupport(settings, dt);
            float margin = settings != null ? Mathf.Max(0f, settings.RecoverySupportMargin) : .025f;
            bool needsCatch = supportOutside > -margin || Mathf.Max(ReachPressure(0), ReachPressure(1)) > .7f;
            bool airborne = !legs[0].contact || !legs[1].contact;
            // An accepted contact always gets its load interval. High demand
            // cannot bypass it and replay another airborne leg immediately.
            if (!stepping && plantRemaining <= 0f && reactions.GiveWayProgress < .72f && (needsCatch || airborne)) StartStep(settings);
            if (stepping)
            {
                clock += dt;
                if (clock > duration)
                {
                    // A missed target remains airborne. Bring it towards a
                    // reachable patch without declaring a fictional landing.
                    var leg = legs[swing];
                    Vector3 target = ReachableGoal(leg, leg.goal, Vector3.zero, 0f);
                    target = Vector3.MoveTowards(leg.goal, target, dt * .7f);
                    if (Landing(leg, target, leg.rotation, out var adjusted)) leg.goal = adjusted;
                }
            }
            SolveLegs(dt);
            float validCapacity = 0f;
            for (int i = 0; i < 2; i++)
                if (legs[i].contact) validCapacity += legs[i].load * .7f * (Injured(i) ? .55f : 1f);
            // Smoothing must not preserve force from a contact which the
            // anatomical solve has just proved to be unreachable or airborne.
            SupportLoad = Mathf.Min(SupportLoad, Mathf.Clamp01(validCapacity));
            if (validCapacity <= .001f) SupportAcceleration = Vector3.zero;
            else SupportAcceleration = Vector3.ClampMagnitude(SupportAcceleration, 4f * SupportLoad);
            if (stepping && Touchdown(legs[swing]))
            {
                var leg = legs[swing];
                // Use the achieved contact, never an unreachable requested IK point.
                leg.anchor = leg.currentWorld; leg.rotation = leg.currentRotation;
                leg.contact = true; leg.load = 0f;
                LastContactLeft = swing == 0;
                stepping = false; Steps++; plantRemaining = acceptance;
                LandingImpact = Mathf.Clamp01(.35f + Planar(centerVelocity).magnitude * .12f);
            }
        }
    }
}
