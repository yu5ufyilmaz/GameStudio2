using Gelibolu.Actors;
using UnityEngine;

namespace DotGalacticos.Sound
{
    // Yığılan düşmanın gövdesi yere vurduğu an ses çıkarır. Düşme animasyon değil fizik olduğundan
    // an önceden bilinmez: kalçanın düşüş hızı birden kesilince çarpmış demektir.
    public class BodyFallSound : MonoBehaviour
    {
        private const float Watch = 3f;

        private EnemyReactions body;
        private float until;
        private float lastHeight;
        private float fallSpeed;
        private float quietUntil;

        public void Follow(EnemyReactions owner, PhysicalReactionController reactions)
        {
            body = owner;
            reactions.StateChanged += OnStateChanged;
            enabled = false;
        }

        private void OnStateChanged(ReactionState state)
        {
            if (state != ReactionState.Ragdoll && state != ReactionState.Falling)
                return;
            until = Time.time + Watch;
            lastHeight = body.HipsPoint.y;
            fallSpeed = 0f;
            enabled = true;
        }

        private void LateUpdate()
        {
            float step = Time.deltaTime;
            if (step <= 0f)
                return;
            float height = body.HipsPoint.y;
            float speed = (lastHeight - height) / step;
            lastHeight = height;
            // Bir karelik titreme değil, gerçek düşüş hızı
            float before = fallSpeed;
            fallSpeed = Mathf.Lerp(fallSpeed, speed, 1f - Mathf.Exp(-30f * step));
            if (before > 0.9f && speed < before * 0.35f && Time.time > quietUntil)
            {
                quietUntil = Time.time + 0.35f;
                fallSpeed = 0f;
                GameAudio.Play("Body.Fall", body.HipsPoint, Mathf.InverseLerp(0.4f, 3.6f, before));
            }
            if (Time.time > until)
                enabled = false;
        }
    }
}
