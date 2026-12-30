using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DotGalacticos.Sound;
using UnityEditor;
using UnityEngine;

// Sins > Ses Masası: oyundaki bütün katmanlı sesler tek listede. Oyunu başlatmadan dinlenir, her
// katmanı tek tek açılır, yeni bir paketten dosya sürüklenip değiştirilir.
public class SoundTable : EditorWindow
{
    private const string EventFolder = "Assets/Resources/Audio";
    private const string PackFolder = "Assets/Arts/Sounds/Paket";
    private const int Rate = 44100;

    private readonly List<(string Id, SoundEvent Sound)> all = new List<(string, SoundEvent)>();
    private SoundEvent selected;
    private Editor inspector;
    private string search = "";
    private Vector2 listScroll;
    private Vector2 detailScroll;
    private float distance;
    private float strength = 1f;
    private bool isIndoors = true;
    private bool isOwn = true;

    [MenuItem("Sins/Ses Masası")]
    private static void Open()
    {
        GetWindow<SoundTable>("Ses Masası").minSize = new Vector2(760f, 420f);
    }

    private void OnEnable()
    {
        Refresh();
    }

    private void OnDisable()
    {
        if (inspector != null)
            DestroyImmediate(inspector);
    }

    private void Refresh()
    {
        all.Clear();
        foreach (string guid in AssetDatabase.FindAssets("t:SoundEvent", new[] { EventFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string id = path.Substring(EventFolder.Length + 1).Replace(".asset", "").Replace('/', '.');
            all.Add((id, AssetDatabase.LoadAssetAtPath<SoundEvent>(path)));
        }
        all.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField, GUILayout.Width(220f));
            if (GUILayout.Button("Yenile", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                Refresh();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Paket klasörlerini aç", EditorStyles.toolbarButton))
                MakePackFolders();
            if (GUILayout.Button("Paketi yerleştir", EditorStyles.toolbarButton))
                PlacePack();
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            DrawList();
            DrawDetail();
        }
    }

    private void DrawList()
    {
        listScroll = EditorGUILayout.BeginScrollView(listScroll, GUILayout.Width(260f));
        string group = null;
        foreach ((string id, SoundEvent sound) in all)
        {
            if (sound == null || (search.Length > 0 && id.IndexOf(search, System.StringComparison.OrdinalIgnoreCase) < 0))
                continue;
            string head = id.Split('.')[0];
            if (head != group)
            {
                group = head;
                GUILayout.Label(group, EditorStyles.boldLabel);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("►", GUILayout.Width(26f)))
                {
                    Select(sound);
                    Listen(sound);
                }
                bool isSelected = GUILayout.Toggle(selected == sound, id, "Button");
                if (isSelected && selected != sound)
                    Select(sound);
            }
        }
        EditorGUILayout.EndScrollView();
    }

    private void Select(SoundEvent sound)
    {
        selected = sound;
        Editor.CreateCachedEditor(sound, null, ref inspector);
    }

    private void DrawDetail()
    {
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
        if (selected == null)
        {
            EditorGUILayout.HelpBox("Soldan bir ses seç. ► düğmesi bütün katmanları birlikte çalar.", MessageType.Info);
            EditorGUILayout.EndScrollView();
            return;
        }
        distance = EditorGUILayout.Slider("Uzaklık (metre)", distance, 0f, selected.Range);
        strength = EditorGUILayout.Slider("Şiddet", strength, 0f, 1f);
        isIndoors = EditorGUILayout.Toggle("Kapalı mekân", isIndoors);
        isOwn = EditorGUILayout.Toggle("Oyuncunun kendi sesi", isOwn);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Dinle", GUILayout.Height(28f)))
                Listen(selected);
            if (GUILayout.Button("Sustur", GUILayout.Height(28f), GUILayout.Width(80f)))
                Stop();
        }
        foreach (SoundLayer layer in selected.Layers)
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{layer.Name}  ({layer.Clips.Length} dosya)");
                if (GUILayout.Button("Tek başına", GUILayout.Width(90f)))
                    PlayMix(Mix(new[] { layer }, false));
            }
        EditorGUILayout.Space();
        if (inspector != null)
            inspector.OnInspectorGUI();
        EditorGUILayout.EndScrollView();
    }

    #region Dinleme

    private void Listen(SoundEvent sound)
    {
        PlayMix(Mix(sound.Layers, true, sound));
    }

    // Katmanları oyundaki gibi seçip tek dosyada birleştirir. Yankı ve duvar yoktur, onlar oyunda eklenir.
    private AudioClip Mix(IEnumerable<SoundLayer> layers, bool usesRules, SoundEvent sound = null)
    {
        var mix = new float[Rate * 2 * 8];
        int end = 0;
        foreach (SoundLayer layer in layers)
        {
            if (layer.Clips.Length == 0)
                continue;
            float gain = layer.Volume;
            if (usesRules)
            {
                if (strength < layer.MinStrength || !layer.IsFor(isOwn) || Random.value > layer.Chance)
                    continue;
                gain *= layer.WeightAt(distance) * layer.WeightIn(isIndoors ? 1f : 0f) * Mathf.Lerp(0.3f, 1f, strength)
                    * sound.Volume * sound.GainAt(distance);
            }
            AudioClip clip = layer.Clips[Random.Range(0, layer.Clips.Length)];
            float[] data = Read(clip);
            if (data == null || gain <= 0.001f)
                continue;
            float speed = layer.Pitch * Random.Range(1f - layer.PitchSpread, 1f + layer.PitchSpread) * clip.frequency / Rate;
            int start = Mathf.RoundToInt((usesRules ? layer.Delay + Random.Range(0f, layer.DelaySpread) : 0f) * Rate);
            int count = Mathf.Min(Mathf.FloorToInt((clip.samples - 2) / speed), mix.Length / 2 - start);
            for (int i = 0; i < count; i++)
            {
                float at = i * speed;
                int from = (int)at;
                float part = at - from;
                for (int side = 0; side < 2; side++)
                {
                    int channel = Mathf.Min(side, clip.channels - 1);
                    float a = data[from * clip.channels + channel];
                    float b = data[(from + 1) * clip.channels + channel];
                    mix[(start + i) * 2 + side] += (a + (b - a) * part) * gain;
                }
            }
            end = Mathf.Max(end, start + count);
        }
        if (end <= 0)
            return null;
        for (int i = 0; i < end * 2; i++)
            mix[i] = MasterBus.Limit(mix[i]);
        AudioClip result = AudioClip.Create("Ses Masası", end, 2, Rate, false);
        result.SetData(mix.Take(end * 2).ToArray(), 0);
        return result;
    }

    // Sıkıştırılmış saklanan uzun sesler doğrudan okunamaz; geçici olarak açılmış bir kopyası okunur
    private static float[] Read(AudioClip clip)
    {
        if (clip == null)
            return null;
        var data = new float[clip.samples * clip.channels];
        if (clip.loadType == AudioClipLoadType.DecompressOnLoad)
        {
            if (clip.loadState != AudioDataLoadState.Loaded)
                clip.LoadAudioData();
            return clip.GetData(data, 0) ? data : null;
        }
        string path = AssetDatabase.GetAssetPath(clip);
        if (!(AssetImporter.GetAtPath(path) is AudioImporter importer))
            return null;
        AudioImporterSampleSettings kept = importer.defaultSampleSettings;
        AudioImporterSampleSettings open = kept;
        open.loadType = AudioClipLoadType.DecompressOnLoad;
        importer.defaultSampleSettings = open;
        importer.SaveAndReimport();
        AudioClip loaded = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        loaded.LoadAudioData();
        bool isRead = loaded.GetData(data, 0);
        importer.defaultSampleSettings = kept;
        importer.SaveAndReimport();
        return isRead ? data : null;
    }

    // Unity'nin kendi ses önizlemesi; herkese açık bir çağrısı yok
    private static void PlayMix(AudioClip clip)
    {
        Stop();
        if (clip != null)
            Preview("PlayPreviewClip")?.Invoke(null, new object[] { clip, 0, false });
    }

    private static void Stop()
    {
        Preview("StopAllPreviewClips")?.Invoke(null, null);
    }

    private static MethodInfo Preview(string name)
    {
        return typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil")
            ?.GetMethod(name, BindingFlags.Static | BindingFlags.Public);
    }

    #endregion

    #region Paket

    // Her katman için boş bir klasör: Paket/Gun/Rifle/Gövde. İndirilen paketin dosyaları içine atılır.
    private void MakePackFolders()
    {
        foreach ((string id, SoundEvent sound) in all)
            foreach (SoundLayer layer in sound.Layers)
                Directory.CreateDirectory(FolderOf(id, layer));
        AssetDatabase.Refresh();
        EditorUtility.RevealInFinder(PackFolder);
    }

    // Dolu klasörlerdeki dosyalar, o katmanın dosyalarının yerine geçer. Boş klasöre dokunulmaz.
    private void PlacePack()
    {
        int count = 0;
        foreach ((string id, SoundEvent sound) in all)
            foreach (SoundLayer layer in sound.Layers)
            {
                string folder = FolderOf(id, layer);
                if (!AssetDatabase.IsValidFolder(folder))
                    continue;
                AudioClip[] clips = AssetDatabase.FindAssets("t:AudioClip", new[] { folder })
                    .Select(guid => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid)))
                    .Where(clip => clip != null)
                    .ToArray();
                if (clips.Length == 0)
                    continue;
                Undo.RecordObject(sound, "Paketi yerleştir");
                layer.Clips = clips;
                EditorUtility.SetDirty(sound);
                count++;
            }
        AssetDatabase.SaveAssets();
        ShowNotification(new GUIContent(count > 0 ? count + " katman değişti" : "Paket klasörlerinde dosya yok"));
    }

    private static string FolderOf(string id, SoundLayer layer)
    {
        return PackFolder + "/" + id.Replace('.', '/') + "/" + string.Join("_", layer.Name.Split(Path.GetInvalidFileNameChars()));
    }

    #endregion
}
