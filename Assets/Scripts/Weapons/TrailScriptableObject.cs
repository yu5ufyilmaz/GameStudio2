using UnityEngine;

namespace DotGalacticos.Guns
{
    [CreateAssetMenu(
        fileName = "Trail Config",
        menuName = "Guns/Gun Trail Configuration",
        order = 4
    )]
    public class TrailScriptableObject : ScriptableObject, System.ICloneable
    {
        public Material Material;

        [Tooltip("Işık çizgisinin kalınlığı (metre)")]
        public float Width = 0.012f;

        [Tooltip("Işık çizgisinin boyu (metre)")]
        public float Length = 4f;

        [Tooltip("Hiçbir şeye çarpmayan mermi bu mesafede kaybolur (metre)")]
        public float MissDistance = 150f;

        [Tooltip("Merminin hızı (metre / saniye); hasar da mermi varınca işler")]
        public float SimulationSpeed = 300f;

        public object Clone()
        {
            TrailScriptableObject config = CreateInstance<TrailScriptableObject>();
            Utilities.CopyValues(this, config);
            return config;
        }
    }
}
