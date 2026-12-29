using System.Collections;
using System.Collections.Generic;
using Eflatun.SceneReference;
using UnityEngine;
using UnityEngine.SceneManagement;

// Keeps the always-loaded scenes in memory and streams the building scenes around the player.
// Only one scene is loaded or unloaded at a time, so the cost of a transition is spread out.
public class StreamingManager : MonoBehaviour
{
    [SerializeField]
    List<SceneReference> AlwaysLoadedScenes;

    [Tooltip("A building starts loading when the player is this close to its volume (metres).")]
    [SerializeField]
    float PreloadDistance = 15.0f;

    [Tooltip("A loaded building is kept while the player is within this distance (metres).")]
    [SerializeField]
    float KeepDistance = 25.0f;

    [Tooltip("Seconds the player must stay outside KeepDistance before the building unloads.")]
    [SerializeField]
    float UnloadGraceTime = 15.0f;

    public static StreamingManager Instance { get; private set; } = null;

    // True once the ground and everything around the start position has been loaded.
    public bool IsInitialLoadDone { get; private set; } = false;

    readonly List<StreamingPOVSource> POVSources = new();
    readonly List<StreamingVolume> Volumes = new();

    // Loaded building scenes, with the last time each one was needed.
    readonly Dictionary<string, float> LoadedScenes = new();

    // Scenes Unity could not start loading; not retried every frame.
    readonly HashSet<string> FailedScenes = new();

    // Shadow lights of a freshly loaded building, switched on one per frame.
    readonly List<Light> PendingLights = new();
    string StreamingInScene;

    void Awake()
    {
        if (Instance != null)
        {
            Debug.LogError($"Found duplicate StreamingManager on {gameObject.name}");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (Instance != this)
            return;

        Instance = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Application.backgroundLoadingPriority = ThreadPriority.BelowNormal;
    }

    IEnumerator Start()
    {
        // The player is held in place during this phase, so load as fast as possible.
        Application.backgroundLoadingPriority = ThreadPriority.High;

        foreach (var SceneRef in AlwaysLoadedScenes)
        {
            if (SceneRef.State == SceneReferenceState.Regular)
                yield return LoadScene(SceneRef.Path);
        }

        // Volumes and POV sources register in their own Start; make sure all of them have run.
        yield return null;

        string ScenePath;
        while ((ScenePath = FindSceneToLoad()) != null)
            yield return LoadBuilding(ScenePath);

        IsInitialLoadDone = true;

        // From here on the player is moving: keep the main thread share of loading small.
        Application.backgroundLoadingPriority = ThreadPriority.Low;

        while (true)
        {
            if ((ScenePath = FindSceneToLoad()) != null)
                yield return LoadBuilding(ScenePath);
            else if ((ScenePath = FindSceneToUnload()) != null)
                yield return UnloadBuilding(ScenePath);
            else
                yield return null;
        }
    }

    IEnumerator LoadBuilding(string ScenePath)
    {
        yield return LoadScene(ScenePath);

        if (!FailedScenes.Contains(ScenePath))
            LoadedScenes[ScenePath] = Time.time;
    }

    IEnumerator LoadScene(string ScenePath)
    {
        // Already open, for example when several scenes are open in the editor.
        if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
            yield break;

        StreamingInScene = ScenePath;
        AsyncOperation Operation = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
        if (Operation == null)
        {
            Debug.LogError($"Could not load scene {ScenePath}. Is it in the build settings?");
            FailedScenes.Add(ScenePath);
            yield break;
        }

        yield return Operation;

        foreach (var PendingLight in PendingLights)
        {
            if (PendingLight != null)
                PendingLight.enabled = true;
            yield return null;
        }
        PendingLights.Clear();
    }

    IEnumerator UnloadBuilding(string ScenePath)
    {
        LoadedScenes.Remove(ScenePath);

        // Resources.UnloadUnusedAssets is left out on purpose: it stalls the main thread and
        // the assets have to be read again when the player returns. Unity runs it by itself
        // when the main scene changes.
        yield return SceneManager.UnloadSceneAsync(
            ScenePath,
            UnloadSceneOptions.UnloadAllEmbeddedSceneObjects
        );
    }

    // Runs before the first frame of the new scene is drawn. Lights that render their shadow map
    // when they appear would otherwise all do so in that one frame.
    void OnSceneLoaded(Scene LoadedScene, LoadSceneMode Mode)
    {
        if (!IsInitialLoadDone || LoadedScene.path != StreamingInScene)
            return;

        foreach (var Root in LoadedScene.GetRootGameObjects())
        {
            foreach (var SceneLight in Root.GetComponentsInChildren<Light>())
            {
                if (!SceneLight.enabled || SceneLight.shadows == LightShadows.None)
                    continue;

                SceneLight.enabled = false;
                PendingLights.Add(SceneLight);
            }
        }
    }

    // Closest building within PreloadDistance that is not loaded yet, or null.
    string FindSceneToLoad()
    {
        string ClosestScene = null;
        float ClosestDistance = PreloadDistance;

        foreach (var Volume in Volumes)
        {
            float Distance = DistanceToPlayer(Volume);
            if (Distance > ClosestDistance)
                continue;

            foreach (var ScenePath in Volume.ScenePaths)
            {
                if (LoadedScenes.ContainsKey(ScenePath) || FailedScenes.Contains(ScenePath))
                    continue;

                ClosestScene = ScenePath;
                ClosestDistance = Distance;
            }
        }

        return ClosestScene;
    }

    // A building that has been out of range for UnloadGraceTime, or null.
    string FindSceneToUnload()
    {
        foreach (var Volume in Volumes)
        {
            if (DistanceToPlayer(Volume) > KeepDistance)
                continue;

            foreach (var ScenePath in Volume.ScenePaths)
            {
                if (LoadedScenes.ContainsKey(ScenePath))
                    LoadedScenes[ScenePath] = Time.time;
            }
        }

        foreach (var Entry in LoadedScenes)
        {
            if (Time.time - Entry.Value > UnloadGraceTime)
                return Entry.Key;
        }

        return null;
    }

    float DistanceToPlayer(StreamingVolume Volume)
    {
        float Closest = float.PositiveInfinity;
        foreach (var POVSource in POVSources)
            Closest = Mathf.Min(Closest, Volume.HorizontalDistance(POVSource.Position));
        return Closest;
    }

    public static void RegisterVolume(StreamingVolume InVolume)
    {
        if (Instance != null && !Instance.Volumes.Contains(InVolume))
            Instance.Volumes.Add(InVolume);
    }

    public static void DeregisterVolume(StreamingVolume InVolume)
    {
        if (Instance != null)
            Instance.Volumes.Remove(InVolume);
    }

    public static void RegisterPOV(StreamingPOVSource InSource)
    {
        if (Instance != null && !Instance.POVSources.Contains(InSource))
            Instance.POVSources.Add(InSource);
    }

    public static void DeregisterPOV(StreamingPOVSource InSource)
    {
        if (Instance != null)
            Instance.POVSources.Remove(InSource);
    }
}
