using System;
using UnityEngine;

namespace DotGalacticos.Sound
{
    // Oyunun toplam sesinden geçen son halka. Sesleri bir arada tutan hafif sıkıştırma ve patlamalarda
    // cızırdamayı önleyen sınırlayıcı: silah sesi yüksek ve dolgun kalır, bozulmaz.
    [DisallowMultipleComponent]
    public class MasterBus : MonoBehaviour
    {
        private const float Threshold = 0.22f;
        private const float Ratio = 0.62f;
        private const float MakeUp = 1.7f;
        private const float Ceiling = 0.97f;
        private const float Knee = 0.72f;

        private float envelope;
        private float rate = 48000f;

        private void OnEnable()
        {
            rate = Mathf.Max(8000, AudioSettings.outputSampleRate);
            envelope = 0f;
        }

        // Ses iş parçacığında çalışır: Unity nesnelerine dokunulmaz, bellek ayrılmaz
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float attack = 1f - (float)Math.Exp(-1.0 / (0.006 * rate));
            float release = 1f - (float)Math.Exp(-1.0 / (0.18 * rate));
            for (int i = 0; i + channels <= data.Length; i += channels)
            {
                float peak = 0f;
                for (int c = 0; c < channels; c++)
                    peak = Math.Max(peak, Math.Abs(data[i + c]));
                envelope += (peak - envelope) * (peak > envelope ? attack : release);
                if (!(envelope < 1000f))
                    envelope = 0f;

                float gain = MakeUp;
                if (envelope > Threshold)
                    gain *= (float)Math.Pow(Threshold / envelope, 1f - Ratio);
                for (int c = 0; c < channels; c++)
                    data[i + c] = Limit(data[i + c] * gain);
            }
        }

        // Knee'ye kadar dokunmaz, üstünü yumuşakça Ceiling'in altında tutar
        public static float Limit(float x)
        {
            float size = Math.Abs(x);
            if (size <= Knee)
                return x;
            float room = Ceiling - Knee;
            float over = (size - Knee) / room;
            return Math.Sign(x) * (Knee + room * (over / (1f + over)));
        }
    }
}
