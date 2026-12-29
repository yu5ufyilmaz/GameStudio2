using System;
using UnityEngine;

// A few actual boot vertices, expressed in the influencing bones' bind space.
// They track the visible sole without reading or baking a mesh at runtime.
[CreateAssetMenu(menuName = "Gelibolu/Character/Foot Sole Profile")]
public sealed class FootSoleProfile : ScriptableObject
{
    public Avatar avatar;
    public Quaternion leftBoneToGoal = Quaternion.identity;
    public Quaternion rightBoneToGoal = Quaternion.identity;
    [Serializable] public sealed class Influence
    {
        public string bonePath;
        public Vector3 localPosition;
        public float weight;
    }
    [Serializable] public sealed class Point { public Influence[] influences; }
    public Point[] left = Array.Empty<Point>();
    public Point[] right = Array.Empty<Point>();
}
