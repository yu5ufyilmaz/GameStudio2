using System.Collections.Generic;
using Eflatun.SceneReference;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class StreamingVolume : MonoBehaviour
{
    [SerializeField]
    List<SceneReference> RequiredScenes;

    public List<string> ScenePaths { get; } = new();

    public Bounds VolumeBounds { get; private set; }

    void Start()
    {
        VolumeBounds = GetComponent<BoxCollider>().bounds;

        foreach (var SceneRef in RequiredScenes)
        {
            if (SceneRef.State == SceneReferenceState.Regular)
                ScenePaths.Add(SceneRef.Path);
        }

        StreamingManager.RegisterVolume(this);
    }

    void OnDestroy()
    {
        StreamingManager.DeregisterVolume(this);
    }

    // Distance on the ground plane, 0 inside. Height is ignored so that stairs, jumps and
    // terrain below 0 do not count as leaving the building.
    public float HorizontalDistance(Vector3 InPosition)
    {
        InPosition.y = VolumeBounds.center.y;
        return Mathf.Sqrt(VolumeBounds.SqrDistance(InPosition));
    }
}
