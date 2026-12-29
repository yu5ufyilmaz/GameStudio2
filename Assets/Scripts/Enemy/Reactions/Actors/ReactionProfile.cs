using UnityEngine;

namespace Gelibolu.Actors
{
    [CreateAssetMenu(menuName = "Gelibolu/Actors/Physical Reaction Profile", fileName = "PhysicalReactions")]
    public sealed class ReactionProfile : ScriptableObject
    {
        [Header("1. Acı Refleksi (Light Hit / Flinch)")]
        [Tooltip("Sarsılma şiddeti (Non-critical ve üst vücut darbe refleksi).")]
        [Range(0f, 3f)] public float FlinchIntensity = 1f;
        [Tooltip("Sarsılma süresi (saniye).")]
        [Range(.1f, 3f)] public float FlinchDuration = .65f;
        [Tooltip("Yaralı bölgeye el götürme ağırlığı.")]
        [Range(0f, 1f)] public float PainHandWeight = .65f;

        [Header("2. Kritik Eşik (Critical Threshold)")]
        [Tooltip("Savrulmayı başlatacak hasar eşiği.")]
        [Min(1f)] public float CriticalDamageThreshold = 25f;
        [Tooltip("Savrulmayı başlatacak itki eşiği (N·s).")]
        [Min(.5f)] public float CriticalImpulseThreshold = 12f;

        [Header("3. Savrulma ve Denge (Stumble & Balance)")]
        [Tooltip("Kontrol kaybedildiğinde gövdenin sağa sola savrulma şiddeti (derece).")]
        [Range(0f, 45f)] public float TorsoSwayAmount = 22f;
        [Tooltip("Savrulma süresi (saniye).")]
        [Range(.2f, 6f)] public float StumbleDuration = 2.4f;
        [Tooltip("Nominal toparlama adımı temposu. 1 = 0.44 sn; güvenli uçuş süresi 0.24–0.90 sn ile sınırlıdır. Koşarken ilk yakalama adımı erişime göre kısalabilir.")]
        [Range(.1f, 3f)] public float BalanceStepSpeed = 1f;
        [Tooltip("Dengeyi kurtarma gücü (0 = kolay düşer, 1 = sonuna kadar direnir).")]
        [Range(0f, 1f)] public float BalanceRecoveryEffort = .65f;
        [Tooltip("Dengeyi kurtaran tek adımın ulaşabileceği mesafe (metre).")]
        [Range(.15f, .85f)] public float RecoveryStepLength = .5f;
        [Tooltip("Toparlama adımında ayağın yerden kalkma yüksekliği (metre).")]
        [Range(.02f, .18f)] public float RecoveryStepHeight = .07f;
        [Tooltip("Bir sonraki adımdan önce iki ayağın yerde kaldığı süre (saniye).")]
        [Range(.04f, .3f)] public float RecoveryPlantDuration = .12f;
        [Tooltip("Gelişmiş: ağırlık merkezinin destek alanında bırakacağı güvenlik payı (metre). Büyük değer daha erken toparlama adımı ister.")]
        [Range(0f, .08f)] public float RecoverySupportMargin = .025f;

        // --- Dahili / Türetilen Değişkenler (Gizli) ---
        [HideInInspector] [Min(0f)] public float ImpulseMultiplier = 1f;
        [HideInInspector] [Min(0f)] public float MaximumImpulse = 45f;
        [HideInInspector] [Min(.01f)] public float BalanceImpulse = 22f;
        [HideInInspector] [Min(0f)] public float BalanceRecoveryPerSecond = .3f;
        [HideInInspector] [Range(0f, 1f)] public float StaggerBalance = .7f;
        [HideInInspector] [Range(0f, 1f)] public float FallBalance = .25f;
        [HideInInspector] [Range(0f, 1f)] public float LegInjuryBalancePenalty;

        [HideInInspector] [Min(0f)] public float AngularKickPerImpulse = 12f;
        [HideInInspector] [Min(0f)] public float FlinchSpring = 95f;
        [HideInInspector] [Min(0f)] public float FlinchDamping = 19f;
        [HideInInspector] [Range(0f, 70f)] public float MaximumFlinchAngle = 24f;

        [HideInInspector] [Min(0f)] public float MuscleSpring = 220f;
        [HideInInspector] [Min(0f)] public float MuscleDamper = 22f;
        [HideInInspector] [Min(0f)] public float MaximumMuscleForce = 140f;
        [HideInInspector] [Min(.05f)] public float ActiveFallDuration = 1.3f;
        [HideInInspector] [Range(0f, 1f)] public float FallingMuscleStrength = .65f;
        [HideInInspector] [Range(0f, 1f)] public float FinalMuscleStrength = .1f;
        [HideInInspector] [Min(0f)] public float BalanceTorque = 90f;
        [HideInInspector] [Min(0f)] public float BalanceAngularDamping = 12f;
        [HideInInspector] [Min(0f)] public float MaximumBalanceTorque = 60f;
        [HideInInspector] [Min(.1f)] public float MaximumUpwardSpeed = 4f;

        [HideInInspector] public bool EnableFallReflexes = true;
        [HideInInspector] [Min(.05f)] public float BalanceReflexTime = .25f;
        [HideInInspector] [Min(.3f)] public float MaximumBraceTime = 1.5f;
        [HideInInspector] [Range(.05f, .4f)] public float BraceLookAhead = .18f;
        [HideInInspector] [Min(0f)] public float MaximumRecoverySupportForce = 220f;
        [HideInInspector] public bool EnableProtectiveReactions = true;
        [HideInInspector] [Min(0f)] public float MinimumProtectiveDamage = 2f;
        [HideInInspector] [Range(0f, 1f)] public float LegCollapseImpairment = .18f;
        [HideInInspector] [Min(.1f)] public float LegStumbleDuration = 2.7f;
        [HideInInspector] [Min(.05f)] public float SevereLegStumbleDuration = 2.2f;
        [HideInInspector] [Min(0f)] public float ChestIncapacitationDamage = 85f;
        [HideInInspector] [Range(0f, 1f)] public float AbdomenCollapseImpairment = .6f;
        [HideInInspector] [Range(0f, 1f)] public float ChestCollapseImpairment = .18f;

        [HideInInspector] [Min(.1f)] public float TrunkFlinchDuration = .65f;
        [HideInInspector] [Min(.2f)] public float TrunkStumbleDuration = 2.4f;
        [HideInInspector] [Min(.1f)] public float SevereTrunkStumbleDuration = 2f;
        [HideInInspector] [Min(.1f)] public float StandingPainDuration = .38f;
        [HideInInspector] [Min(.1f)] public float StandingGiveWayDuration = .65f;
        [HideInInspector] [Range(0f, 55f)] public float PainContractionAngle = 38f;
        [HideInInspector] [Range(0f, 25f)] public float RecoveryEffortAngle = 16f;
        [HideInInspector] [Min(0f)] public float RunningStumbleExtraTime = .45f;
        [HideInInspector] [Min(.1f)] public float StumbleBraking = 8f;
        [HideInInspector] [Min(.1f)] public float StumbleStepDuration = .44f;
        [HideInInspector] [Range(.02f, .2f)] public float StumbleFootLift = .09f;
        [HideInInspector] [Min(0f)] public float TrunkStepSpeed = .32f;
        [HideInInspector] [Range(0f, 35f)] public float TrunkStumbleLean = 18f;
        [HideInInspector] [Range(0f, .2f)] public float TrunkStumbleDrop = .1f;
        [HideInInspector] [Range(0f, 1f)] public float AbdomenHeight = .48f;
        [HideInInspector] [Min(.1f)] public float StandingProtectionDuration = 3.5f;
        [HideInInspector] [Min(.1f)] public float FallenProtectionDuration = 10f;
        [HideInInspector] [Min(.02f)] public float ProtectionBlendIn = .22f;
        [HideInInspector] [Min(.02f)] public float ProtectionBlendOut = .7f;
        [HideInInspector] [Range(0f, 1f)] public float ProtectiveMuscleStrength = .75f;
        [HideInInspector] [Range(.1f, 4f)] public float ReachingDriveMultiplier = .12f;
        [HideInInspector] [Min(0f)] public float HandReachSpring = 450f;
        [HideInInspector] [Min(0f)] public float HandReachDamping = 40f;
        [HideInInspector] [Min(0f)] public float MaximumHandReachForce = 100f;
        [HideInInspector] [Min(0f)] public float AbdomenSideFallImpulse = 3f;
        [HideInInspector] [Min(0f)] public float CurlRollTorque = 18f;
        [HideInInspector] [Min(0f)] public float HandSurfaceOffset = .035f;
        [HideInInspector] [Range(0f, 70f)] public float AbdomenCurlAngle = 42f;
        [HideInInspector] [Range(0f, 100f)] public float HipTuckAngle = 75f;
        [HideInInspector] [Range(0f, 130f)] public float KneeTuckAngle = 110f;

        void OnEnable() => SyncDerivedParameters();

        void OnValidate() => SyncDerivedParameters();

        // Explicit designer action; opening a profile never applies this preset.
        public void ApplyRecoveryReference()
        {
            CriticalDamageThreshold = 25f;
            CriticalImpulseThreshold = 12f;
            TorsoSwayAmount = 22f;
            StumbleDuration = 2.4f;
            BalanceRecoveryEffort = .65f;
            SyncDerivedParameters();
        }

        public void SyncDerivedParameters()
        {
            FlinchIntensity = Mathf.Clamp(FlinchIntensity, 0f, 3f);
            FlinchDuration = Mathf.Clamp(FlinchDuration, .1f, 3f);
            PainHandWeight = Mathf.Clamp01(PainHandWeight);
            CriticalDamageThreshold = Mathf.Max(1f, CriticalDamageThreshold);
            CriticalImpulseThreshold = Mathf.Max(.5f, CriticalImpulseThreshold);
            TorsoSwayAmount = Mathf.Clamp(TorsoSwayAmount, 0f, 45f);
            StumbleDuration = Mathf.Clamp(StumbleDuration, .2f, 6f);
            BalanceStepSpeed = Mathf.Clamp(BalanceStepSpeed, .1f, 3f);
            BalanceRecoveryEffort = Mathf.Clamp01(BalanceRecoveryEffort);
            RecoveryStepLength = Mathf.Clamp(RecoveryStepLength, .15f, .85f);
            RecoveryStepHeight = Mathf.Clamp(RecoveryStepHeight, .02f, .18f);
            RecoveryPlantDuration = Mathf.Clamp(RecoveryPlantDuration, .04f, .3f);
            RecoverySupportMargin = Mathf.Clamp(RecoverySupportMargin, 0f, .08f);

            AngularKickPerImpulse = 14f * FlinchIntensity;
            MaximumFlinchAngle = Mathf.Clamp(22f * FlinchIntensity, 0f, 70f);
            FlinchSpring = Mathf.Lerp(150f, 75f, Mathf.Clamp01(FlinchDuration / 1.5f));
            FlinchDamping = Mathf.Max(8f, 2f * Mathf.Sqrt(FlinchSpring) * .85f);
            TrunkFlinchDuration = FlinchDuration;
            StandingProtectionDuration = Mathf.Max(.2f, FlinchDuration * 1.6f);

            TrunkStumbleLean = Mathf.Clamp(TorsoSwayAmount, 0f, 35f);
            PainContractionAngle = Mathf.Clamp(TorsoSwayAmount * 1.45f, 6f, 55f);
            RecoveryEffortAngle = Mathf.Clamp(TorsoSwayAmount * .65f, 4f, 25f);
            TrunkStumbleDuration = StumbleDuration;
            SevereTrunkStumbleDuration = Mathf.Clamp(StumbleDuration * .85f, .2f, StumbleDuration);
            LegStumbleDuration = StumbleDuration;
            SevereLegStumbleDuration = Mathf.Clamp(StumbleDuration * .82f, .2f, StumbleDuration);

            float stepRate = Mathf.Max(.1f, BalanceStepSpeed);
            StumbleStepDuration = Mathf.Clamp(.44f / stepRate, .24f, .9f);
            // Cadence never changes root travel speed. Keep this legacy value
            // available to older movement components without deriving it twice.
            TrunkStepSpeed = Mathf.Max(0f, TrunkStepSpeed);
            BalanceImpulse = Mathf.Max(5f, CriticalImpulseThreshold * Mathf.Lerp(1.1f, 2.4f, BalanceRecoveryEffort));
            FallBalance = Mathf.Lerp(.45f, .12f, BalanceRecoveryEffort);
            StaggerBalance = Mathf.Clamp(FallBalance + .35f, FallBalance, 1f);
            LegInjuryBalancePenalty = 0f;

            MaximumImpulse = Mathf.Max(0f, MaximumImpulse);
            ActiveFallDuration = Mathf.Max(.05f, ActiveFallDuration);
            FallenProtectionDuration = Mathf.Max(.1f, FallenProtectionDuration);
            ProtectionBlendIn = Mathf.Max(.02f, ProtectionBlendIn);
            ProtectionBlendOut = Mathf.Max(.02f, ProtectionBlendOut);
            StandingPainDuration = Mathf.Clamp(StumbleDuration * .18f, .1f, .45f);
            StandingGiveWayDuration = Mathf.Clamp(StumbleDuration * .28f, .1f, .75f);
        }
    }
}
