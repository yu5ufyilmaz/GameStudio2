using System.Collections.Generic;
using UnityEngine;

namespace DotGalacticos.Sound
{
    // Adım ve mermi seslerinin ayrıldığı yüzeyler. SoundSurface numarayı saklar, sıra değişmesin.
    public enum SurfaceKind
    {
        Concrete,
        Wood,
        Metal,
        Dirt,
        Carpet,
        Tile,
        Glass,
        Soft,
    }

    // Vurulan ya da basılan şeyin neyden yapıldığını bulur: önce SoundSurface bileşeni, sonra arazi,
    // sonra malzemenin adı.
    public static class Surfaces
    {
        // Kısa kelimeler başka kelimelerin içinde geçmesin diye önce özel olanlar
        private static readonly (string Word, SurfaceKind Kind)[] Words =
        {
            ("glass", SurfaceKind.Glass),
            ("window", SurfaceKind.Glass),
            ("mirror", SurfaceKind.Glass),
            ("carpet", SurfaceKind.Carpet),
            ("hali", SurfaceKind.Carpet),
            ("rug", SurfaceKind.Carpet),
            ("fabric", SurfaceKind.Soft),
            ("sofa", SurfaceKind.Soft),
            ("koltuk", SurfaceKind.Soft),
            ("mattress", SurfaceKind.Soft),
            ("tile", SurfaceKind.Tile),
            ("fayans", SurfaceKind.Tile),
            ("marble", SurfaceKind.Tile),
            ("porcelain", SurfaceKind.Tile),
            ("ceramic", SurfaceKind.Tile),
            ("wood", SurfaceKind.Wood),
            ("ahsap", SurfaceKind.Wood),
            ("plank", SurfaceKind.Wood),
            ("parquet", SurfaceKind.Wood),
            ("door", SurfaceKind.Wood),
            ("metal", SurfaceKind.Metal),
            ("steel", SurfaceKind.Metal),
            ("iron", SurfaceKind.Metal),
            ("grass", SurfaceKind.Dirt),
            ("dirt", SurfaceKind.Dirt),
            ("ground", SurfaceKind.Dirt),
            ("soil", SurfaceKind.Dirt),
            ("terrain", SurfaceKind.Dirt),
            // Küçük Ev ve test sahnesinin düz renkli malzemeleri
            ("ev siper", SurfaceKind.Wood),
            ("ev etkilesim", SurfaceKind.Metal),
            ("ev cikis", SurfaceKind.Wood),
            ("arena cover", SurfaceKind.Wood),
        };

        // Küçük Ev: bodrumun zemini beton, üst katlar ahşap
        private const string HouseFloor = "ev zemin";
        private const float HouseGroundHeight = 2.5f;

        private static readonly Dictionary<Collider, SurfaceKind> Known = new Dictionary<Collider, SurfaceKind>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Known.Clear();
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= Forget;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded += Forget;
        }

        private static void Forget(UnityEngine.SceneManagement.Scene scene)
        {
            Known.Clear();
        }

        public static SurfaceKind Of(RaycastHit hit)
        {
            Collider collider = hit.collider;
            if (collider == null)
                return SurfaceKind.Concrete;
            if (!Known.TryGetValue(collider, out SurfaceKind kind))
                Known[collider] = kind = Study(collider, hit.point.y);
            return kind;
        }

        // Ayağın altı
        public static SurfaceKind Under(Vector3 feet)
        {
            return Physics.Raycast(
                feet + Vector3.up * 0.4f, Vector3.down, out RaycastHit hit, 1.2f, GameAudio.WorldMask, QueryTriggerInteraction.Ignore)
                ? Of(hit)
                : SurfaceKind.Concrete;
        }

        // Yankıya ne kadar geri verir (0-1)
        public static float Hardness(SurfaceKind kind)
        {
            switch (kind)
            {
                case SurfaceKind.Carpet:
                case SurfaceKind.Soft:
                    return 0.1f;
                case SurfaceKind.Dirt:
                    return 0.25f;
                case SurfaceKind.Wood:
                    return 0.5f;
                case SurfaceKind.Tile:
                case SurfaceKind.Glass:
                    return 1f;
                default:
                    return 0.85f;
            }
        }

        private static SurfaceKind Study(Collider collider, float height)
        {
            SoundSurface marked = collider.GetComponentInParent<SoundSurface>();
            if (marked != null)
                return marked.Kind;
            if (collider is TerrainCollider)
                return SurfaceKind.Dirt;
            if (collider.GetComponentInParent<DoorController>() != null)
                return SurfaceKind.Wood;
            Renderer renderer = collider.GetComponent<Renderer>();
            if (renderer == null)
                renderer = collider.GetComponentInChildren<Renderer>();
            Material material = renderer != null ? renderer.sharedMaterial : null;
            return material != null ? Read(material.name, height) : SurfaceKind.Concrete;
        }

        public static SurfaceKind Read(string material, float height)
        {
            string name = material.ToLowerInvariant();
            if (name.StartsWith(HouseFloor))
                return height > HouseGroundHeight ? SurfaceKind.Wood : SurfaceKind.Concrete;
            foreach ((string word, SurfaceKind kind) in Words)
                if (name.Contains(word))
                    return kind;
            return SurfaceKind.Concrete;
        }
    }
}
