using UnityEngine;

namespace Gelibolu.Actors
{
    /// <summary>Get-up clips and the measurements they were calibrated with (a 1.8 m actor).</summary>
    [CreateAssetMenu(menuName = "Gelibolu/Actors/Mobility Profile", fileName = "ActorMobility")]
    public sealed class ActorMobilityProfile : ScriptableObject
    {
        [Header("Ayağa kalkma animasyonları")]
        public AnimationClip FaceDownGetUp;
        public AnimationClip FaceUpGetUp;
        [Min(.1f)] public float GetUpPlaybackSpeed = 1.5f;
        [Tooltip("Yerdeki fizik duruşundan animasyonun ilk karesine geçiş süresi (saniye).")]
        [Min(.05f)] public float PoseBlendDuration = 1f;
        [Tooltip("Kalkışın sonundan normal animasyonlara geçiş süresi (saniye).")]
        [Min(.05f)] public float ReleaseDuration = .35f;
        [Tooltip("Kalkarken vurulup düşerse tekrar denemeden önce beklenen süre (saniye).")]
        [Min(.1f)] public float RetryDelay = 2f;
        [HideInInspector] [Min(.1f)] public float SettleSpeed = .75f;
        [HideInInspector] public Vector3 FaceDownStartHip, FaceDownStartHead, FaceUpStartHip, FaceUpStartHead;
        [Tooltip("Başlangıç noktalarının ölçüldüğü karakterin bacak uzunluğu (metre).")]
        [HideInInspector] [Min(.1f)] public float ReferenceLegLength = .8113f;

        [Header("Hareket")]
        [Tooltip("Tam koşu sayılan hız. Hızlı koşan düşman vurulunca daha kolay düşer.")]
        [Min(.1f)] public float RunSpeed = 6f;

        [Header("Çarpışma")]
        [Min(.05f)] public float CapsuleRadius = .23f;
        [Min(.5f)] public float StandingHeight = 1.8f;
        [Tooltip("Zemin ve duvar sayılan katmanlar.")]
        public LayerMask WorldMask = ~0;

        [HideInInspector] public FootSoleProfile FootSoles;

        public bool HasGetUp => FaceDownGetUp != null && FaceUpGetUp != null;
    }
}
