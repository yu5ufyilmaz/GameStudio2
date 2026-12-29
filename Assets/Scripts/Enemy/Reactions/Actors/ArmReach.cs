using UnityEngine;

namespace Gelibolu.Actors
{
    // Eli bir noktaya götürür ve avucu istenen yöne çevirir. Omuz ve dirsek döner, kemikler uzamaz.
    internal sealed class ArmReach
    {
        readonly Transform[] bones;
        readonly ActorLimbAnatomy anatomy;
        readonly Vector3 leftPalmNormal, rightPalmNormal;

        /// <summary>Omuzdan bileğe uzunluk (metre).</summary>
        public float Length { get; }

        public ArmReach(Transform[] bones, ActorLimbAnatomy anatomy)
        {
            this.bones = bones; this.anatomy = anatomy;
            Transform upper = Bone(HumanBodyBones.LeftUpperArm), lower = Bone(HumanBodyBones.LeftLowerArm), hand = Bone(HumanBodyBones.LeftHand);
            Length = upper != null && lower != null && hand != null
                ? Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position) : .5f;
            leftPalmNormal = PalmNormal(true);
            rightPalmNormal = PalmNormal(false);
        }

        public Transform Bone(HumanBodyBones bone) => bones[(int)bone];
        public Transform Hand(bool left) => Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        public Transform Finger(bool left) => Bone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);

        // Avucun baktığı yön, elin kendi ekseninde
        Vector3 PalmNormal(bool left)
        {
            Transform hand = Hand(left);
            Transform index = Bone(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            Transform little = Bone(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            if (hand == null || index == null || little == null) return Vector3.zero;
            Vector3 normal = Vector3.Cross(index.position - hand.position, little.position - hand.position) * (left ? 1f : -1f);
            return hand.InverseTransformDirection(normal.normalized);
        }

        public Vector3 PalmFacing(bool left) => Hand(left).rotation * (left ? leftPalmNormal : rightPalmNormal);

        public void Reach(bool left, Vector3 palmGoal, Vector3 elbow, Vector3 palmFacing, float weight, bool isFist = false)
        {
            Transform hand = Hand(left), finger = Finger(left);
            Vector3 normal = left ? leftPalmNormal : rightPalmNormal;
            Transform lower = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            if (hand == null || lower == null || weight <= .001f) return;
            Quaternion handFrom = hand.localRotation;
            Solve(left, elbow, weight, () =>
            {
                // Bilek ön kolun devamında durur, sonra avuç yaraya döner
                hand.localRotation = handFrom;
                if (finger == null || normal == Vector3.zero) return palmGoal;
                Vector3 along = (hand.position - lower.position).normalized;
                hand.rotation = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(finger.position - hand.position, along), 60f) * hand.rotation;
                float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(hand.rotation * normal, along), Vector3.ProjectOnPlane(palmFacing, along), along);
                hand.rotation = Quaternion.AngleAxis(Mathf.Clamp(roll, -85f, 85f), along) * hand.rotation;
                // Yumrukta bilek kırılmaz, ön kolun devamında kalır
                if (!isFist) hand.rotation = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(hand.rotation * normal, palmFacing), 35f) * hand.rotation;
                return palmGoal - (finger.position - hand.position) * .6f;
            });
        }

        /// <summary>Eli verilen dönüşte tutar; grip, elin üstünde palmGoal'e gelecek noktadır (dünya uzayında, ele göre).</summary>
        public void Hold(bool left, Vector3 goal, Quaternion handRotation, Vector3 grip, Vector3 elbow, float weight)
        {
            Transform hand = Hand(left);
            if (hand == null || weight <= .001f) return;
            Solve(left, elbow, weight, () => { hand.rotation = handRotation; return goal - grip; });
        }

        /// <summary>Bacağı bileğe uzatır; ayağın dönüşü dünya uzayında verilir.</summary>
        public void Step(bool left, Vector3 ankle, Vector3 knee, Quaternion footRotation, float weight)
        {
            HumanBodyBones upperBone = left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg;
            HumanBodyBones lowerBone = left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
            Transform upper = Bone(upperBone), lower = Bone(lowerBone), foot = Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (upper == null || lower == null || foot == null || weight <= .001f) return;
            Quaternion footFrom = foot.rotation;
            anatomy.Solve(upperBone, lowerBone, upper, lower, foot, Vector3.Lerp(foot.position, ankle, weight), knee, 1f, false);
            foot.rotation = Quaternion.Slerp(footFrom, footRotation, weight);
        }

        void Solve(bool left, Vector3 elbow, float weight, System.Func<Vector3> poseHand)
        {
            HumanBodyBones upperBone = left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm;
            HumanBodyBones lowerBone = left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
            Transform upper = Bone(upperBone), lower = Bone(lowerBone), hand = Hand(left);
            if (upper == null || lower == null) return;
            Quaternion upperFrom = upper.localRotation, lowerFrom = lower.localRotation, handFrom = hand.localRotation;
            for (int pass = 0; pass < 3; pass++)
            {
                Vector3 wrist = poseHand();
                anatomy.Solve(upperBone, lowerBone, upper, lower, hand, wrist, elbow, 1f, false);
            }
            poseHand();
            upper.localRotation = Quaternion.Slerp(upperFrom, upper.localRotation, weight);
            lower.localRotation = Quaternion.Slerp(lowerFrom, lower.localRotation, weight);
            hand.localRotation = Quaternion.Slerp(handFrom, hand.localRotation, weight);
        }
    }
}
