using System;
using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    [Serializable]
    public sealed class PhysicalBone
    {
        public HumanBodyBones Bone;
        public BodyRegion Region;
        public Transform Transform;
        public Rigidbody Body;
        public ConfigurableJoint Joint;
    }

    public enum ReactionState { Animated, Staggering, Falling, Ragdoll, Protecting, Grounded, GettingUp, LegStumbling, Incapacitated, TrunkStumbling }

    public enum ProtectiveReaction { None, GuardArm, ClutchLeg, CurlAbdomen, GuardChest, GuardHead }
    public enum StandingWoundPhase { None, Pain, Struggling, GivingWay, Recovering }
}
