using System;
using UnityEngine;

namespace Gelibolu.Combat
{
    /// <summary>Owns injury state only. Animation, physics, AI and blood subscribe independently.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Gelibolu/Combat/Damage Receiver")]
    public sealed class DamageReceiver : MonoBehaviour, IDamageReceiver
    {
        public const int RegionCount = BodyRegions.Count;
        public InjuryProfile Profile;
        [Tooltip("Can ve ölüm başka bir bileşende (EnemyHealth). Burada sadece yaralar ve denge tutulur.")]
        public bool ExternalVitality;
        public bool IsDead { get; private set; }
        public bool IsDying { get; private set; }
        float deathDelay;
        public bool HasReceivedHit { get; private set; }
        public float Vitality { get; private set; }
        public float MaximumVitality { get; private set; }
        public float Balance { get; private set; } = 1f;
        public event Action<DamageHit, DamageHitbox> HitReceived;
        public event Action Died;
        public event Action<BodyRegion> BleedingStarted, BleedingStopped, InjuryChanged;
        public event Action ResetPerformed;

        struct RegionState
        {
            public float health, maximumHealth, bleedRate, bleedRemaining;
            public int woundCount;
        }
        readonly RegionState[] regions = new RegionState[RegionCount];
        InjuryProfile initializedProfile;
        bool initialized;
        float recoveryDelay;
        Transform anatomyHips, anatomyHead, leftFoot, rightFoot;
        float abdomenHeight = .48f;

        public void ConfigureAnatomy(Animator animator, float splitHeight)
        {
            abdomenHeight = Mathf.Clamp01(splitHeight);
            bool human = animator != null && animator.isHuman;
            anatomyHips = human ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            anatomyHead = human ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            leftFoot = human ? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            rightFoot = human ? animator.GetBoneTransform(HumanBodyBones.RightFoot) : null;
        }

        // Resolve before physiology and reuse in every presentation subscriber.
        // Compound foot colliders keep the existing shin Rigidbody and joints.
        public BodyRegion ResolveRegion(in DamageHit hit, DamageHitbox hitbox)
        {
            BodyRegion region = (BodyRegion)Index(hitbox != null ? hitbox.Region : BodyRegion.Torso);
            Transform collider = hit.Collider != null ? hit.Collider.transform : null;
            if (region == BodyRegion.LeftShin && collider != null && leftFoot != null && collider.IsChildOf(leftFoot)) return BodyRegion.LeftFoot;
            if (region == BodyRegion.RightShin && collider != null && rightFoot != null && collider.IsChildOf(rightFoot)) return BodyRegion.RightFoot;
            if ((region == BodyRegion.Torso || region == BodyRegion.Pelvis) && anatomyHips != null && anatomyHead != null)
            {
                Vector3 axis = anatomyHead.position - anatomyHips.position;
                if (axis.sqrMagnitude > .0001f)
                {
                    float height = Vector3.Dot(hit.Point - anatomyHips.position, axis) / axis.sqrMagnitude;
                    if (height <= abdomenHeight && (region == BodyRegion.Torso || height > .08f)) return BodyRegion.Abdomen;
                }
            }
            return region;
        }

        public float GetLegImpairment(bool left) => Mathf.Max(GetImpairment(left ? BodyRegion.LeftThigh : BodyRegion.RightThigh),
            Mathf.Max(GetImpairment(left ? BodyRegion.LeftShin : BodyRegion.RightShin), GetImpairment(left ? BodyRegion.LeftFoot : BodyRegion.RightFoot)));

        // Kalıcı bacak/pelvis denge cezası devre dışı bırakıldı.
        public float BalanceCapacity
        {
            get
            {
                EnsureInitialized();
                return IsDead ? 0f : 1f;
            }
        }

        void OnEnable() => ResetState();
        void Update() => Tick(Time.deltaTime);

        void OnDisable()
        {
            for (int i = 0; i < regions.Length; i++) StopBleeding(i);
        }

        public void ResetState()
        {
            initializedProfile = Profile;
            initialized = true;
            MaximumVitality = Profile != null ? InjuryProfile.Safe(Profile.MaximumVitality, 1f, 100000f, 100f) : 100f;
            Vitality = MaximumVitality;
            Balance = 1f;
            IsDead = false;
            IsDying = false; deathDelay = 0f;
            HasReceivedHit = false;
            recoveryDelay = 0f;
            for (int i = 0; i < regions.Length; i++)
            {
                float health = Rule((BodyRegion)i).MaximumHealth;
                regions[i] = new RegionState { health = health, maximumHealth = health, bleedRate = 0f, bleedRemaining = 0f };
            }
            ResetPerformed?.Invoke();
        }

        /// <summary>Yaralar silinir; gövde ve fizik olduğu gibi kalır.</summary>
        public void HealInjuries()
        {
            EnsureInitialized();
            if (IsDead || IsDying) return;
            for (int i = 0; i < regions.Length; i++) regions[i].health = regions[i].maximumHealth;
        }

        public BodyRegionInjury GetInjury(BodyRegion region)
        {
            EnsureInitialized();
            int index = Index(region);
            var state = regions[index];
            return new BodyRegionInjury((BodyRegion)index, state.health, state.maximumHealth,
                0f, 0f, state.woundCount);
        }
        public float GetRegionHealth(BodyRegion region) => GetInjury(region).Health;
        public float GetBleedRate(BodyRegion region) => 0f;
        public float GetImpairment(BodyRegion region) => GetInjury(region).Impairment;

        public void ReceiveHit(in DamageHit hit)
        {
            DamageHitbox box = hit.Collider != null ? hit.Collider.GetComponentInParent<DamageHitbox>() : null;
            if (box != null && box.Receiver == null) box.ResolveReferences();
            ReceiveHit(hit, box != null && box.Receiver == this ? box : null);
        }

        public void ReceiveHit(in DamageHit hit, DamageHitbox hitbox)
        {
            if (!isActiveAndEnabled || !hit.IsValid || hitbox != null && hitbox.Receiver != this) return;
            EnsureInitialized();
            HasReceivedHit = true;
            if (IsDead) { HitReceived?.Invoke(hit, hitbox); return; }
            int index = Index(ResolveRegion(hit, hitbox));
            BodyRegion region = (BodyRegion)index;
            var rule = Rule(region);
            var state = regions[index];
            float damage = Mathf.Min(1000000f, hit.Damage * rule.DamageMultiplier);
            if (damage > 0f)
            {
                state.health = Mathf.Max(0f, state.health - damage);
                state.woundCount = state.woundCount < int.MaxValue ? state.woundCount + 1 : int.MaxValue;
                // Kanama hesaplaması devre dışı bırakıldı.
                state.bleedRate = 0f;
                state.bleedRemaining = 0f;
                regions[index] = state;
                if (!ExternalVitality) Vitality = Mathf.Max(0f, Vitality - damage * rule.VitalityMultiplier);
            }
            float impulseLoss = Profile != null ? InjuryProfile.Safe(Profile.ImpulseBalanceLoss, 0f, 1f, .004f) : .004f;
            Balance = Mathf.Min(BalanceCapacity, Mathf.Clamp01(Balance - damage * rule.BalanceLossPerDamage - hit.Impulse * impulseLoss));
            recoveryDelay = Profile != null ? InjuryProfile.Safe(Profile.BalanceRecoveryDelay, 0f, 60f, .8f) : .8f;
            if (!ExternalVitality && (Vitality <= 0f || damage > 0f && rule.FatalOnDamage || state.health <= 0f && rule.FatalWhenDestroyed)
                && (!IsDying || damage > 0f && (region == BodyRegion.Head || rule.FatalOnDamage)))
            {
                float delay = Profile != null && region.IsTrunk() ? InjuryProfile.Safe(Profile.FatalTrunkReactionDuration, 0f, 10f, 0f) : 0f;
                if (delay > 0f)
                {
                    deathDelay = IsDying ? Mathf.Min(deathDelay, delay) : delay;
                    IsDying = true; Balance = 0f;
                }
                else Die();
            }
            // Death activates the ragdoll before this impulse is applied.
            HitReceived?.Invoke(hit, hitbox);
            if (damage > 0f) InjuryChanged?.Invoke(region);
        }

        public void Tick(float deltaTime)
        {
            if (!isActiveAndEnabled || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime <= 0f) return;
            EnsureInitialized();
            if (IsDead) return;
            if (IsDying)
            {
                deathDelay = Mathf.Max(0f, deathDelay - deltaTime);
                if (deathDelay <= 0f) Die();
                return;
            }
            if (Vitality <= 0f) { Die(); return; }
            float recoveryTime = Mathf.Max(0f, deltaTime - recoveryDelay);
            recoveryDelay = Mathf.Max(0f, recoveryDelay - deltaTime);
            float recovery = Profile != null ? InjuryProfile.Safe(Profile.BalanceRecoveryPerSecond, 0f, 100f, .45f) : .45f;
            Balance = Mathf.MoveTowards(Balance, BalanceCapacity, recovery * recoveryTime);
        }

        void StopBleeding(int index)
        {
            if (regions[index].bleedRate <= 0f) return;
            var state = regions[index];
            state.bleedRate = state.bleedRemaining = 0f;
            regions[index] = state;
            BleedingStopped?.Invoke((BodyRegion)index);
        }

        /// <summary>The actor is doomed but still fights for its balance until the delay ends.</summary>
        public void BeginDying(float delay)
        {
            EnsureInitialized();
            if (IsDead) return;
            if (delay <= 0f) { Die(); return; }
            deathDelay = IsDying ? Mathf.Min(deathDelay, delay) : delay;
            IsDying = true; Balance = 0f;
        }

        public void Die()
        {
            if (IsDead) return;
            IsDead = true;
            IsDying = false; deathDelay = 0f;
            Vitality = Balance = 0f;
            Died?.Invoke();
        }
        void EnsureInitialized() { if (!initialized || initializedProfile != Profile) ResetState(); }
        BodyRegionRule Rule(BodyRegion region) => Profile != null ? Profile.GetRule(region) : InjuryProfile.DefaultRule(region);
        static int Index(BodyRegion region) => (int)region >= 0 && (int)region < RegionCount ? (int)region : (int)BodyRegion.Torso;
    }
}
