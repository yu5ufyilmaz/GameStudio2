using DotGalacticos.Sound;
using System.Collections;
using UnityEngine;

namespace DotGalacticos.Events
{
    [StepName("Ses")]
    [AddComponentMenu("Sins/Event Steps/Sound")]
    public class SoundStep : EventStep
    {
        [Tooltip("Katmanlı ses (Assets/Resources/Audio). Seçilirse aşağıdaki dosyaların yerine o çalar")]
        [SerializeField]
        private SoundEvent sound;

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

        public override IEnumerator Play(GameEvent owner)
        {
            if (sound != null)
            {
                if (isInWorld)
                    GameAudio.Play(sound, transform.position, volume);
                else
                    GameAudio.PlayOwn(sound, volume);
                yield break;
            }
            AudioClip clip = clips.Length > 0 ? clips[Random.Range(0, clips.Length)] : null;
            if (clip == null)
                yield break;
            if (isInWorld)
                GameAudio.PlayClip(clip, transform.position, volume, SoundBus.World, 1f, range);
            else
                GameAudio.PlayOwnClip(clip, volume, SoundBus.World);
            yield return new WaitForSeconds(clip.length);
        }
    }
}
