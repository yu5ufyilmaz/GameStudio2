using System;
using Gelibolu.Combat;
using UnityEngine;

namespace Gelibolu.Actors
{
    /// <summary>Arbitrates protective behaviour, balance loss, living falls and passive death.</summary>
    [DisallowMultipleComponent]
    public sealed class PhysicalReactionController : MonoBehaviour
    {
        public DamageReceiver Damage;
        public ActorPhysicsRig Rig;
        public ReactionProfile Profile;
        public ReactionState State { get; private set; }
        public float Balance { get; private set; } = 1f;
        public ProtectiveReaction Protection { get; private set; }
        public BodyRegion WoundRegion { get; private set; }
        public float ProtectiveWeight { get; private set; }
        public bool IsIncapacitated { get; private set; }
        public bool IsLegStumbling => legStumbleRemaining > 0f && !IsIncapacitated && Damage != null && !Damage.IsDead && Rig != null && !Rig.IsPhysical;
        public float LegStumbleProgress => IsLegStumbling ? 1f - legStumbleRemaining / Mathf.Max(.01f, legStumbleDuration) : 0f;
        public bool IsTrunkStumbling => trunkStumbleRemaining > 0f && !IsIncapacitated && Damage != null && !Damage.IsDead && Rig != null && !Rig.IsPhysical;
        public float TrunkStumbleProgress => IsTrunkStumbling ? 1f - trunkStumbleRemaining / Mathf.Max(.01f, trunkStumbleDuration) : 0f;
        public float TrunkStumbleWeight => IsTrunkStumbling ? Mathf.SmoothStep(0f, 1f, Mathf.Min(TrunkStumbleProgress * 5f,
            trunkWillFall ? 1f : (1f - TrunkStumbleProgress) * 4f)) : 0f;
        public Vector3 TrunkWoundDirection => transform.TransformDirection(localTrunkDirection);
        public bool TrunkWillFall => trunkWillFall;
        public bool IsStumbling => IsTrunkStumbling || IsLegStumbling;
        public bool WillCollapse => trunkWillFall;
        public float StumbleElapsed => IsLegStumbling ? legStumbleDuration - legStumbleRemaining : trunkStumbleDuration - trunkStumbleRemaining;
        public float StumbleDuration => IsLegStumbling ? legStumbleDuration : trunkStumbleDuration;
        // Running/severity can shorten the whole reflex. Reserve a real middle
        // phase instead of letting nominal pain + give-way consume that window.
        public float PainPhaseDuration => Mathf.Max(.04f, Mathf.Min(Settings.StandingPainDuration, StumbleDuration * .22f));
        public float GiveWayPhaseDuration => WillCollapse ? Mathf.Max(.04f, Mathf.Min(Settings.StandingGiveWayDuration, StumbleDuration * .28f)) : 0f;
        public float PainProgress => Mathf.Clamp01(StumbleElapsed / PainPhaseDuration);
        public float GiveWayProgress => IsStumbling && WillCollapse ? Mathf.Clamp01((StumbleElapsed - StumbleDuration + GiveWayPhaseDuration) / GiveWayPhaseDuration) : 0f;
        public float StruggleProgress => Mathf.Clamp01((StumbleElapsed - PainPhaseDuration) / Mathf.Max(.04f, StumbleDuration - PainPhaseDuration - GiveWayPhaseDuration));
        public StandingWoundPhase WoundPhase => !IsStumbling ? StandingWoundPhase.None : PainProgress < 1f ? StandingWoundPhase.Pain
            : !WillCollapse ? StandingWoundPhase.Recovering : GiveWayProgress > 0f ? StandingWoundPhase.GivingWay : StandingWoundPhase.Struggling;
        public int StumbleSequence { get; private set; }
        public Vector3 StumbleStartVelocity { get; private set; }
        public Vector3 StumbleHitDirection { get; private set; }
        public Vector3 StumbleImpactVelocity { get; private set; }
        public Vector3 StumbleDirection => StumbleStartVelocity.sqrMagnitude > .09f ? StumbleStartVelocity.normalized
            : StumbleHitDirection.sqrMagnitude > .01f ? StumbleHitDirection
            : WoundRegion.IsLeg() ? (transform.forward * .2f + transform.right * (WoundRegion.IsLeftLeg() ? -1f : 1f)).normalized : -TrunkWoundDirection;
        /// <summary>Counts every hit, so the pose can add one kick for each.</summary>
        public int HitCount { get; private set; }
        public Vector3 LastHitDirection { get; private set; }
        /// <summary>Visible strength of the last hit: about 0.4 for a pellet, 1.5 for a rifle at close range.</summary>
        public float LastHitPower { get; private set; }
        /// <summary>A painful wound the actor clutches, not only a jolt.</summary>
        public bool IsHurt { get; private set; }
        public float HurtElapsed { get; private set; }
        /// <summary>Where the wound lies on the arm or leg bone, 0 at its root and 1 at its end.</summary>
        public float WoundAlongBone { get; private set; } = .5f;
        public event Action<ReactionState> StateChanged;

        DamageReceiver subscribedDamage;
        ReactionProfile fallback;
        float temporaryBalanceLoss, physicalTime, protectionRemaining;
        float legStumbleRemaining, legStumbleDuration;
        float trunkStumbleRemaining, trunkStumbleDuration;
        bool trunkWillFall, trunkIncapacitation;
        Vector3 localTrunkDirection = Vector3.forward;
        Transform recoveryAnchor;
        Vector3 recoveryPoint, recoveryNormal;
        BodyRegion recoveryRegion;
        int protectionPriority;
        Transform woundAnchor;
        Vector3 localWoundPoint, localWoundNormal;
        ReactionProfile Settings
        {
            get
            {
                if (Profile != null) return Profile;
                if (fallback == null) fallback = ScriptableObject.CreateInstance<ReactionProfile>();
                fallback.hideFlags = HideFlags.HideAndDontSave;
                return fallback;
            }
        }

        void OnEnable()
        {
            if (Damage == null) Damage = GetComponent<DamageReceiver>();
            if (Rig == null) Rig = GetComponent<ActorPhysicsRig>();
            subscribedDamage = Damage;
            if (subscribedDamage != null)
            {
                subscribedDamage.HitReceived += ApplyHit;
                subscribedDamage.Died += OnDeath;
                subscribedDamage.ResetPerformed += ResetState;
            }
            ResetState();
        }

        public void ResetState()
        {
            temporaryBalanceLoss = physicalTime = 0f;
            legStumbleRemaining = legStumbleDuration = 0f; IsIncapacitated = false; recoveryAnchor = null;
            ClearTrunkStumble();
            StumbleSequence++; StumbleStartVelocity = StumbleImpactVelocity = Vector3.zero;
            ClearProtection();
            Balance = 1f;
            if (Rig != null) { Rig.Configure(Settings); Rig.ResetRig(); }
            ChangeState(ReactionState.Animated);
            if (Damage != null && Damage.IsDead) OnDeath();
        }

        public void ApplyHit(DamageHit hit, DamageHitbox hitbox)
        {
            if (!isActiveAndEnabled || Rig == null || !hit.IsValid || hitbox != null && hitbox.Receiver != Damage) return;
            Settings.SyncDerivedParameters();
            Rig.Configure(Settings);
            Vector3 direction = hit.Direction.sqrMagnitude > .000001f ? hit.Direction.normalized : transform.forward;
            float impulse = Mathf.Clamp(hit.Impulse * Mathf.Max(0f, Settings.ImpulseMultiplier), 0f, Mathf.Max(0f, Settings.MaximumImpulse));
            BodyRegion region = Damage != null ? Damage.ResolveRegion(hit, hitbox) : hitbox != null ? hitbox.Region : BodyRegion.Torso;
            Rigidbody body = hitbox != null && hitbox.Body != null ? hitbox.Body : Rig.FindBody(region, hit.Point);
            BodyRegionRule rule = Damage != null && Damage.Profile != null ? Damage.Profile.GetRule(region) : InjuryProfile.DefaultRule(region);
            float effectiveDamage = Mathf.Max(0f, hit.Damage) * Mathf.Max(0f, rule.DamageMultiplier);

            // Hız çarpanı: Karakter ne kadar hızlıysa (Walk -> Run) darbeye karşı dengesini koruması o kadar zorlaşır.
            float currentSpeed = Rig.Locomotion != null ? Rig.Locomotion.CurrentSpeed : 0f;
            float runSpeed = Rig.Locomotion != null && Rig.Locomotion.Profile != null ? Mathf.Max(2f, Rig.Locomotion.Profile.RunSpeed) : 4.2f;
            float speedRatio = Mathf.Clamp01(currentSpeed / runSpeed);
            // Koşarken bacağa/ayağa gelen darbe direkt çelme etkisi yaratır; diğer bölgelerde de eşik düşer.
            float speedVulnerability = region.IsLeg()
                ? Mathf.Lerp(1f, 2.35f, speedRatio)
                : Mathf.Lerp(1f, 1.75f, speedRatio);

            bool isCritical = Damage != null && Damage.IsDying
                || rule.IsCriticalRegion && effectiveDamage > 0f
                || effectiveDamage * speedVulnerability >= Settings.CriticalDamageThreshold
                || impulse * speedVulnerability >= Settings.CriticalImpulseThreshold
                // Kol ve bacak yarası da ayakta sendeletir; sadece sarsılıp nişan almaya devam etmesin
                || (region.IsArm() || region.IsLeg()) && effectiveDamage >= Settings.MinimumProtectiveDamage
                || (region.IsLeg() && speedRatio > .55f && (effectiveDamage >= Settings.CriticalDamageThreshold * .35f || impulse >= Settings.CriticalImpulseThreshold * .35f));

            if (Damage != null && Damage.IsDead)
            {
                OnDeath();
                if (Rig.IsPhysical) Rig.ApplyImpulse(body, direction * impulse, hit.Point);
                return;
            }

            HitCount++;
            Vector3 planar = Vector3.ProjectOnPlane(direction, Vector3.up);
            LastHitDirection = planar.sqrMagnitude > .001f ? planar.normalized : -transform.forward;
            LastHitPower = Mathf.Clamp(.3f + effectiveDamage / 60f + impulse / 16f, .3f, 1.5f) * (effectiveDamage > 0f ? 1f : .55f);
            if (!IsIncapacitated) SelectProtection(hit, region, body, direction, rule, effectiveDamage, impulse, isCritical, speedRatio);
            if (!Rig.IsPhysical)
            {
                if (isCritical)
                {
                    float speedBalancePenalty = Mathf.Lerp(1f, 1.85f, speedRatio);
                    temporaryBalanceLoss = Mathf.Clamp01(temporaryBalanceLoss + (impulse * speedBalancePenalty) / Mathf.Max(.01f, Settings.BalanceImpulse));
                    UpdateBalance();
                }
                Rig.AddAnimatedImpulse(body, direction, impulse * Mathf.Max(0f, Settings.AngularKickPerImpulse));
                UpdateStandingState();
            }
            if (Rig.IsPhysical) Rig.ApplyImpulse(body, direction * impulse, hit.Point);
        }

        void SelectProtection(DamageHit hit, BodyRegion region, Rigidbody body, Vector3 direction,
            BodyRegionRule rule, float effectiveDamage, float impulse, bool isCritical, float speedRatio)
        {
            if (!Settings.EnableProtectiveReactions || Damage == null || !Rig.SupportsProtectivePoses || body == null) return;
            if (effectiveDamage <= 0f && impulse <= 0f) return;
            bool leg = region.IsLeg(), arm = region.IsArm(), abdomen = region.IsLowerTrunk();
            bool incapacitate = isCritical && region == BodyRegion.Torso && effectiveDamage >= Settings.ChestIncapacitationDamage;
            ProtectiveReaction reaction = leg ? ProtectiveReaction.ClutchLeg : arm ? ProtectiveReaction.GuardArm
                : abdomen ? ProtectiveReaction.CurlAbdomen : region == BodyRegion.Head ? ProtectiveReaction.GuardHead : ProtectiveReaction.GuardChest;
            float speed = Rig.Locomotion != null ? Rig.Locomotion.CurrentSpeed : 0f;

            // Dengeyi kurtarma gücü (BalanceRecoveryEffort), darbe şiddeti ve HIZ (Momentum) karşılaştırması:
            // Karakter koşarken vurulduğunda yüksek momentumdan dolayı ayakta kalması çok daha zordur.
            float damageOverRatio = effectiveDamage / Mathf.Max(1f, Settings.CriticalDamageThreshold);
            float impulseOverRatio = impulse / Mathf.Max(.5f, Settings.CriticalImpulseThreshold);
            float severityRatio = Mathf.Max(damageOverRatio, impulseOverRatio);

            // Hız arttıkça darbenin devirme etkisi katlanır (özellikle koşarken veya bacak/gövde vurulduğunda)
            float momentumMultiplier = leg
                ? Mathf.Lerp(1f, 2.6f, speedRatio * speedRatio * .65f + speedRatio * .35f)
                : Mathf.Lerp(1f, 2.1f, speedRatio * speedRatio * .6f + speedRatio * .4f);
            float effectiveInstability = severityRatio * momentumMultiplier;

            // Dururken direnç yüksek, koşarken direnç belirgin şekilde düşer
            float collapseResistance = Mathf.Lerp(.75f, 1.95f, Settings.BalanceRecoveryEffort) * Mathf.Lerp(1f, .52f, speedRatio);
            bool collapse = isCritical && (Damage.IsDying
                || incapacitate
                || effectiveInstability >= collapseResistance
                || (speedRatio > .65f && (leg || severityRatio >= .6f))
                || Damage.GetImpairment(region) >= Mathf.Lerp(.35f, .92f, Settings.BalanceRecoveryEffort) * Mathf.Lerp(1f, .55f, speedRatio));
            if (Damage.IsDying) incapacitate = false;

            int priority = Damage.IsDying ? 4 : collapse ? 3 : isCritical ? 2 : 1;
            if (Protection != ProtectiveReaction.None && protectionRemaining > 0f && priority < protectionPriority) return;
            Protection = reaction; WoundRegion = region; protectionPriority = priority;
            woundAnchor = hit.Collider != null && hit.Collider.attachedRigidbody == body ? hit.Collider.transform : body.transform;
            localWoundPoint = woundAnchor.InverseTransformPoint(hit.Point);
            Transform end = woundAnchor.childCount > 0 ? woundAnchor.GetChild(0) : null;
            Vector3 limb = end != null ? end.position - woundAnchor.position : Vector3.zero;
            if (arm && hit.Collider is CapsuleCollider capsule) limb = woundAnchor.TransformVector(capsule.center) * 2f;
            WoundAlongBone = limb.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector3.Dot(hit.Point - woundAnchor.position, limb) / limb.sqrMagnitude) : .5f;
            Vector3 surfaceNormal = -direction;
            if (hit.Collider != null && hit.Collider.Raycast(new Ray(hit.Point - direction * .12f, direction), out var surface, .25f))
                surfaceNormal = surface.normal;
            localWoundNormal = woundAnchor.InverseTransformDirection(surfaceNormal);

            if (!isCritical)
            {
                // Non-Critical Hit: Sadece üst vücut acı/sarsılma refleksi (flinch). Hareket kesilmez, savrulma veya düşme olmaz.
                if (!IsStumbling && !Rig.IsPhysical)
                    protectionRemaining = Mathf.Max(protectionRemaining, Settings.FlinchDuration);
                PublishProtection();
                return;
            }

            if (!IsHurt) { IsHurt = true; HurtElapsed = 0f; }
            // Critical Hit: Aktif savrulma (IsStumbling), gövde sağa sola savrulması ve ayak denge adımları.
            // Koşarken vurulup düşecekse çok uzun süre tekdüze yürümesin; momentumla 1-2 panik adımı atıp devrilsin!
            float baseStumble = Mathf.Max(.25f, Settings.StumbleDuration);
            float duration = collapse
                ? baseStumble * Mathf.Lerp(.9f, leg ? .38f : .48f, speedRatio)
                : baseStumble * Mathf.Lerp(.75f, 1.05f, speedRatio);
            if (Damage.IsDying) duration *= UnityEngine.Random.Range(.45f, .75f);
            duration = Mathf.Clamp(duration, .28f, 6f);
            protectionRemaining = collapse || Rig.IsPhysical ? Settings.FallenProtectionDuration : Mathf.Max(duration + .35f, Settings.StandingProtectionDuration);
            PublishProtection();

            if (!Rig.IsPhysical)
            {
                Vector3 pushDir = Vector3.ProjectOnPlane(direction, Vector3.up);
                if (pushDir.sqrMagnitude < .001f) pushDir = -transform.forward;
                StumbleHitDirection = pushDir.normalized;
                float bodyMass = 0f;
                foreach (var bone in Rig.Bones) if (bone.Body != null) bodyMass += bone.Body.mass;
                // Accumulate impulses so a second critical hit changes momentum
                // without restarting the contact sequence or the pain clock.
                StumbleImpactVelocity += StumbleHitDirection * (impulse / Mathf.Max(1f, bodyMass) + (leg ? .2f : .5f) * LastHitPower);
                if (leg)
                {
                    ClearTrunkStumble();
                    trunkWillFall = collapse;
                    if (legStumbleRemaining <= 0f)
                    {
                        legStumbleRemaining = legStumbleDuration = duration;
                        CaptureStandingReflex();
                    }
                    else legStumbleRemaining = Mathf.Min(legStumbleRemaining, duration);
                    ChangeState(ReactionState.LegStumbling);
                }
                else
                {
                    legStumbleRemaining = legStumbleDuration = 0f;
                    Vector3 hips = Rig.Hips != null ? Rig.Hips.position : transform.position;
                    Vector3 towardWound = Vector3.ProjectOnPlane(hit.Point - hips, transform.up);
                    if (towardWound.sqrMagnitude < .0001f) towardWound = Vector3.ProjectOnPlane(-direction, transform.up);
                    localTrunkDirection = transform.InverseTransformDirection(towardWound.sqrMagnitude > .0001f ? towardWound.normalized : transform.forward);
                    bool wasCollapsing = trunkWillFall;
                    trunkWillFall |= collapse; trunkIncapacitation |= incapacitate;
                    if (trunkStumbleRemaining <= 0f || collapse && !wasCollapsing)
                    {
                        trunkStumbleRemaining = trunkStumbleDuration = duration;
                        CaptureStandingReflex();
                    }
                    else if (collapse) trunkStumbleRemaining = Mathf.Min(trunkStumbleRemaining, duration);
                    ChangeState(ReactionState.TrunkStumbling);
                }
            }
            if (Rig.IsPhysical && State == ReactionState.Ragdoll) ChangeState(ReactionState.Grounded);
        }

        // Ayakları yerden kesen itme: sendelemeyi beklemeden yere düşer
        public void KnockDown()
        {
            if (Rig == null || Rig.IsPhysical || IsIncapacitated || Damage != null && Damage.IsDead) return;
            legStumbleRemaining = 0f;
            ClearTrunkStumble();
            BeginFall();
        }

        // Oyuncu yakasından tuttu: kendi adımlarıyla sendelemeyi bırakır
        public void StopStumble()
        {
            if (Rig == null || Rig.IsPhysical || IsIncapacitated || Damage != null && (Damage.IsDead || Damage.IsDying)) return;
            legStumbleRemaining = 0f;
            ClearTrunkStumble();
            ClearProtection();
            ChangeState(ReactionState.Animated);
        }

        void Update() => Tick(Time.deltaTime);

        public void Tick(float deltaTime)
        {
            if (Rig == null || !float.IsFinite(deltaTime) || deltaTime <= 0f) return;
            if (Damage != null && Damage.IsDead) { OnDeath(); return; }
            if (IsIncapacitated) { Rig.SetMuscleStrength(0f); ChangeState(ReactionState.Incapacitated); return; }
            if (State == ReactionState.GettingUp) return;
            if (!Settings.EnableProtectiveReactions) { legStumbleRemaining = 0f; ClearTrunkStumble(); ClearProtection(); }
            if (Rig.IsPhysical && deltaTime <= .5f && (Protection == ProtectiveReaction.ClutchLeg
                || (Protection == ProtectiveReaction.CurlAbdomen || Protection == ProtectiveReaction.GuardChest) && Damage != null && Damage.GetBleedRate(WoundRegion) > 0f))
                protectionRemaining = Mathf.Max(protectionRemaining, deltaTime + .5f);
            protectionRemaining = Mathf.Max(0f, protectionRemaining - deltaTime);
            HurtElapsed += deltaTime;
            float target = protectionRemaining > 0f ? 1f : 0f;
            ProtectiveWeight = Mathf.MoveTowards(ProtectiveWeight, target,
                deltaTime / Mathf.Max(.02f, target > 0f ? Settings.ProtectionBlendIn : Settings.ProtectionBlendOut));
            if (protectionRemaining <= 0f && ProtectiveWeight <= 0f) ClearProtection();
            else PublishProtection();
            if (Rig.IsPhysical && State == ReactionState.Ragdoll && Protection == ProtectiveReaction.None) return;
            if (Rig.IsPhysical)
            {
                physicalTime += deltaTime;
                float progress = Mathf.Clamp01(physicalTime / Mathf.Max(.05f, Settings.ActiveFallDuration));
                float fallStrength = progress < 1f ? Mathf.Lerp(Settings.FallingMuscleStrength, Settings.FinalMuscleStrength, progress) : 0f;
                Rig.SetMuscleStrength(Mathf.Max(fallStrength, Settings.ProtectiveMuscleStrength * ProtectiveWeight));
                ChangeState(progress < 1f ? ReactionState.Falling : ProtectiveWeight > 0f ? ReactionState.Grounded : ReactionState.Ragdoll);
                return;
            }
            temporaryBalanceLoss = Mathf.MoveTowards(temporaryBalanceLoss, 0f, Mathf.Max(0f, Settings.BalanceRecoveryPerSecond) * deltaTime);
            UpdateBalance();
            if (trunkStumbleRemaining > 0f)
            {
                trunkStumbleRemaining = Mathf.Max(0f, trunkStumbleRemaining - deltaTime);
                if (trunkStumbleRemaining > 0f) ChangeState(ReactionState.TrunkStumbling);
                else
                {
                    bool fall = trunkWillFall || Balance <= Settings.FallBalance;
                    bool incapacitate = trunkIncapacitation;
                    ClearTrunkStumble();
                    if (incapacitate)
                    {
                        IsIncapacitated = true; ClearProtection();
                        Rig.SetRagdoll(true); Rig.SetMuscleStrength(0f); ChangeState(ReactionState.Incapacitated);
                    }
                    else if (fall) BeginFall();
                    else UpdateStandingState();
                }
                return;
            }
            if (legStumbleRemaining > 0f)
            {
                legStumbleRemaining = Mathf.Max(0f, legStumbleRemaining - deltaTime);
                if (legStumbleRemaining > 0f) ChangeState(ReactionState.LegStumbling);
                else
                {
                    bool fall = trunkWillFall || Balance <= Settings.FallBalance;
                    ClearTrunkStumble();
                    if (fall) BeginFall();
                    else UpdateStandingState();
                }
                return;
            }
            if (Balance <= Settings.FallBalance) BeginFall();
            else UpdateStandingState();
        }

        void PublishProtection()
        {
            if (Rig == null) return;
            float left = ArmCapacity(BodyRegion.LeftUpperArm, BodyRegion.LeftForearm);
            float right = ArmCapacity(BodyRegion.RightUpperArm, BodyRegion.RightForearm);
            Rig.SetProtection(Protection, WoundRegion, woundAnchor, localWoundPoint, localWoundNormal, ProtectiveWeight, left, right);
        }

        float ArmCapacity(BodyRegion upper, BodyRegion lower)
            => Damage == null ? 1f : Mathf.Clamp01(1f - Mathf.Max(Damage.GetImpairment(upper), Damage.GetImpairment(lower)));

        void ClearProtection()
        {
            Protection = ProtectiveReaction.None; ProtectiveWeight = protectionRemaining = 0f;
            protectionPriority = 0; woundAnchor = null; IsHurt = false; WoundRegion = BodyRegion.Torso;
            Rig?.SetProtection(ProtectiveReaction.None, WoundRegion, null, Vector3.zero, Vector3.zero, 0f);
        }

        void ClearTrunkStumble()
        {
            trunkStumbleRemaining = trunkStumbleDuration = 0f;
            trunkWillFall = trunkIncapacitation = false; localTrunkDirection = Vector3.forward;
        }

        void CaptureStandingReflex()
        {
            StumbleSequence++;
            StumbleStartVelocity = Rig.Locomotion != null ? Rig.Locomotion.MomentumVelocity : Vector3.zero;
            Rig.CaptureStandingStumble();
        }

        void UpdateStandingState() => ChangeState(IsLegStumbling ? ReactionState.LegStumbling : IsTrunkStumbling ? ReactionState.TrunkStumbling : Protection != ProtectiveReaction.None ? ReactionState.Protecting
            : Balance <= Settings.StaggerBalance ? ReactionState.Staggering : ReactionState.Animated);

        void UpdateBalance()
        {
            float injuryBalance = Damage != null ? Damage.Balance : 1f;
            float leg = Damage != null ? Mathf.Max(Damage.GetLegImpairment(true), Damage.GetLegImpairment(false)) : 0f;
            Balance = Mathf.Clamp01(injuryBalance - temporaryBalanceLoss - leg * Settings.LegInjuryBalancePenalty);
        }

        void BeginFall()
        {
            if (!Rig.HasBodies || Rig.IsPhysical) return;
            legStumbleRemaining = 0f;
            ClearTrunkStumble();
            physicalTime = 0f;
            if (Protection != ProtectiveReaction.None) protectionRemaining = Settings.FallenProtectionDuration;
            Rig.SetRagdoll(true);
            Rig.BeginLivingFall(WoundRegion);
            Rig.SetMuscleStrength(Settings.FallingMuscleStrength);
            if (woundAnchor != null && (Protection == ProtectiveReaction.CurlAbdomen || Protection == ProtectiveReaction.GuardChest))
                Rig.AddAbdominalFallBias(woundAnchor.TransformPoint(localWoundPoint));
            ChangeState(ReactionState.Falling);
        }

        public bool BeginGetUp()
        {
            if (Damage == null || Damage.IsDead || IsIncapacitated || Rig == null || !Rig.IsPhysical) return false;
            recoveryAnchor = woundAnchor; recoveryPoint = localWoundPoint; recoveryNormal = localWoundNormal; recoveryRegion = WoundRegion;
            ClearProtection(); Rig.SetMuscleStrength(0f);
            ChangeState(ReactionState.GettingUp);
            return true;
        }

        public void CompleteGetUp()
        {
            if (Damage == null || Damage.IsDead || Rig == null || Rig.IsPhysical) return;
            physicalTime = temporaryBalanceLoss = 0f;
            ClearProtection(); UpdateBalance(); UpdateStandingState();
        }

        public void FailGetUp(BodyRegion region)
        {
            if (Damage == null || Damage.IsDead || IsIncapacitated || Rig == null) return;
            var body = Rig.FindBody(region, Rig.Hips != null ? Rig.Hips.position : transform.position);
            if (body != null)
            {
                Protection = region.IsLeg() ? ProtectiveReaction.ClutchLeg
                    : region.IsLowerTrunk() ? ProtectiveReaction.CurlAbdomen : region == BodyRegion.Torso ? ProtectiveReaction.GuardChest : ProtectiveReaction.GuardArm;
                WoundRegion = region; woundAnchor = recoveryAnchor != null && recoveryRegion == region ? recoveryAnchor : body.transform;
                localWoundPoint = woundAnchor == recoveryAnchor ? recoveryPoint : body.transform.InverseTransformPoint(body.worldCenterOfMass);
                localWoundNormal = woundAnchor == recoveryAnchor ? recoveryNormal : body.transform.InverseTransformDirection(transform.forward);
                protectionRemaining = Settings.FallenProtectionDuration; protectionPriority = 3;
                PublishProtection();
            }
            BeginFall();
        }

        void OnDeath()
        {
            IsIncapacitated = false; legStumbleRemaining = 0f;
            ClearTrunkStumble();
            Balance = 0f;
            if (Rig != null && Rig.IsPhysical && State == ReactionState.Ragdoll
                && Rig.MuscleStrength <= 0f && Protection == ProtectiveReaction.None) return;
            ClearProtection();
            if (Rig == null || !Rig.HasBodies) return;
            Rig.SetRagdoll(true); Rig.SetMuscleStrength(0f);
            ChangeState(ReactionState.Ragdoll);
        }

        void ChangeState(ReactionState state)
        {
            if (State == state) return;
            State = state; StateChanged?.Invoke(state);
        }

        void OnDisable()
        {
            if (subscribedDamage != null)
            {
                subscribedDamage.HitReceived -= ApplyHit;
                subscribedDamage.Died -= OnDeath;
                subscribedDamage.ResetPerformed -= ResetState;
            }
            subscribedDamage = null;
            legStumbleRemaining = 0f; ClearTrunkStumble();
            ClearProtection();
            if (Rig != null) Rig.SetMuscleStrength(0f);
        }

        void OnDestroy()
        {
            if (fallback == null) return;
            if (Application.isPlaying) Destroy(fallback);
            else DestroyImmediate(fallback);
        }
    }
}
