using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

// The renderers and lights of one loaded building scene. The building stays in memory all the time;
// only its drawing is switched on and off, a few objects per frame.
public class StreamedBuilding
{
    public readonly StreamingVolume Volume;

    readonly List<Renderer> Renderers = new();
    readonly List<Light> Lights = new();

    // Everything before these indices is currently switched on.
    int ShownRenderers;
    int ShownLights;

    bool WantRenderers;
    bool WantLights;

    public StreamedBuilding(StreamingVolume InVolume, Scene BuildingScene)
    {
        Volume = InVolume;

        foreach (var Root in BuildingScene.GetRootGameObjects())
        {
            Renderers.AddRange(Root.GetComponentsInChildren<Renderer>());
            foreach (var SceneLight in Root.GetComponentsInChildren<Light>())
            {
                if (SceneLight.enabled)
                    Lights.Add(SceneLight);
            }
        }

        ShownRenderers = Renderers.Count;
        ShownLights = Lights.Count;
    }

    // The Show distances are smaller than the Hide ones, so walking along a border does not
    // switch the building on and off.
    public void SetPlayerDistance(float Distance, float ShowDistance, float LightDistance)
    {
        WantRenderers = Distance <= (WantRenderers ? ShowDistance + 10.0f : ShowDistance);
        WantLights = Distance <= (WantLights ? LightDistance + 5.0f : LightDistance);
    }

    public void SetWanted(bool InWanted)
    {
        WantRenderers = InWanted;
        WantLights = InWanted;
    }

    // Moves towards the wanted state by at most the given number of objects.
    public void Step(int MaxRenderers, int MaxLights)
    {
        for (; MaxRenderers > 0 && WantRenderers && ShownRenderers < Renderers.Count; MaxRenderers--)
            SetRenderer(Renderers[ShownRenderers++], true);
        for (; MaxRenderers > 0 && !WantRenderers && ShownRenderers > 0; MaxRenderers--)
            SetRenderer(Renderers[--ShownRenderers], false);

        for (; MaxLights > 0 && WantLights && ShownLights < Lights.Count; MaxLights--)
            SetLight(Lights[ShownLights++], true);
        for (; MaxLights > 0 && !WantLights && ShownLights > 0; MaxLights--)
            SetLight(Lights[--ShownLights], false);
    }

    static void SetRenderer(Renderer InRenderer, bool InVisible)
    {
        // Enemies can be destroyed while the building stays loaded.
        if (InRenderer != null)
            InRenderer.forceRenderingOff = !InVisible;
    }

    static void SetLight(Light InLight, bool InEnabled)
    {
        if (InLight == null)
            return;

        InLight.enabled = InEnabled;

        // Disabling the HDRP part gives its place in the cached shadow atlas back. The atlas is
        // too small for the lights of all buildings together.
        if (InLight.TryGetComponent(out HDAdditionalLightData LightData))
            LightData.enabled = InEnabled;
    }
}
