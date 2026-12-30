using DotGalacticos.Melee;
using UnityEngine;

namespace DotGalacticos.Sound
{
    // Kimsenin çalmadığı sesler: odanın uğultusu, rüzgâr, damlayan su, gıcırdayan ev; bir de oyuncunun
    // içinden gelenler: canı azalınca kalbi, öfkelenince kulağındaki uğultu, ağır çekimin giriş çıkışı.
    public class SoundScenery : MonoBehaviour
    {
        private SoundHandle room;
        private SoundHandle cellar;
        private SoundHandle wind;
        private SoundHandle heart;
        private SoundHandle rage;

        private PlayerHealth health;
        private PlayerMelee melee;
        private float nextSearch;
        private float nextDetail;
        private bool wasEnraged;
        private bool wasSlow;

        // Başka bir kod kalbi hızlandırmak isterse (0-1): tehlike, korku, öfke
        public static float Tension { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Tension = 0f;
        }

        private void Update()
        {
            if (health == null && Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + 1f;
                health = FindFirstObjectByType<PlayerHealth>();
                melee = health != null ? health.GetComponentInChildren<PlayerMelee>() : null;
                nextDetail = Time.time + 6f;
            }
            bool isPlaying = health != null && !LoadingScreen.IsVisible;
            float indoors = GameAudio.Room != null ? GameAudio.Room.Indoors : 0f;
            bool isCellar = GameAudio.Room != null && GameAudio.Room.IsCellar;
            float step = Time.unscaledDeltaTime;

            Keep(ref room, "Ambience.Room", isPlaying && !isCellar ? indoors : 0f, step);
            Keep(ref cellar, "Ambience.Cellar", isPlaying && isCellar ? 1f : 0f, step);
            // Rüzgâr içeriden de çok hafif duyulur
            Keep(ref wind, "Ambience.Wind", isPlaying ? Mathf.Lerp(1f, 0.14f, indoors) : 0f, step);
            if (isPlaying)
            {
                Details(indoors, isCellar);
                Body(step);
            }
            else
            {
                Keep(ref heart, "Mood.Heart", 0f, step);
                Keep(ref rage, "Mood.Rage", 0f, step);
            }
        }

        // Dinleyenin çevresinde arada bir küçük bir ses
        private void Details(float indoors, bool isCellar)
        {
            if (Time.time < nextDetail || indoors < 0.6f)
                return;
            nextDetail = Time.time + (isCellar ? Random.Range(2.5f, 9f) : Random.Range(9f, 24f));
            Vector3 side = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            Vector3 place = GameAudio.Ear + side * Random.Range(3f, 7f) + Vector3.up * Random.Range(0.5f, 2.2f);
            string detail = isCellar
                ? (Random.value < 0.75f ? "Ambience.Drip" : "Ambience.Settle")
                : (Random.value < 0.55f ? "Ambience.HouseCreak" : "Ambience.Settle");
            GameAudio.Play(detail, place, Random.Range(0.4f, 1f));
        }

        private void Body(float step)
        {
            float life = health.MaxHealth > 0 ? (float)health.CurrentHealth / health.MaxHealth : 1f;
            float fear = health.CurrentHealth > 0 ? Mathf.InverseLerp(0.4f, 0.1f, life) : 0f;
            float anger = melee != null ? melee.Rage : 0f;
            bool isEnraged = melee != null && melee.IsEnraged;

            float beat = Mathf.Max(fear, Mathf.Clamp01(Tension), isEnraged ? 0.85f : 0f);
            Keep(ref heart, "Mood.Heart", beat, step);
            if (heart != null)
                heart.Pitch = Mathf.Lerp(0.95f, 1.55f, Mathf.Max(fear * 0.8f, anger));

            Keep(ref rage, "Mood.Rage", isEnraged ? Mathf.Lerp(0.5f, 1f, anger) : 0f, step);
            if (isEnraged && !wasEnraged)
                GameAudio.PlayOwn("Mood.RageHit");
            wasEnraged = isEnraged;

            bool isSlow = Time.timeScale > 0f && Time.timeScale < 0.75f;
            if (Time.timeScale > 0f && isSlow != wasSlow)
            {
                GameAudio.PlayOwn(isSlow ? "Mood.SlowIn" : "Mood.SlowOut");
                wasSlow = isSlow;
            }
        }

        // Döngüyü istenen yüksekliğe yavaşça getirir; sıfırlanınca kanalı bırakır
        private static void Keep(ref SoundHandle handle, string name, float goal, float step)
        {
            if (handle == null || handle.IsStopped)
            {
                if (goal < 0.03f)
                    return;
                handle = GameAudio.PlayOwn(name);
                if (handle == null)
                    return;
                handle.Volume = 0f;
            }
            handle.Volume = Mathf.MoveTowards(handle.Volume, goal, 0.7f * step);
            if (goal < 0.03f && handle.Volume < 0.03f)
            {
                handle.Stop(0.1f);
                handle = null;
            }
        }
    }
}
