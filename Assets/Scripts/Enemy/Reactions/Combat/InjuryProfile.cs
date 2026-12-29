using System;
using UnityEngine;

namespace Gelibolu.Combat
{
    public enum BodyRegionGroup
    {
        Head,
        Torso,
        Abdomen,
        Pelvis,
        Arms,
        Legs
    }

    [Serializable]
    public struct BodyRegionRule
    {
        public BodyRegion Region;
        [Min(0f)] public float DamageMultiplier;
        [Tooltip("Kritik bölge mi? Kritik bölgelere gelen hasar doğrudan savrulma (stumble) başlatır.")]
        public bool IsCriticalRegion;

        [HideInInspector, Min(1f)] public float MaximumHealth;
        [HideInInspector, Min(0f)] public float VitalityMultiplier;
        [HideInInspector] public bool FatalWhenDestroyed;
        [HideInInspector] public bool FatalOnDamage;
        [HideInInspector, Min(0f)] public float BleedPerDamage;
        [HideInInspector, Min(0f)] public float MaximumBleedRate;
        [HideInInspector, Min(0f)] public float BleedDuration;
        [HideInInspector, Min(0f)] public float BalanceLossPerDamage;

        public BodyRegionRule Sanitized()
        {
            var rule = this;
            rule.MaximumHealth = InjuryProfile.Safe(rule.MaximumHealth, 1f, 100000f, DefaultMaxHealth(rule.Region));
            rule.DamageMultiplier = InjuryProfile.Safe(rule.DamageMultiplier, 0f, 100f, 1f);
            rule.VitalityMultiplier = InjuryProfile.Safe(rule.VitalityMultiplier, 0f, 100f, DefaultVitalityMultiplier(rule.Region));
            // Kanama sistemi devre dışı bırakıldı.
            rule.BleedPerDamage = 0f;
            rule.MaximumBleedRate = 0f;
            rule.BleedDuration = 0f;
            rule.BalanceLossPerDamage = InjuryProfile.Safe(rule.BalanceLossPerDamage, 0f, 1f, 0f);
            return rule;
        }

        internal static float DefaultMaxHealth(BodyRegion region)
            => region == BodyRegion.Head ? 35f : region == BodyRegion.Torso || region == BodyRegion.Abdomen ? 100f : 60f;

        internal static float DefaultVitalityMultiplier(BodyRegion region)
            => region.IsArm() ? .35f : region.IsLeg() ? .5f : region == BodyRegion.Head ? 1f : .65f;

        internal static bool DefaultIsCritical(BodyRegion region)
            => region == BodyRegion.Head || region == BodyRegion.Torso || region == BodyRegion.Abdomen || region == BodyRegion.Pelvis;
    }

    [CreateAssetMenu(menuName = "Gelibolu/Combat/Injury Profile", fileName = "InjuryProfile")]
    public sealed class InjuryProfile : ScriptableObject
    {
        [Min(1f)] public float MaximumVitality = 100f;
        [HideInInspector, Min(0f)] public float FatalTrunkReactionDuration;
        [HideInInspector, Min(0f)] public float BalanceRecoveryPerSecond = .45f;
        [HideInInspector, Min(0f)] public float BalanceRecoveryDelay = .8f;
        [HideInInspector, Min(0f)] public float ImpulseBalanceLoss = .004f;
        [HideInInspector, Range(0f, 1f)] public float LegInjuryBalancePenalty = 0f;
        [HideInInspector, Range(0f, 1f)] public float PelvisInjuryBalancePenalty = 0f;
        [HideInInspector] public bool CriticalFlagsInitialized = true;
        public BodyRegionRule[] Regions = CreateDefaultRules();

        static readonly BodyRegionRule[] Defaults = CreateDefaultRules();

        void OnEnable()
        {
            EnsureRegionsComplete();
        }

        public BodyRegionRule GetRule(BodyRegion region)
        {
            if (Regions != null)
                foreach (var rule in Regions)
                    if (rule.Region == region) return rule.Sanitized();
            return DefaultRule(region);
        }

        public static BodyRegionRule DefaultRule(BodyRegion region)
        {
            int index = (int)region;
            return Defaults[index >= 0 && index < Defaults.Length ? index : (int)BodyRegion.Torso];
        }

        public static bool BelongsToGroup(BodyRegion region, BodyRegionGroup group)
        {
            switch (group)
            {
                case BodyRegionGroup.Head: return region == BodyRegion.Head;
                case BodyRegionGroup.Torso: return region == BodyRegion.Torso;
                case BodyRegionGroup.Abdomen: return region == BodyRegion.Abdomen;
                case BodyRegionGroup.Pelvis: return region == BodyRegion.Pelvis;
                case BodyRegionGroup.Arms: return region.IsArm();
                case BodyRegionGroup.Legs: return region.IsLeg();
                default: return false;
            }
        }

        public void GetGroupSettings(BodyRegionGroup group, out float damageMultiplier, out bool isCritical)
        {
            EnsureRegionsComplete();
            BodyRegion representative = RepresentativeRegion(group);
            var rule = GetRule(representative);
            damageMultiplier = rule.DamageMultiplier;
            isCritical = rule.IsCriticalRegion;
        }

        public void SetGroupSettings(BodyRegionGroup group, float damageMultiplier, bool isCritical)
        {
            EnsureRegionsComplete();
            damageMultiplier = Safe(damageMultiplier, 0f, 10f, 1f);
            for (int i = 0; i < Regions.Length; i++)
            {
                if (!BelongsToGroup(Regions[i].Region, group)) continue;
                var rule = Regions[i];
                rule.DamageMultiplier = damageMultiplier;
                rule.IsCriticalRegion = isCritical;
                Regions[i] = rule.Sanitized();
            }
        }

        public static BodyRegion RepresentativeRegion(BodyRegionGroup group)
        {
            switch (group)
            {
                case BodyRegionGroup.Head: return BodyRegion.Head;
                case BodyRegionGroup.Torso: return BodyRegion.Torso;
                case BodyRegionGroup.Abdomen: return BodyRegion.Abdomen;
                case BodyRegionGroup.Pelvis: return BodyRegion.Pelvis;
                case BodyRegionGroup.Arms: return BodyRegion.LeftUpperArm;
                case BodyRegionGroup.Legs: return BodyRegion.LeftThigh;
                default: return BodyRegion.Torso;
            }
        }

        public void EnsureRegionsComplete()
        {
            if (Regions == null || Regions.Length < BodyRegions.Count)
            {
                var updated = CreateDefaultRules();
                if (Regions != null)
                {
                    foreach (var existing in Regions)
                    {
                        int idx = (int)existing.Region;
                        if (idx >= 0 && idx < updated.Length) updated[idx] = existing.Sanitized();
                    }
                }
                Regions = updated;
            }
            bool anyCritical = false;
            for (int i = 0; i < Regions.Length; i++)
            {
                Regions[i] = Regions[i].Sanitized();
                anyCritical |= Regions[i].IsCriticalRegion;
            }
            if (!CriticalFlagsInitialized || !anyCritical)
            {
                for (int i = 0; i < Regions.Length; i++)
                {
                    var rule = Regions[i];
                    rule.IsCriticalRegion = BodyRegionRule.DefaultIsCritical(rule.Region);
                    Regions[i] = rule;
                }
                CriticalFlagsInitialized = true;
            }
        }

        static BodyRegionRule[] CreateDefaultRules()
        {
            var rules = new BodyRegionRule[BodyRegions.Count];
            for (int i = 0; i < rules.Length; i++)
            {
                var region = (BodyRegion)i;
                bool leg = region.IsLeg(), arm = region.IsArm();
                rules[i] = new BodyRegionRule
                {
                    Region = region,
                    MaximumHealth = BodyRegionRule.DefaultMaxHealth(region),
                    DamageMultiplier = region == BodyRegion.Head ? 2.5f : arm ? .65f : leg ? .85f : 1f,
                    VitalityMultiplier = BodyRegionRule.DefaultVitalityMultiplier(region),
                    IsCriticalRegion = BodyRegionRule.DefaultIsCritical(region),
                    FatalWhenDestroyed = region == BodyRegion.Head || region == BodyRegion.Torso,
                    FatalOnDamage = region == BodyRegion.Head,
                    BleedPerDamage = 0f,
                    MaximumBleedRate = 0f,
                    BleedDuration = 0f,
                    BalanceLossPerDamage = 0f
                };
            }
            return rules;
        }

        void OnValidate()
        {
            MaximumVitality = Safe(MaximumVitality, 1f, 100000f, 100f);
            BalanceRecoveryPerSecond = Safe(BalanceRecoveryPerSecond, 0f, 100f, .45f);
            BalanceRecoveryDelay = Safe(BalanceRecoveryDelay, 0f, 60f, .8f);
            ImpulseBalanceLoss = Safe(ImpulseBalanceLoss, 0f, 1f, .004f);
            LegInjuryBalancePenalty = 0f;
            PelvisInjuryBalancePenalty = 0f;
            if (Regions == null) return;
            for (int i = 0; i < Regions.Length; i++) Regions[i] = Regions[i].Sanitized();
        }

        internal static float Safe(float value, float minimum, float maximum, float fallback)
            => float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, minimum, maximum);
    }
}
