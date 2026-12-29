using UnityEngine;

namespace DotGalacticos.Melee
{
    // Düşmanın yakasını, kafasını ve yüzünü kavrayan ellerin yeri. Noktalar kamera uzayındadır.
    // Sol el de sağ ele göre yazılır; aynalamayı FirstPersonView yapar.
    public static class HandGrips
    {
        private static readonly Vector3 ArmElbow = new Vector3(0.7f, -1f, -0.1f);

        public static HandPose Collar(HandPose grip, Vector3 collar)
        {
            collar.x = -collar.x;
            Vector3 wrist = collar - grip.Fingers.normalized * 0.09f;
            grip.Wrist += Vector3.ClampMagnitude(wrist - grip.Wrist, 0.26f);
            return grip;
        }

        // Atışta savrulan gövdenin kumaşını tutan el; gövde nereye giderse gitsin kolun yettiği yere kadar peşinden gider
        public static HandPose Cloth(HandPose grip, Vector3 point, bool right)
        {
            if (!right)
                point.x = -point.x;
            // El, tuttuğu yere doğru uzanır
            Vector3 way = point - new Vector3(0.17f, -0.22f, 0f);
            Vector3 fingers = Vector3.Slerp(grip.Fingers.normalized, way.normalized, 0.6f);
            Vector3 wrist = point - fingers * 0.09f;
            wrist.x = Mathf.Clamp(wrist.x, -0.24f, 0.36f);
            wrist.y = Mathf.Clamp(wrist.y, -0.33f, 0.12f);
            wrist.z = Mathf.Clamp(wrist.z, 0.2f, 0.54f);
            grip.Wrist = wrist;
            grip.Fingers = fingers;
            return grip;
        }

        // Kafanın iki yanındaki eller: sağ el çenede, sol el şakağın üstünde.
        // turn: kafayla birlikte dönme (derece), squeeze: sıkma (metre)
        public static void Head(Vector3 center, float turn, float squeeze, out HandPose left, out HandPose right)
        {
            Quaternion spin = Quaternion.AngleAxis(turn, Vector3.up);
            right = HeadHand(center, spin, new Vector3(0.105f - squeeze, -0.115f, -0.05f), new Vector3(-0.2f, 0.5f, 1f), new Vector3(-1f, 0.2f, 0.1f));
            left = HeadHand(center, spin, new Vector3(-0.108f + squeeze, -0.03f, -0.01f), new Vector3(0.12f, 0.5f, 1f), new Vector3(1f, 0f, 0.1f));
            left.Wrist.x = -left.Wrist.x;
            left.Fingers.x = -left.Fingers.x;
            left.Palm.x = -left.Palm.x;
        }

        private static HandPose HeadHand(Vector3 center, Quaternion spin, Vector3 touch, Vector3 fingers, Vector3 palm)
        {
            fingers = spin * fingers.normalized;
            Vector3 wrist = center + spin * touch - fingers * 0.1f;
            // Kolun yetişemeyeceği yere gitmesin
            wrist.z = Mathf.Clamp(wrist.z, 0.2f, 0.56f);
            return new HandPose { Wrist = wrist, Fingers = fingers, Palm = spin * palm, Elbow = ArmElbow };
        }

        // Sağ avuç yüzde
        public static HandPose Face(Vector3 head, float push)
        {
            Vector3 fingers = new Vector3(-0.1f, 0.95f, 0.35f).normalized;
            Vector3 wrist = head + new Vector3(0.01f, -0.015f, -0.1f + 0.02f * push) - fingers * 0.09f;
            wrist.z = Mathf.Clamp(wrist.z, 0.18f, 0.58f);
            return new HandPose { Wrist = wrist, Fingers = fingers, Palm = new Vector3(-0.1f, -0.3f, 1f), Elbow = ArmElbow };
        }
    }
}
