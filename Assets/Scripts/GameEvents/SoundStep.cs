using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    [StepName("Ses")]
    [AddComponentMenu("Sins/Event Steps/Sound")]
    public class SoundStep : EventStep
    {
        [Tooltip("Birden fazlaysa rastgele biri çalar")]
        [SerializeField]
        private AudioClip[] clips = new AudioClip[0];

        [Range(0f, 1f)]
        [SerializeField]
        private float volume = 1f;

        [Tooltip("İşaretliyse ses adımın yerinden gelir, değilse oyuncunun kulağında çalar")]
        [SerializeField]
        private bool isInWorld = true;

        [Tooltip("Sesin duyulduğu en uzak mesafe (metre)")]
        [SerializeField]
        private float range = 25f;

        private AudioSource source;

        public override IEnumerator Play(GameEvent owner)
        {
            if (clips.Length == 0)
                yield break;
            if (source == null)
            {
                source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
            }
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            if (clip == null)
                yield break;
            source.clip = clip;
            source.volume = volume * SoundVolume;
            source.spatialBlend = isInWorld ? 1f : 0f;
            source.minDistance = 1.5f;
            source.maxDistance = range;
            source.Play();
            yield return new WaitForSeconds(clip.length);
        }
    }
}
