using UnityEngine;

namespace DotGalacticos.Sound
{
    // Elden düşen şarjör ve boş kovan yere değince ses çıkarır
    public class DropSound : MonoBehaviour
    {
        public string Sound = "Prop.Casing";

        private float quietUntil;
        private int count;

        private void OnCollisionEnter(Collision collision)
        {
            float speed = collision.relativeVelocity.magnitude;
            if (count >= 3 || speed < 0.5f || Time.time < quietUntil)
                return;
            count++;
            quietUntil = Time.time + 0.09f;
            GameAudio.Play(Sound, transform.position, Mathf.InverseLerp(0.2f, 4.5f, speed) / count);
        }
    }
}
