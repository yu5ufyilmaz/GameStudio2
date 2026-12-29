using UnityEngine;

namespace Gelibolu.Combat
{
    /// <summary>World-space impact data. Damage and impulse are independent units.</summary>
    public readonly struct DamageHit
    {
        public readonly Vector3 Point, Direction;
        public readonly float Damage, Impulse;
        public readonly GameObject Instigator;
        public readonly Collider Collider;

        public DamageHit(float damage, float impulse, Vector3 point, Vector3 direction,
            GameObject instigator = null, Collider collider = null)
        {
            Damage = damage;
            Impulse = impulse;
            Point = point;
            Direction = Finite(direction) && direction.sqrMagnitude > .000001f ? direction.normalized : direction;
            Instigator = instigator;
            Collider = collider;
        }

        public bool IsValid => Finite(Damage) && Finite(Impulse) && Damage >= 0f && Impulse >= 0f
            && (Damage > 0f || Impulse > 0f) && Finite(Point) && Finite(Direction);

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
    }

    public interface IDamageReceiver
    {
        void ReceiveHit(in DamageHit hit);
    }
}
