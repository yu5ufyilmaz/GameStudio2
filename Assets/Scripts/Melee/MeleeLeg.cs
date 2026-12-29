using UnityEngine;

namespace DotGalacticos.Melee
{
    // Tekmenin bacak hareketi: diz çekilir, ayak ileri basar, diz geri toplanır, ayak yere iner.
    // Sadece hesap yapar; bacağı yerine FirstPersonView koyar, zamanı PlayerMelee ilerletir.
    public class MeleeLeg
    {
        // Toparlanmanın bu kadarında bacak geri toplanır, kalanında yere iner
        private const float PullBack = 0.42f;

        private MeleeMove move;
        private KickPose from;
        private float weightFrom;

        public KickPose Pose { get; private set; }

        // 0 bacak yürüyüş animasyonunda, 1 tamamen tekmede
        public float Weight { get; private set; }

        // Ayağın hedefe doğru kayması (metre)
        public Vector3 AimOffset { get; set; }

        public void Begin(MeleeMove newMove)
        {
            move = newMove;
            from = Weight > 0f ? Pose : move.KneeUp;
            weightFrom = Weight;
            AimOffset = Vector3.zero;
        }

        // t: 0 tuşa basıldı, 1 temas
        public void Drive(float t)
        {
            float windup = Mathf.Max(0.01f, move.WindupShare);
            if (t < windup)
            {
                float s = Mathf.SmoothStep(0f, 1f, t / windup);
                Weight = Mathf.Lerp(weightFrom, 1f, s);
                Pose = KickPose.Lerp(from, move.KneeUp, s);
                return;
            }
            Weight = 1f;
            KickPose contact = move.KickOut;
            contact.Ankle += AimOffset;
            Pose = KickPose.Lerp(move.KneeUp, contact, Mathf.Pow((t - windup) / (1f - windup), 1.6f));
        }

        // Taban yüzeyde durur
        public void Hold(Vector3 ankle)
        {
            KickPose pose = Pose;
            pose.Ankle = ankle;
            Pose = pose;
        }

        public void BeginRecovery()
        {
            from = Pose;
        }

        // t: 0 temas, 1 ayak yerde
        public void Recover(float t)
        {
            float back = Mathf.Clamp01(t / PullBack);
            Pose = KickPose.Lerp(from, move.KneeUp, 1f - (1f - back) * (1f - back));
            Weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PullBack * 0.75f, 1f, t));
        }

        public void Clear()
        {
            Weight = 0f;
        }
    }
}
