using UnityEngine;

namespace DotGalacticos.Sound
{
    // Bir olayın çalınışı. Bütün katmanları aynı yerden gelir, aynı duvarın arkasında kalır.
    public class SoundHandle
    {
        internal SoundEvent Event;
        internal Vector3 Position;
        internal Transform Target;
        internal Vector3 Offset;
        internal bool HasTarget;
        internal bool IsOwn;
        internal float Strength;

        // Duvarın ne kadar kapattığı (0-1) ve gideceği değer
        internal float Blocked;
        internal float BlockedGoal;
        internal float NextLook;
        internal float Fade = 1f;
        internal float FadeSpeed;

        // Döngülerde kodun ayarladığı yükseklik ve perde
        public float Volume = 1f;
        public float Pitch = 1f;

        public bool IsStopped => FadeSpeed > 0f;

        // Kendi hareketinin sonuna kadar yumuşakça susar
        public void Stop(float seconds = 0.15f)
        {
            FadeSpeed = 1f / Mathf.Max(0.02f, seconds);
        }

        internal Vector3 Where()
        {
            if (HasTarget)
            {
                // Sahibi yok olduysa son yerinde kalır
                if (Target != null)
                    Position = Target.TransformPoint(Offset);
                else if (Event != null && Event.IsLoop && !IsStopped)
                    Stop();
            }
            return Position;
        }
    }

    // Havuzdaki tek bir ses kanalı
    internal class SoundVoice
    {
        public readonly AudioSource Source;
        public readonly AudioLowPassFilter Filter;
        public readonly Transform Place;

        public SoundHandle Handle;
        public SoundLayer Layer;
        public float Gain;
        public float BasePitch;
        public float FreeAt;

        // Katmanın sınırı aşılınca eskisi kısa sürede susar
        public float Cut = 1f;
        public bool IsCut;
        public float Loudness;

        public bool IsBusy => Handle != null;

        public SoundVoice(Transform parent, int number, AnimationCurve flat)
        {
            var body = new GameObject("Ses " + number);
            body.transform.SetParent(parent, false);
            Place = body.transform;
            Source = body.AddComponent<AudioSource>();
            Source.playOnAwake = false;
            Source.dopplerLevel = 0f;
            Source.maxDistance = 1000f;
            // Uzaklığı GameAudio hesaplar; kaynağın kendi azalması düz bırakılır
            Source.rolloffMode = AudioRolloffMode.Custom;
            Source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, flat);
            Filter = body.AddComponent<AudioLowPassFilter>();
            Filter.enabled = false;
        }

        public void Free()
        {
            if (Source != null)
            {
                Source.Stop();
                Source.clip = null;
            }
            Handle = null;
            Layer = null;
        }
    }
}
