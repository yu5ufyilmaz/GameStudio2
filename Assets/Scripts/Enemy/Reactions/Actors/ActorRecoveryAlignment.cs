using UnityEngine;

namespace Gelibolu.Actors
{
    internal static class ActorRecoveryAlignment
    {
        // Start-pose calibration is in actor-local space. Convert it as a vector
        // at the intended facing, including scale and a transformed parent.
        public static Vector3 Offset(Transform actor, Quaternion facing, Vector3 localPoint)
        {
            Transform parent = actor.parent;
            Quaternion localFacing = parent != null ? Quaternion.Inverse(parent.rotation) * facing : facing;
            Vector3 offset = localFacing * Vector3.Scale(actor.localScale, localPoint);
            return parent != null ? parent.TransformVector(offset) : offset;
        }
    }
}
