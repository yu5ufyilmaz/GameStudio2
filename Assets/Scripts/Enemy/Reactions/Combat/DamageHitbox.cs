using UnityEngine;

namespace Gelibolu.Combat
{
    /// <summary>Attach to a bone collider; anatomy, injury and physics remain separate.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Collider))]
    [AddComponentMenu("Gelibolu/Combat/Damage Hitbox")]
    public sealed class DamageHitbox : MonoBehaviour, IDamageReceiver
    {
        public DamageReceiver Receiver;
        public BodyRegion Region = BodyRegion.Torso;
        public Rigidbody Body;

        void Awake() => ResolveReferences();

        public void ResolveReferences()
        {
            if (Receiver == null) Receiver = GetComponentInParent<DamageReceiver>();
            var collider = GetComponent<Collider>();
            if (Body == null && collider != null) Body = collider.attachedRigidbody;
        }

        public void ReceiveHit(in DamageHit hit)
        {
            if (!isActiveAndEnabled || !hit.IsValid) return;
            if (Receiver == null) ResolveReferences();
            if (Receiver != null) Receiver.ReceiveHit(hit, this);
        }
    }
}
