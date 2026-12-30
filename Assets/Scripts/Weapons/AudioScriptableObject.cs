using DotGalacticos.Sound;
using UnityEngine;

namespace DotGalacticos.Guns
{
    [CreateAssetMenu(fileName = "Audio Config", menuName = "Guns/Audio Config", order = 5)]
    public class AudioScriptableObject : ScriptableObject, System.ICloneable
    {
        [Range(0f, 1f)]
        public float Volume = 1f;

        [Tooltip("Ateş sesinin katmanlı hali: örneğin Gun.Rifle (Assets/Resources/Audio/Gun/Rifle). Boşsa aşağıdaki dosyalar çalar")]
        public string FireEvent;

        public AudioClip[] FireClips;
        public AudioClip EmptyClip;
        public AudioClip ReloadClip;
        public AudioClip LastBulletClip;

        public void PlayShotingClip(AudioSource audioSource, bool IsLastBullet = false)
        {
            if (GameAudio.Has(FireEvent))
                GameAudio.PlayOwn(FireEvent);
            else if (IsLastBullet && LastBulletClip != null)
                GameAudio.PlayOwnClip(LastBulletClip, Volume, SoundBus.Guns);
            else
                GameAudio.PlayOwnClip(FireClips[Random.Range(0, FireClips.Length)], Volume, SoundBus.Guns);
        }

        public void PlayOutOfAmmoClip(AudioSource audioSource)
        {
            if (!CombatSounds.Handling(null, "Dry", audioSource.transform.position, 1f, true))
                GameAudio.PlayOwnClip(EmptyClip, Volume, SoundBus.Foley);
        }

        public void PlayReloadClip(AudioSource audioSource)
        {
            GameAudio.PlayOwnClip(ReloadClip, Volume, SoundBus.Foley);
        }

        public object Clone()
        {
            AudioScriptableObject config = CreateInstance<AudioScriptableObject>();
            Utilities.CopyValues(this, config);
            return config;
        }
    }
}
