using UnityEngine;

namespace DotGalacticos.Melee
{
    // Düşmanın bedeninin yüzeyi, kemiklere bağlı küreler ve kapsüllerle. Fizik çarpıştırıcıları mermi için dardır,
    // bu ise kıyafetin dışını izler: tutan el bununla kafanın ve göğsün üstünde durur.
    // Ölçüler Adam modelinin T-pozundan çıkarıldı (metre); başka boydaki düşman kendi boyuna göre büyür.
    public class BodyShape : MonoBehaviour
    {
        // Bileğinden kafa kemiğine modelin boyu
        private const float ModelHeight = 1.469f;

        private readonly struct Ball
        {
            public readonly HumanBodyBones Bone;
            public readonly Vector3 Center;
            public readonly float Radius;

            public Ball(HumanBodyBones bone, float x, float y, float z, float radius)
            {
                Bone = bone;
                Center = new Vector3(x, y, z);
                Radius = radius;
            }
        }

        private readonly struct Limb
        {
            public readonly HumanBodyBones From;
            public readonly HumanBodyBones To;
            public readonly float Thick;
            public readonly float Thin;

            public Limb(HumanBodyBones from, HumanBodyBones to, float thick, float thin)
            {
                From = from;
                To = to;
                Thick = thick;
                Thin = thin;
            }
        }

        // Yandakiler (x > 0) aynalanır
        private static readonly Ball[] Balls =
        {
            new Ball(HumanBodyBones.Head, 0.014f, 0.125f, 0.042f, 0.052f),
            new Ball(HumanBodyBones.Head, 0.014f, 0.113f, -0.042f, 0.076f),
            new Ball(HumanBodyBones.Head, 0.000f, 0.113f, 0.054f, 0.047f),
            new Ball(HumanBodyBones.Head, 0.000f, 0.113f, -0.018f, 0.089f),
            new Ball(HumanBodyBones.Head, 0.000f, 0.101f, -0.018f, 0.086f),
            new Ball(HumanBodyBones.Head, 0.000f, 0.065f, -0.042f, 0.077f),
            new Ball(HumanBodyBones.Head, 0.038f, 0.053f, 0.018f, 0.044f),
            new Ball(HumanBodyBones.Head, 0.014f, 0.029f, 0.054f, 0.034f),
            new Ball(HumanBodyBones.Head, 0.000f, 0.005f, 0.030f, 0.064f),
            new Ball(HumanBodyBones.Head, 0.000f, -0.019f, 0.042f, 0.052f),
            new Ball(HumanBodyBones.Head, 0.000f, -0.031f, -0.042f, 0.062f),
            new Ball(HumanBodyBones.UpperChest, 0.014f, 0.238f, -0.049f, 0.069f),
            new Ball(HumanBodyBones.UpperChest, 0.062f, 0.214f, -0.073f, 0.061f),
            new Ball(HumanBodyBones.UpperChest, 0.110f, 0.166f, -0.085f, 0.082f),
            new Ball(HumanBodyBones.UpperChest, 0.014f, 0.154f, -0.061f, 0.094f),
            new Ball(HumanBodyBones.UpperChest, 0.074f, 0.106f, -0.073f, 0.116f),
            new Ball(HumanBodyBones.UpperChest, 0.062f, 0.082f, -0.061f, 0.121f),
            new Ball(HumanBodyBones.UpperChest, 0.110f, 0.046f, -0.085f, 0.086f),
            new Ball(HumanBodyBones.UpperChest, 0.038f, 0.022f, -0.049f, 0.120f),
            new Ball(HumanBodyBones.Chest, 0.038f, 0.055f, -0.023f, 0.113f),
            new Ball(HumanBodyBones.Chest, 0.062f, -0.017f, -0.023f, 0.096f),
            new Ball(HumanBodyBones.Chest, 0.014f, -0.065f, -0.011f, 0.105f),
            new Ball(HumanBodyBones.Chest, 0.050f, -0.125f, -0.035f, 0.106f),
            new Ball(HumanBodyBones.Hips, 0.038f, -0.021f, -0.007f, 0.116f),
            new Ball(HumanBodyBones.Hips, 0.038f, -0.057f, -0.019f, 0.120f),
            new Ball(HumanBodyBones.Hips, 0.098f, -0.069f, 0.017f, 0.079f),
        };

        // Kollar önce gelir: el tutarken düşmanın kolları yolundan çekilmez, yalnız dirsek onlardan kaçar
        private const int ArmParts = 6;

        private static readonly Limb[] Limbs =
        {
            new Limb(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.066f, 0.050f),
            new Limb(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.066f, 0.050f),
            new Limb(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.048f, 0.033f),
            new Limb(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.048f, 0.033f),
            new Limb(HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, 0.034f, 0.030f),
            new Limb(HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, 0.034f, 0.030f),
            new Limb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.108f, 0.082f),
            new Limb(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.108f, 0.082f),
            new Limb(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.080f, 0.058f),
            new Limb(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.080f, 0.058f),
        };

        private struct Part
        {
            public Transform From;
            public Transform To;
            public Vector3 Offset; // Kemiğin kendi ekseninde
            public float Thick;
            public float Thin;
            public Vector3 A;
            public Vector3 B;
        }

        private Part[] parts = System.Array.Empty<Part>();
        private int measured = -1;

        // Model T-pozunda ya da dik dururken çağrılır
        public void Initialize(Animator animator)
        {
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            float size = Mathf.Clamp((head.position.y - left.position.y) / ModelHeight, 0.6f, 2f);
            var made = new System.Collections.Generic.List<Part>();
            foreach (Limb limb in Limbs)
                made.Add(new Part
                {
                    From = animator.GetBoneTransform(limb.From),
                    To = animator.GetBoneTransform(limb.To),
                    Thick = limb.Thick * size,
                    Thin = limb.Thin * size,
                });
            foreach (Ball ball in Balls)
            {
                Transform bone = animator.GetBoneTransform(ball.Bone) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
                if (bone == null)
                    continue;
                for (int side = 1; side >= -1; side -= 2)
                {
                    if (side < 0 && ball.Center.x == 0f)
                        break;
                    Vector3 center = new Vector3(ball.Center.x * side, ball.Center.y, ball.Center.z) * size;
                    made.Add(new Part
                    {
                        From = bone,
                        Offset = bone.InverseTransformPoint(bone.position + transform.rotation * center),
                        Thick = ball.Radius * size,
                        Thin = ball.Radius * size,
                    });
                }
            }
            parts = made.ToArray();
        }

        // Yerleri, kemiklerin o karedeki son duruşundan alır
        public void Measure()
        {
            if (measured == Time.frameCount)
                return;
            measured = Time.frameCount;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].From == null)
                    continue;
                parts[i].A = parts[i].From.TransformPoint(parts[i].Offset);
                parts[i].B = parts[i].To != null ? parts[i].To.position : parts[i].A;
            }
        }

        // Noktanın yüzeye uzaklığı (içerideyse eksi) ve yüzeyden dışarı yön
        public float Distance(Vector3 point, bool withArms, out Vector3 away)
        {
            float best = float.MaxValue;
            away = Vector3.up;
            for (int i = withArms ? 0 : ArmParts; i < parts.Length; i++)
            {
                Vector3 axis = parts[i].B - parts[i].A;
                float length = axis.sqrMagnitude;
                float t = length > 1e-6f ? Mathf.Clamp01(Vector3.Dot(point - parts[i].A, axis) / length) : 0f;
                Vector3 way = point - parts[i].A - axis * t;
                float far = way.magnitude;
                float distance = far - Mathf.Lerp(parts[i].Thick, parts[i].Thin, t);
                if (distance >= best || far < 1e-4f)
                    continue;
                best = distance;
                away = way / far;
            }
            return best;
        }
    }
}
