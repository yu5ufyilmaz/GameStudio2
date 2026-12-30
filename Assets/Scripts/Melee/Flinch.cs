using UnityEngine;

namespace DotGalacticos.Melee
{
    // Oyuncunun başının yediği darbeye tepkisi. Baş bir iki karede savrulur, darbenin ağırlığı kadar öyle
    // kalır, sonra kendi ağırlığıyla geri döner ve yerini biraz geçip oturur.
    // Sadece görüntüyü oynatır; oyuncunun nişan aldığı yön değişmez.
    public class Flinch
    {
        // Savrulma hızı (1/sn): tek karede sıçramaz ama göz yolunu seçemez
        private const float AttackRate = 78f;

        // Geri dönüş (1/sn). Sönüm 1'den küçük olduğu için baş yerini biraz geçer.
        private const float ReturnRate = 10.5f;
        private const float ReturnDamping = 0.58f;

        private const float MaxAngle = 24f;
        private const float MaxOffset = 0.24f;

        private Vector3 angles;
        private Vector3 angleSpeed;
        private Vector3 anglePeak;
        private Vector3 offset;
        private Vector3 offsetSpeed;
        private Vector3 offsetPeak;
        private float holdLeft;
        private float dizzyHeldUntil;

        // Sersemlik (0-1): üst üste yenen darbelerle birikir, yavaşça geçer
        public float Dizzy { get; private set; }

        // Derece; x aşağı, y sağa, z sola yatma
        public Vector3 Angles { get; private set; }

        // Gözün kayması (gövde uzayı, metre)
        public Vector3 Offset => offset;

        // peak: başın savrulduğu açı, shift: gözün kaydığı yer, hold: orada asılı kaldığı süre (saniye)
        public void Hit(Vector3 peak, Vector3 shift, float hold)
        {
            // Art arda gelen darbe öncekinin üstüne biner, ama baş hiçbir zaman kopacak kadar dönmez
            anglePeak = Vector3.ClampMagnitude(peak + angles * 0.35f, MaxAngle);
            offsetPeak = Vector3.ClampMagnitude(shift + offset * 0.35f, MaxOffset);
            holdLeft = hold + 0.05f;
        }

        public void Daze(float amount)
        {
            Dizzy = Mathf.Min(1f, Dizzy + amount);
            dizzyHeldUntil = Time.time + 0.7f;
        }

        public void Tick(float deltaTime)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime / 0.004f));
            float step = deltaTime / steps;
            for (int i = 0; i < steps; i++)
            {
                holdLeft -= step;
                bool isHit = holdLeft > 0f;
                float rate = isHit ? AttackRate : ReturnRate;
                float damping = isHit ? 1f : ReturnDamping;
                angleSpeed += (((isHit ? anglePeak : Vector3.zero) - angles) * (rate * rate) - angleSpeed * (2f * damping * rate)) * step;
                angles += angleSpeed * step;
                offsetSpeed += (((isHit ? offsetPeak : Vector3.zero) - offset) * (rate * rate) - offsetSpeed * (2f * damping * rate)) * step;
                offset += offsetSpeed * step;
            }

            if (Time.time > dizzyHeldUntil)
                Dizzy = Mathf.MoveTowards(Dizzy, 0f, 0.24f * deltaTime);
            // Ağır ağır yalpalar, titremez
            float sway = Mathf.SmoothStep(0f, 1f, Dizzy);
            float time = Time.time;
            Angles = angles + new Vector3(Mathf.Sin(time * 1.7f) * 1.3f, Mathf.Sin(time * 1.1f) * 2f, Mathf.Sin(time * 1.4f + 0.6f) * 4f) * sway;
        }

        public void Clear()
        {
            angles = angleSpeed = offset = offsetSpeed = Angles = Vector3.zero;
            holdLeft = Dizzy = 0f;
        }
    }
}
