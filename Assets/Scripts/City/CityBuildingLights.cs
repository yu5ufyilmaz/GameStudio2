using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

// Turns the lights of a boss building on only while the player is close to it. The shadow atlas
// is too small for the lights of all buildings together; in the main map StreamingManager does this.
public class CityBuildingLights : MonoBehaviour
{
    [Tooltip("The lights are on when the player is this close to the building (metres).")]
    [SerializeField]
    float LightDistance = 6.0f;

    // Extra distance before the lights go off again, so walking along the border does not flicker.
    const float OffMargin = 5.0f;

    readonly List<Light> Lights = new();
    Bounds Area;
    Transform Player;

    // Every light before this index is on.
    int LitCount;
    bool WantLights;

    void Awake()
    {
        foreach (var ChildLight in GetComponentsInChildren<Light>())
        {
            if (!ChildLight.enabled)
                continue;

            Lights.Add(ChildLight);
            SetLight(ChildLight, false);
        }

        Area = new Bounds(transform.position, Vector3.zero);
        foreach (var ChildRenderer in GetComponentsInChildren<Renderer>())
            Area.Encapsulate(ChildRenderer.bounds);
    }

    void Start()
    {
        GameObject PlayerObject = GameObject.FindGameObjectWithTag("Player");
        if (PlayerObject != null)
            Player = PlayerObject.transform;
    }

    void Update()
    {
        if (Player == null)
            return;

        Vector3 Position = Player.position;
        Position.y = Area.center.y;
        float Distance = Mathf.Sqrt(Area.SqrDistance(Position));
        WantLights = Distance <= (WantLights ? LightDistance + OffMargin : LightDistance);

        // One light per frame, so that approaching a building does not cause a hitch.
        if (WantLights && LitCount < Lights.Count)
            SetLight(Lights[LitCount++], true);
        else if (!WantLights && LitCount > 0)
            SetLight(Lights[--LitCount], false);
    }

    static void SetLight(Light InLight, bool InEnabled)
    {
        if (InLight == null)
            return;

        InLight.enabled = InEnabled;
        if (InLight.TryGetComponent(out HDAdditionalLightData LightData))
            LightData.enabled = InEnabled;
    }
}
