using System.Collections;
using System.Collections.Generic;
using Eflatun.SceneReference;
using UnityEngine;
using UnityEngine.SceneManagement;

// Loads the whole map behind the loading screen, then only shows and hides the buildings around
// the player. Nothing is loaded or unloaded while playing, so entering a building does not stall.
public class StreamingManager : MonoBehaviour
{
    // Menu to main scene is the first part of the loading bar, the rest is filled here.
    public const float MainSceneProgress = 0.2f;
    const float ScenesProgress = 0.9f;

    // Frames each building is drawn once behind the loading screen.
    const int WarmupFrames = 3;

    [SerializeField]
    List<SceneReference> AlwaysLoadedScenes;

    [Tooltip("A building is drawn when the player is this close to its volume (metres).")]
    [SerializeField]
    float ShowDistance = 30.0f;

    [Tooltip("The lights of a building are on when the player is this close to its volume (metres).")]
    [SerializeField]
    float LightDistance = 3.0f;

    [Tooltip("How many objects of a building may be switched on or off per frame.")]
    [SerializeField]
    int RenderersPerFrame = 8;

    public static StreamingManager Instance { get; private set; } = null;

    // True once the whole map is loaded and the loading screen is gone.
    public bool IsInitialLoadDone { get; private set; } = false;

    readonly List<StreamingPOVSource> POVSources = new();
    readonly List<StreamingVolume> Volumes = new();
    readonly List<StreamedBuilding> Buildings = new();

    void Awake()
    {
        if (Instance != null)
        {
            Debug.LogError($"Found duplicate StreamingManager on {gameObject.name}");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Already visible when coming from the menu; needed when the scene is played directly.
        LoadingScreen.Show();
        LoadingScreen.SetProgress(MainSceneProgress);
    }

    void OnDestroy()
    {
        if (Instance != this)
            return;

        Instance = null;

        if (!IsInitialLoadDone)
            FinishLoading();
    }

    IEnumerator Start()
    {
        // Volumes register in their own Start, and PauseGame resets the time scale in its Start.
        yield return null;

        // Enemies, timers and physics wait until the player can act.
        Time.timeScale = 0f;
        Application.backgroundLoadingPriority = ThreadPriority.High;

        // Which volume each scene belongs to; null for the always loaded ones.
        var ScenesToLoad = new List<KeyValuePair<string, StreamingVolume>>();
        foreach (var SceneRef in AlwaysLoadedScenes)
        {
            if (SceneRef.State == SceneReferenceState.Regular)
                ScenesToLoad.Add(new(SceneRef.Path, null));
        }
        foreach (var Volume in Volumes)
        {
            foreach (var ScenePath in Volume.ScenePaths)
                ScenesToLoad.Add(new(ScenePath, Volume));
        }

        for (int i = 0; i < ScenesToLoad.Count; i++)
        {
            string ScenePath = ScenesToLoad[i].Key;
            yield return LoadScene(ScenePath, i, ScenesToLoad.Count);

            Scene Loaded = SceneManager.GetSceneByPath(ScenePath);
            if (ScenesToLoad[i].Value != null && Loaded.isLoaded)
            {
                var Building = new StreamedBuilding(ScenesToLoad[i].Value, Loaded);
                Building.Step(int.MaxValue, int.MaxValue);
                Buildings.Add(Building);
            }
        }

        yield return DrawEverythingOnce();

        UpdateBuildings(int.MaxValue, int.MaxValue);
        FinishLoading();
        IsInitialLoadDone = true;
    }

    void FinishLoading()
    {
        Application.backgroundLoadingPriority = ThreadPriority.BelowNormal;
        Time.timeScale = 1f;
        LoadingScreen.Hide();
    }

    void Update()
    {
        if (IsInitialLoadDone)
            UpdateBuildings(RenderersPerFrame, 1);
    }

    void UpdateBuildings(int MaxRenderers, int MaxLights)
    {
        foreach (var Building in Buildings)
        {
            Building.SetPlayerDistance(
                DistanceToPlayer(Building.Volume),
                ShowDistance,
                LightDistance
            );
            Building.Step(MaxRenderers, MaxLights);
        }
    }

    IEnumerator LoadScene(string ScenePath, int Index, int Count)
    {
        // Already open, for example when several scenes are open in the editor.
        if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
            yield break;

        AsyncOperation Operation = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
        if (Operation == null)
        {
            Debug.LogError($"Could not load scene {ScenePath}. Is it in the build settings?");
            yield break;
        }

        while (!Operation.isDone)
        {
            LoadingScreen.SetProgress(
                Mathf.Lerp(
                    MainSceneProgress,
                    ScenesProgress,
                    (Index + Operation.progress) / Count
                )
            );
            yield return null;
        }
    }

    // Shaders are compiled and textures sent to the graphics card the first time an object is
    // drawn. Draw every building once from above so that this happens behind the loading screen.
    IEnumerator DrawEverythingOnce()
    {
        var Target = new RenderTexture(256, 256, 24);
        var CameraObject = new GameObject("WarmupCamera");
        var WarmupCamera = CameraObject.AddComponent<Camera>();
        WarmupCamera.targetTexture = Target;
        WarmupCamera.orthographic = true;
        WarmupCamera.nearClipPlane = 0.1f;
        WarmupCamera.farClipPlane = 300.0f;
        CameraObject.transform.rotation = Quaternion.Euler(90, 0, 0);

        for (int i = 0; i < Buildings.Count; i++)
        {
            Bounds Area = Buildings[i].Volume.VolumeBounds;
            WarmupCamera.orthographicSize = Mathf.Max(Area.extents.x, Area.extents.z);
            CameraObject.transform.position = Area.center + Vector3.up * 150.0f;

            Buildings[i].SetWanted(true);
            Buildings[i].Step(int.MaxValue, int.MaxValue);
            for (int Frame = 0; Frame < WarmupFrames; Frame++)
                yield return null;
            Buildings[i].SetWanted(false);
            Buildings[i].Step(int.MaxValue, int.MaxValue);

            LoadingScreen.SetProgress(
                Mathf.Lerp(ScenesProgress, 1.0f, (i + 1.0f) / Buildings.Count)
            );
        }

        WarmupCamera.targetTexture = null;
        Destroy(CameraObject);
        Target.Release();
        Destroy(Target);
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
