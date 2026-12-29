using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    public enum FallReflexPhase { None, RecoverBalance, BraceImpact, ProtectWound }

    internal sealed class ActorFallReflex
    {
        readonly ActorPhysicsRig rig;
        readonly DamageReceiver damage;
        readonly Rigidbody hips, chest;
        readonly Vector3 hipUp;
        readonly RaycastHit[] hits = new RaycastHit[32];
        float clock, initialHeight;
        BodyRegion injury;
        public FallReflexPhase Phase { get; private set; }
        public Vector3 LeftGoal { get; private set; }
        public Vector3 RightGoal { get; private set; }
        public Vector3 StepGoal { get; private set; }
        public bool StepLeft { get; private set; }
        public float Weight { get; private set; }
        public Rigidbody Chest => chest;
        public bool TouchedWithHand { get; private set; }

        public ActorFallReflex(ActorPhysicsRig owner)
        {
            rig = owner; damage = owner.GetComponent<DamageReceiver>();
            hips = owner.Hips != null ? owner.Hips.GetComponent<Rigidbody>() : null;
            chest = owner.FindBody(BodyRegion.Torso, owner.transform.position);
            hipUp = hips != null ? Quaternion.Inverse(hips.rotation) * owner.transform.up : Vector3.up;
        }
        public void Begin(BodyRegion region)
        {
            Stop(); injury = region;
            if (hips == null || chest == null || damage == null || damage.IsDead || rig.Animator == null || !rig.Animator.isHuman) return;
            initialHeight = Ground(hips.position + Vector3.up * .1f, 2f, out var floor) ? hips.position.y - floor.point.y : .9f;
            Phase = FallReflexPhase.RecoverBalance;
        }
        public void Stop() { Phase = FallReflexPhase.None; clock = Weight = 0f; TouchedWithHand = false; }
        bool Supported(HumanBodyBones bone)
        {
            var hand = rig.Animator.GetBoneTransform(bone);
            var body = hand != null ? hand.GetComponentInParent<Rigidbody>() : null;
            if (body == null || body.linearVelocity.magnitude > 1f) return false;
            if (Ground(hand.position + Vector3.up * .04f, .24f, out var floor) && hand.position.y - floor.point.y < .18f) return true;
            return Ground(body.worldCenterOfMass + Vector3.up * .04f, .2f, out floor) && body.worldCenterOfMass.y - floor.point.y < .14f;
        }
        bool Ground(Vector3 origin, float length, out RaycastHit result)
        {
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, length, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity; result = default;
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(rig.transform) && hits[i].collider.GetComponentInParent<ActorPhysicsRig>() == null
                    && hits[i].normal.y > .6f && hits[i].distance < nearest)
                { nearest = hits[i].distance; result = hits[i]; }
            return nearest < float.PositiveInfinity;
        }
        public void Tick(ReactionProfile profile)
        {
            if (Phase == FallReflexPhase.None) return;
            if (!rig.IsPhysical || damage == null || damage.IsDead || profile == null || !profile.EnableFallReflexes) { Stop(); return; }
            float dt = Time.fixedDeltaTime; clock += dt;
            if (Phase == FallReflexPhase.ProtectWound)
            {
                Weight = Mathf.MoveTowards(Weight, 0f, dt / .25f);
                for (int side = 0; side < 2; side++)
                {
                    var shoulder = rig.Animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    Vector3 goal = shoulder.position + rig.transform.right * (side == 0 ? -.12f : .12f);
                    if (Ground(goal + Vector3.up * .15f, 1.4f, out var supportFloor)) goal.y = supportFloor.point.y + .075f;
                    if (side == 0) LeftGoal = goal; else RightGoal = goal;
                }
                return;
            }
            bool floorFound = Ground(chest.position + Vector3.up * .2f, 2f, out var floor);
            float height = floorFound ? chest.position.y - floor.point.y : 2f;
            if (Phase == FallReflexPhase.RecoverBalance && clock >= profile.BalanceReflexTime) Phase = FallReflexPhase.BraceImpact;
            bool landed = floorFound && (height < .55f || hips.position.y - floor.point.y < .32f);
            bool handSupport = Supported(HumanBodyBones.LeftHand) || Supported(HumanBodyBones.RightHand);
            TouchedWithHand |= handSupport;
            landed |= handSupport;
            bool balanced = hips.linearVelocity.sqrMagnitude < .16f && chest.linearVelocity.sqrMagnitude < .25f
                && hips.angularVelocity.sqrMagnitude < .25f && chest.angularVelocity.sqrMagnitude < .64f;
            if (balanced) landed |= Supported(HumanBodyBones.LeftFoot) || Supported(HumanBodyBones.RightFoot);
            if (Phase == FallReflexPhase.BraceImpact && (clock > profile.MaximumBraceTime && landed
                || clock > .6f && height < .3f && Mathf.Abs(chest.linearVelocity.y) < .8f))
                Phase = FallReflexPhase.ProtectWound;
            Weight = Mathf.MoveTowards(Weight, Phase == FallReflexPhase.ProtectWound ? 0f : 1f, dt / .12f);
            Vector3 horizontal = Vector3.ProjectOnPlane(hips.linearVelocity, Vector3.up);
            Vector3 direction = horizontal.sqrMagnitude > .09f ? horizontal.normalized : rig.transform.forward;
            Vector3 lateral = rig.transform.right;
            Vector3 landing = chest.position + horizontal * profile.BraceLookAhead + direction * .2f;
            if (floorFound) landing.y = floor.point.y + .075f;
            LeftGoal = landing - lateral * .22f; RightGoal = landing + lateral * .22f;
            if (Phase != FallReflexPhase.RecoverBalance) return;
            // Only a foot that is actually near ground may support the pelvis.
            StepLeft = injury.IsLeg() && !injury.IsLeftLeg();
            var foot = rig.Animator.GetBoneTransform(StepLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (foot == null) return;
            var support = rig.FindBody(StepLeft ? BodyRegion.LeftShin : BodyRegion.RightShin, foot.position);
            StepGoal = foot.position + Vector3.ClampMagnitude(horizontal * .12f, .24f) + Vector3.up * .04f;
            LeftGoal = chest.position - rig.transform.right * .38f + direction * .22f;
            RightGoal = chest.position + rig.transform.right * .38f + direction * .22f;
            if (support == null || !Ground(foot.position + Vector3.up * .05f, .2f, out var contact)) return;
            float deficit = Mathf.Max(0f, initialHeight - (hips.position.y - contact.point.y));
            float force = Mathf.Clamp(deficit * 300f - hips.linearVelocity.y * 35f, 0f, profile.MaximumRecoverySupportForce);
            Vector3 push = Vector3.up * force;
            hips.AddForceAtPosition(push, hips.worldCenterOfMass); support.AddForceAtPosition(-push, foot.position);
            Vector3 torque = Vector3.ClampMagnitude(Vector3.Cross(hips.rotation * hipUp, Vector3.up) * 25f - hips.angularVelocity * 3f, 25f);
            hips.AddTorque(torque); support.AddTorque(-torque);
        }
    }
}
