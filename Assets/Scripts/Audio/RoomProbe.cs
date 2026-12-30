using UnityEngine;

namespace DotGalacticos.Sound
{
    // Dinleyenin çevresine ışın yollayıp nasıl bir yerde olduğunu ölçer: dar bodrum, geniş salon, sokak.
    // Yankı ve silah kuyruğu buna göre değişir. Odalara elle bir şey koymak gerekmez.
    public class RoomProbe : MonoBehaviour
    {
        private const float Reach = 30f;
        private const int RaysPerTick = 4;
        private const float TickTime = 0.05f;

        private readonly float[] distances = new float[24];
        private readonly float[] hardness = new float[24];
        private readonly Vector3[] ways = new Vector3[24];
        private int next;
        private float nextTick;
        private bool isFresh = true;
        private Vector3 lastEar;
        private AudioReverbZone zone;

        // 0 açık hava, 1 kapalı oda
        public float Indoors { get; private set; }

        // Duvarların ortalama uzaklığı (metre)
        public float Size { get; private set; } = Reach;

        // 0 halı ve kumaş, 1 çıplak taş
        public float Hardness { get; private set; } = 0.6f;

        // Zemin beton ya da taş ve oda dar: bodrum
        public bool IsCellar => Indoors > 0.7f && Hardness > 0.75f && Size < 6f;

        private void Awake()
        {
            // İlk 6 ışın yukarı bakar, tavanı arar; kalanlar yatay halka
            for (int i = 0; i < ways.Length; i++)
            {
                float turn = i * 137.5f;
                float lift = i < 6 ? (i == 0 ? 90f : 55f) : (i % 3 - 1) * 14f;
                ways[i] = Quaternion.Euler(-lift, turn, 0f) * Vector3.forward;
                distances[i] = Reach;
                hardness[i] = 0.6f;
            }

            zone = new GameObject("Oda Yankısı").AddComponent<AudioReverbZone>();
            zone.transform.SetParent(transform, false);
            zone.minDistance = 500f;
            zone.maxDistance = 600f;
            zone.reverbPreset = AudioReverbPreset.User;
            zone.diffusion = 100f;
            zone.density = 100f;
            Shape();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextTick)
                return;
            nextTick = Time.unscaledTime + TickTime;
            Vector3 ear = GameAudio.Ear;
            // Işınlanınca ya da sahne değişince beklemeden ölçülür
            bool isAll = isFresh || (ear - lastEar).sqrMagnitude > 25f;
            isFresh = false;
            lastEar = ear;
            zone.transform.position = ear;

            for (int i = isAll ? ways.Length : RaysPerTick; i > 0; i--)
            {
                Cast(ear, next);
                next = (next + 1) % ways.Length;
            }
            Measure(isAll ? 1f : 0.12f);
            Shape();
        }

        private void Cast(Vector3 ear, int ray)
        {
            if (Physics.Raycast(ear, ways[ray], out RaycastHit hit, Reach, GameAudio.WorldMask, QueryTriggerInteraction.Ignore))
            {
                distances[ray] = hit.distance;
                hardness[ray] = Surfaces.Hardness(Surfaces.Of(hit));
            }
            else
            {
                distances[ray] = Reach;
                hardness[ray] = 0f;
            }
        }

        private void Measure(float blend)
        {
            float roof = 0f;
            for (int i = 0; i < 6; i++)
                roof += distances[i] < 12f ? 1f / 6f : 0f;
            float walls = 0f;
            float size = 0f;
            float hard = 0f;
            int found = 0;
            for (int i = 0; i < ways.Length; i++)
            {
                if (i >= 6)
                    walls += distances[i] < Reach ? 1f / (ways.Length - 6) : 0f;
                size += Mathf.Min(distances[i], 20f) / ways.Length;
                if (distances[i] < Reach)
                {
                    hard += hardness[i];
                    found++;
                }
            }
            float indoors = Mathf.Clamp01(roof * 1.25f - 0.15f) * Mathf.Clamp01(walls * 1.4f - 0.2f);
            Indoors = Mathf.Lerp(Indoors, indoors, blend);
            Size = Mathf.Lerp(Size, size, blend);
            if (found > 0)
                Hardness = Mathf.Lerp(Hardness, hard / found, blend);
        }

        private void Shape()
        {
            float big = Mathf.InverseLerp(1.5f, 12f, Size);
            // Desibelin yüzde biri: -10000 hiç, 0 tam
            zone.room = Mathf.RoundToInt(Mathf.Lerp(-3400f, -1300f, Indoors));
            zone.roomHF = Mathf.RoundToInt(Mathf.Lerp(-2600f, -500f, Hardness * Indoors));
            zone.roomLF = 0;
            zone.decayTime = Mathf.Lerp(Mathf.Lerp(0.35f, 1.9f, big) * Mathf.Lerp(0.6f, 1.3f, Hardness), 1.3f, 1f - Indoors);
            zone.decayHFRatio = Mathf.Lerp(0.35f, 0.85f, Hardness);
            zone.reflections = Mathf.RoundToInt(Mathf.Lerp(-2400f, Mathf.Lerp(200f, -700f, big), Indoors));
            zone.reflectionsDelay = Mathf.Clamp(Size / 343f * 2f, 0.003f, 0.09f);
            zone.reverb = Mathf.RoundToInt(Mathf.Lerp(-2200f, 100f, Indoors));
            zone.reverbDelay = Mathf.Lerp(0.008f, 0.04f, big);
        }
    }
}
