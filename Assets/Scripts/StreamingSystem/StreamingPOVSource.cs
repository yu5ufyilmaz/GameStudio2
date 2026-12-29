using UnityEngine;

public class StreamingPOVSource : MonoBehaviour
{
    public Vector3 Position => transform.position;

    void Start()
    {
        StreamingManager.RegisterPOV(this);
    }

    void OnDestroy()
    {
        StreamingManager.DeregisterPOV(this);
    }
}
