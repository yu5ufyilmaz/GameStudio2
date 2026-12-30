using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DotGalacticos.Sound
{
    // Oyundaki bütün seslerin çıktığı yer. Kendi kendini kurar, sahneye bir şey eklemek gerekmez.
    //   GameAudio.Play("Finish.PorcelainBreak", nokta);          dünyada bir ses
    //   GameAudio.Play("Melee.Flesh", nokta, 0.8f);              şiddeti 0-1
    //   GameAudio.PlayOwn("Gun.Rifle");                          oyuncunun kendi sesi
    //   var su = GameAudio.Play("Finish.WaterRun", nokta); su?.Stop(2f);   döngü
    public class GameAudio : MonoBehaviour
    {
        private const string Folder = "Audio/";
        private const int VoiceCount = 56;
        private const float SoundSpeed = 343f;
        private const float OpenCutoff = 22000f;

        // Duvarların arkasını ararken bakılan katmanlar: Default, Obstacle, Ground, Probs
        public const int WorldMask = (1 << 0) | (1 << 7) | (1 << 8) | (1 << 16);

        // Kanalların birbirine göre yüksekliği. Sıra SoundBus ile aynı.
        private static readonly float[] BusGain = { 1f, 0.8f, 0.95f, 0.85f, 0.5f, 0.75f, 0.5f, 0.6f, 0.75f };

        // Silah patlayınca hangi kanal ne kadar kısılır
        private static readonly float[] BusDuck = { 0f, 0.1f, 0.1f, 0.25f, 0.7f, 0.35f, 0.85f, 0f, 0.35f };

        private static GameAudio instance;
        private static bool isQuitting;
        private static readonly Dictionary<string, SoundEvent> Events = new Dictionary<string, SoundEvent>();

        private readonly SoundVoice[] voices = new SoundVoice[VoiceCount];
        private readonly List<SoundHandle> handles = new List<SoundHandle>();
        private readonly Dictionary<SoundEvent, float> lastPlayed = new Dictionary<SoundEvent, float>();
        private readonly Dictionary<SoundLayer, int> lastClip = new Dictionary<SoundLayer, int>();
        private readonly Dictionary<AudioClip, SoundEvent> loose = new Dictionary<AudioClip, SoundEvent>();
        private AudioListener listener;
        private float nextListenerSearch;
        private float duck;
        private float duckHold;
        private float worldPitch = 1f;

        public static RoomProbe Room { get; private set; }

        // Müzik de silah seslerinin altında kısılır
        public static float MusicDuck => instance != null ? 1f - 0.55f * instance.duck : 1f;

        // Son çalan olaylar; F9 ekranı bunu gösterir
        internal static readonly Queue<string> History = new Queue<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            instance = null;
            isQuitting = false;
            Events.Clear();
            History.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Build()
        {
            if (instance != null || isQuitting)
                return;
            var body = new GameObject("Game Audio");
            DontDestroyOnLoad(body);
            instance = body.AddComponent<GameAudio>();
            Room = body.AddComponent<RoomProbe>();
            body.AddComponent<SoundScenery>();
            body.AddComponent<SoundScreen>();
        }

        private void Awake()
        {
            var flat = new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(1f, 1f, 0f, 0f));
            for (int i = 0; i < voices.Length; i++)
                voices[i] = new SoundVoice(transform, i + 1, flat);
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        // Bölüm yeniden başlayınca eskisinden kalan sesler (akan su, yanan ocak) sürmesin
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single)
                return;
            foreach (SoundHandle handle in handles)
                if (!handle.IsOwn)
                    handle.Stop();
        }

        private void OnApplicationQuit()
        {
            isQuitting = true;
        }

        #region Çalmak

        public static bool Has(string name)
        {
            return !string.IsNullOrEmpty(name) && Find(name) != null;
        }

        public static SoundEvent Find(string name)
        {
            if (!Events.TryGetValue(name, out SoundEvent sound))
            {
                // "Gun.Rifle" -> Resources/Audio/Gun/Rifle.asset
                sound = Resources.Load<SoundEvent>(Folder + name.Replace('.', '/'));
                if (sound != null)
                    sound.Id = name;
                Events[name] = sound;
            }
            return sound;
        }

        // strength: olayın şiddeti, 0-1. Hem yüksekliği hem hangi katmanların gireceğini belirler.
        public static SoundHandle Play(string name, Vector3 position, float strength = 1f, float pitch = 1f)
        {
            return Start(Load(name), position, null, strength, pitch, false);
        }

        // Ses, sahibiyle birlikte gider
        public static SoundHandle PlayOn(string name, Transform target, float strength = 1f, float pitch = 1f)
        {
            return target == null ? null : Start(Load(name), target.position, target, strength, pitch, false);
        }

        // Oyuncunun kendi sesi: yakından, iki kulakta birden duyulur
        public static SoundHandle PlayOwn(string name, float strength = 1f, float pitch = 1f)
        {
            return Start(Load(name), Ear, null, strength, pitch, true);
        }

        public static SoundHandle Play(SoundEvent sound, Vector3 position, float strength = 1f, float pitch = 1f)
        {
            return Start(sound, position, null, strength, pitch, false);
        }

        public static SoundHandle PlayOwn(SoundEvent sound, float strength = 1f, float pitch = 1f)
        {
            return Start(sound, Ear, null, strength, pitch, true);
        }

        // Katmanı olmayan tek bir dosyayı da aynı odaya, duvarlara ve mikse sokar.
        // AudioSource.PlayClipAtPoint yerine bunu kullan.
        public static SoundHandle PlayClip(
            AudioClip clip, Vector3 position, float volume = 1f, SoundBus bus = SoundBus.World, float pitch = 1f, float range = 45f)
        {
            return StartClip(clip, position, volume, bus, pitch, range, false);
        }

        public static SoundHandle PlayOwnClip(AudioClip clip, float volume = 1f, SoundBus bus = SoundBus.Voice, float pitch = 1f)
        {
            return StartClip(clip, Ear, volume, bus, pitch, 45f, true);
        }

        private static SoundHandle StartClip(
            AudioClip clip, Vector3 position, float volume, SoundBus bus, float pitch, float range, bool isOwn)
        {
            if (clip == null)
                return null;
            Build();
            if (instance == null)
                return null;
            if (!instance.loose.TryGetValue(clip, out SoundEvent sound) || sound == null)
            {
                sound = ScriptableObject.CreateInstance<SoundEvent>();
                sound.name = clip.name;
                sound.hideFlags = HideFlags.DontSave;
                sound.Bus = bus;
                sound.MinDistance = bus == SoundBus.Voice ? 3f : 2f;
                sound.Layers = new[] { new SoundLayer { Name = clip.name, Clips = new[] { clip }, PitchSpread = 0.05f } };
                instance.loose[clip] = sound;
            }
            sound.Range = range;
            SoundHandle handle = Start(sound, position, null, 1f, pitch, isOwn);
            if (handle != null)
                handle.Volume = volume;
            return handle;
        }

        // Dinleyenin yeri; kamera yoksa dünyanın ortası
        public static Vector3 Ear =>
            instance != null && instance.listener != null ? instance.listener.transform.position : Vector3.zero;

        private static SoundEvent Load(string name)
        {
            SoundEvent sound = Find(name);
#if UNITY_EDITOR
            if (sound == null && !missing.Contains(name))
            {
                missing.Add(name);
                Debug.LogWarning("Ses olayı yok: Assets/Resources/Audio/" + name.Replace('.', '/') + ".asset");
            }
#endif
            return sound;
        }

#if UNITY_EDITOR
        private static readonly HashSet<string> missing = new HashSet<string>();
#endif

        private static SoundHandle Start(
            SoundEvent sound, Vector3 position, Transform target, float strength, float pitch, bool isOwn)
        {
            if (sound == null || isQuitting)
                return null;
            Build();
            return instance != null ? instance.Launch(sound, position, target, Mathf.Clamp01(strength), pitch, isOwn) : null;
        }

        private SoundHandle Launch(
            SoundEvent sound, Vector3 position, Transform target, float strength, float pitch, bool isOwn)
        {
            float now = Time.unscaledTime;
            if (sound.Cooldown > 0f && lastPlayed.TryGetValue(sound, out float last) && now - last < sound.Cooldown)
                return null;
            FindListener();
            float distance = isOwn ? 0f : Vector3.Distance(Ear, position);
            if (!sound.IsLoop && distance >= sound.Range)
                return null;
            lastPlayed[sound] = now;

            var handle = new SoundHandle
            {
                Event = sound,
                Position = position,
                Target = target,
                HasTarget = target != null,
                IsOwn = isOwn,
                Strength = strength,
                Pitch = pitch,
            };
            if (!isOwn && sound.Occlusion > 0f)
                handle.Blocked = handle.BlockedGoal = Look(position);
            handle.NextLook = now + Random.Range(0.1f, 0.25f);

            float travel = sound.Travels && distance > 12f ? distance / SoundSpeed : 0f;
            float indoors = Room != null ? Room.Indoors : 0f;
            bool hasVoice = false;
            foreach (SoundLayer layer in sound.Layers)
            {
                if (
                    layer.Clips.Length == 0
                    || strength < layer.MinStrength
                    || !layer.IsFor(isOwn)
                    || (layer.Chance < 1f && Random.value > layer.Chance)
                    || layer.WeightIn(indoors) < 0.06f
                    // Döngünün sahibi yaklaşabilir, tek seferlik ses yerinde kalır
                    || (!sound.IsLoop && layer.WeightAt(distance) < 0.02f)
                )
                    continue;
                AudioClip clip = Pick(layer);
                if (clip == null)
                    continue;
                hasVoice |= Speak(handle, layer, clip, travel, indoors);
            }
            if (!hasVoice)
                return null;

            handles.Add(handle);
            if (sound.Duck > 0f)
            {
                float push = sound.Duck * sound.GainAt(distance) * (1f - 0.6f * handle.Blocked);
                if (push > duck)
                    duck = push;
                duckHold = 0.12f;
            }
            Note(sound.Id ?? sound.name, distance, handle.Blocked);
            return handle;
        }

        private bool Speak(SoundHandle handle, SoundLayer layer, AudioClip clip, float travel, float indoors)
        {
            SoundEvent sound = handle.Event;
            float gain =
                layer.Volume
                * Random.Range(1f - layer.VolumeSpread, 1f)
                * layer.WeightIn(indoors)
                * Mathf.Lerp(0.3f, 1f, handle.Strength);

            if (layer.Limit > 0)
                CutOldest(layer);
            SoundVoice voice = Take(sound.Priority);
            if (voice == null)
                return false;

            voice.Handle = handle;
            voice.Layer = layer;
            voice.Gain = gain;
            voice.BasePitch = layer.Pitch * Random.Range(1f - layer.PitchSpread, 1f + layer.PitchSpread);
            voice.Cut = 1f;
            voice.IsCut = false;

            AudioSource source = voice.Source;
            source.clip = clip;
            source.loop = sound.IsLoop;
            source.priority = sound.Priority;
            // Kulağın içindekiler (kalp, arayüz, ortam) odadan bağımsızdır. Oyuncunun çıkardığı sesler ise
            // hemen önünden, iki kulağa yayılarak gelir ki odanın yankısı onlara da işlesin.
            source.spatialBlend = handle.IsOwn && sound.Reverb <= 0f ? 0f : 1f;
            source.reverbZoneMix = sound.Reverb;
            Tune(voice, 0f);

            float delay = travel + layer.Delay + Random.Range(0f, layer.DelaySpread);
            // Ağır çekimde gecikmeler de uzar, katmanlar birbirinden ayrı düşmesin
            if (!sound.IgnoresTime)
                delay /= Mathf.Max(0.3f, worldPitch);
            voice.FreeAt = Time.unscaledTime + delay + 0.1f;
            if (sound.IsLoop && clip.length > 1f)
                source.time = Random.Range(0f, clip.length * 0.9f);
            if (delay > 0.004f)
                source.PlayDelayed(delay);
            else
                source.Play();
            return true;
        }

        // Aynı dosya art arda gelmez
        private AudioClip Pick(SoundLayer layer)
        {
            int count = layer.Clips.Length;
            if (count == 1)
                return layer.Clips[0];
            int pick = lastClip.TryGetValue(layer, out int before)
                ? (before + Random.Range(1, count)) % count
                : Random.Range(0, count);
            lastClip[layer] = pick;
            return layer.Clips[pick];
        }

        private void CutOldest(SoundLayer layer)
        {
            int count = 0;
            SoundVoice oldest = null;
            foreach (SoundVoice voice in voices)
            {
                if (!voice.IsBusy || voice.IsCut || voice.Layer != layer)
                    continue;
                count++;
                if (oldest == null || voice.FreeAt < oldest.FreeAt)
                    oldest = voice;
            }
            if (count >= layer.Limit && oldest != null)
                oldest.IsCut = true;
        }

        // Boş kanal; yoksa en önemsiz ve en kısık olanınki alınır
        private SoundVoice Take(int priority)
        {
            SoundVoice weakest = null;
            float lowest = float.PositiveInfinity;
            foreach (SoundVoice voice in voices)
            {
                if (!voice.IsBusy)
                    return voice;
                if (voice.Handle.Event.Priority < priority || voice.Handle.Event.IsLoop)
                    continue;
                float worth = voice.Loudness - voice.Handle.Event.Priority * 0.01f;
                if (worth < lowest)
                {
                    lowest = worth;
                    weakest = voice;
                }
            }
            weakest?.Free();
            return weakest;
        }

        #endregion

        #region Her kare

        private void LateUpdate()
        {
            FindListener();
            float step = Mathf.Min(0.1f, Time.unscaledDeltaTime);
            float now = Time.unscaledTime;

            // Ağır çekimde sesler pesleşir; duraklatınca dünyanın sesi olduğu yerde durur
            float goal = Time.timeScale <= 0f ? 0f : Mathf.Pow(Mathf.Clamp(Time.timeScale, 0.1f, 1f), 0.45f);
            worldPitch = goal == 0f ? 0f : Mathf.MoveTowards(Mathf.Max(worldPitch, 0.35f), goal, 4f * step);

            duckHold -= step;
            if (duckHold <= 0f)
                duck = Mathf.MoveTowards(duck, 0f, (0.4f + duck * 1.4f) * step);

            Vector3 ear = Ear;
            for (int i = handles.Count - 1; i >= 0; i--)
            {
                SoundHandle handle = handles[i];
                handle.Where();
                if (handle.IsStopped)
                    handle.Fade -= handle.FadeSpeed * step;
                if (!handle.IsOwn && handle.Event.Occlusion > 0f && now >= handle.NextLook)
                {
                    handle.NextLook = now + 0.2f;
                    if ((handle.Position - ear).sqrMagnitude < handle.Event.Range * handle.Event.Range)
                        handle.BlockedGoal = Look(handle.Position);
                }
                handle.Blocked = Mathf.MoveTowards(handle.Blocked, handle.BlockedGoal, 3.5f * step);
            }

            bool isSilent = AudioListener.pause;
            foreach (SoundVoice voice in voices)
            {
                if (!voice.IsBusy)
                    continue;
                if (voice.IsCut)
                    voice.Cut -= step / 0.09f;
                bool hasEnded = !isSilent && !voice.Source.isPlaying && now > voice.FreeAt;
                if (hasEnded || voice.Cut <= 0f || voice.Handle.Fade <= 0f)
                    voice.Free();
                else
                    Tune(voice, step);
            }
            for (int i = handles.Count - 1; i >= 0; i--)
                if (IsSilent(handles[i]))
                    handles.RemoveAt(i);
        }

        private bool IsSilent(SoundHandle handle)
        {
            foreach (SoundVoice voice in voices)
                if (voice.Handle == handle)
                    return false;
            return true;
        }

        // Kanalın yerini, yüksekliğini, perdesini ve boğukluğunu ayarlar
        private void Tune(SoundVoice voice, float step)
        {
            SoundHandle handle = voice.Handle;
            SoundEvent sound = handle.Event;
            int bus = (int)sound.Bus;
            float volume =
                voice.Gain
                * Mathf.Max(0f, voice.Cut)
                * Mathf.Max(0f, handle.Fade)
                * handle.Volume
                * sound.Volume
                * BusGain[bus]
                * (1f - BusDuck[bus] * duck)
                * GameSettings.Sound;
            float cutoff = OpenCutoff;

            if (handle.IsOwn)
            {
                if (listener != null)
                    voice.Place.position = listener.transform.position + listener.transform.forward * 0.3f;
                voice.Source.spread = 180f;
            }
            else
            {
                voice.Place.position = handle.Position;
                float distance = Vector3.Distance(Ear, handle.Position);
                volume *= sound.GainAt(distance) * voice.Layer.WeightAt(distance);
                // Yakındaki ses geniş, uzaktaki bir noktadan
                voice.Source.spread = Mathf.Lerp(110f, 10f, Mathf.InverseLerp(0.5f, 9f, distance));
                // Hava önce tizleri yutar
                cutoff *= Mathf.Exp(-Mathf.Max(0f, distance - 8f) / 45f);
                float blocked = handle.Blocked * sound.Occlusion;
                volume *= Mathf.Lerp(1f, 0.42f, blocked);
                cutoff = Mathf.Min(cutoff, OpenCutoff * Mathf.Pow(650f / OpenCutoff, blocked));
            }

            voice.Loudness = volume;
            voice.Source.volume = Mathf.Clamp01(volume);
            voice.Source.pitch = voice.BasePitch * handle.Pitch * (sound.IgnoresTime ? 1f : worldPitch);

            bool isDull = cutoff < 15000f;
            if (voice.Filter.enabled != isDull)
                voice.Filter.enabled = isDull;
            if (isDull)
                voice.Filter.cutoffFrequency = Mathf.Max(200f, cutoff);
        }

        private static readonly Vector3[] Corners = { Vector3.zero, new Vector3(0.9f, 0.3f, 0f), new Vector3(-0.9f, 0.3f, 0f) };

        // Kulakla ses arasında duvar var mı (0-1). Yanlardan da bakar: köşenin hemen arkası yarı kapalıdır.
        private static float Look(Vector3 position)
        {
            Vector3 ear = Ear;
            Vector3 way = position - ear;
            float distance = way.magnitude;
            if (distance < 1f)
                return 0f;
            way /= distance;
            Quaternion facing = Quaternion.LookRotation(way);
            float blocked = 0f;
            foreach (Vector3 corner in Corners)
            {
                Vector3 to = position + facing * corner - way * 0.25f;
                if (Physics.Linecast(ear, to, WorldMask, QueryTriggerInteraction.Ignore))
                    blocked += 1f / Corners.Length;
            }
            return blocked;
        }

        private void FindListener()
        {
            if (listener != null && listener.isActiveAndEnabled)
                return;
            if (Time.unscaledTime < nextListenerSearch)
                return;
            nextListenerSearch = Time.unscaledTime + 0.5f;
            listener = FindFirstObjectByType<AudioListener>();
            // Son ses: bütün oyunun üstündeki sıkıştırıcı ve sınırlayıcı
            if (listener != null && listener.GetComponent<MasterBus>() == null)
                listener.gameObject.AddComponent<MasterBus>();
        }

        private static void Note(string name, float distance, float blocked)
        {
            if (!SoundScreen.IsOn)
                return;
            History.Enqueue($"{name}   {distance:0} m" + (blocked > 0.3f ? "   duvar arkası" : ""));
            while (History.Count > 14)
                History.Dequeue();
        }

        internal static string Status()
        {
            if (instance == null)
                return "";
            int busy = 0;
            foreach (SoundVoice voice in instance.voices)
                if (voice.IsBusy)
                    busy++;
            return $"Kanal {busy}/{VoiceCount}   Kısma %{instance.duck * 100f:0}";
        }

        #endregion
    }
}
