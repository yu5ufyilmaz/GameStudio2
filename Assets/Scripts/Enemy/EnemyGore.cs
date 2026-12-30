using System.Collections.Generic;
using Gelibolu.Combat;
using UnityEngine;
using UnityEngine.Rendering;

// Vurulan yerdeki kurşun yaraları ve kopan uzuvlar. Hesap modelin T-pozunda yapılır, bu yüzden yara deriye
// yapışık kalır, düşman nasıl hareket ederse etsin onunla birlikte bükülür. Modelin import ayarında
// Read/Write açık olmalı; kapalıysa bu bileşen sessizce hiçbir şey yapmaz.
[DisallowMultipleComponent]
public class EnemyGore : MonoBehaviour
{
    private const int MaxWounds = 36;
    private const float SoakTime = 4f;
    private const float SoakStep = 0.1f;
    // Pompalının dokuz saçması aynı karede gelir; hepsi ayrı yara açmasın
    private const int MaxWoundsPerFrame = 4;
    private const int MaxPieces = 14;
    private const int DetailIndices = 90000;

    // Modelin noktaları ve üçgenleri. Aynı modeli kullanan düşmanlar paylaşır; Unity'den yalnız bir kez okunur.
    private class Shape
    {
        public Matrix4x4[] BindPoses;
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Vector4[] Tangents;
        public Vector2[] Uvs;
        public BoneWeight[] Weights;
        public int[][] Parts;

        // Her kemiğe bağlı üçgenlerin köşeleri. Yara ararken bütün model değil, vurulan yerin çevresi taranır.
        private int[][] byBone;

        public int[] TrianglesOf(int bone)
        {
            if (byBone == null)
                Sort();
            return byBone[bone];
        }

        public void Sort()
        {
            var counts = new int[BindPoses.Length];
            foreach (int[] part in Parts)
                for (int i = 0; i < part.Length; i += 3)
                    counts[Weights[part[i]].boneIndex0] += 3;
            var sorted = new int[counts.Length][];
            for (int i = 0; i < counts.Length; i++)
                sorted[i] = new int[counts[i]];
            System.Array.Clear(counts, 0, counts.Length);
            foreach (int[] part in Parts)
                for (int i = 0; i < part.Length; i += 3)
                {
                    int bone = Weights[part[i]].boneIndex0;
                    int next = counts[bone];
                    sorted[bone][next] = part[i];
                    sorted[bone][next + 1] = part[i + 1];
                    sorted[bone][next + 2] = part[i + 2];
                    counts[bone] = next + 3;
                }
            byBone = sorted;
        }
    }

    // Modelin bir parçası (gövde, ceket, saç...) ve üstündeki yaralar
    private class Skin
    {
        public SkinnedMeshRenderer Renderer;
        public Transform[] Bones;
        public Shape Shape;
        public Mesh WoundMesh;
        public Mesh CutMesh; // Uzvu kopunca gövdenin kendi kopyası
        public bool IsCloth; // Altında deri olmayan kumaş: yırtılır, etle kapanmaz
        public bool IsChanged; // Yara eklendi, kare sonunda bir kez çizilecek
        public readonly List<Wound> Wounds = new List<Wound>();
    }

    private class Wound
    {
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Vector4[] Tangents;
        public Vector2[] Uvs;
        public BoneWeight[] Weights;
        public int[] Triangles;
        public int Bone;
        public MarkKind Kind;
        public float Born;
    }

    // Yara örtüsünün katmanları; sırası malzemelerin sırasıdır
    private enum MarkKind
    {
        Soak,
        Bruise,
        Cut,
        Nose,
        Hole,
    }

    private const int MarkKinds = 5;

    private struct Point
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector4 Tangent;
        public Vector2 Uv;
        public BoneWeight Weight;

        public static Point Lerp(Point a, Point b, float t)
        {
            return new Point
            {
                Position = Vector3.Lerp(a.Position, b.Position, t),
                Normal = Vector3.Lerp(a.Normal, b.Normal, t).normalized,
                Tangent = t < 0.5f ? a.Tangent : b.Tangent,
                Uv = Vector2.Lerp(a.Uv, b.Uv, t),
                Weight = t < 0.5f ? a.Weight : b.Weight,
            };
        }
    }

    private static readonly Dictionary<Mesh, Shape> shapes = new Dictionary<Mesh, Shape>();
    private static readonly Queue<GameObject> pieces = new Queue<GameObject>();

    private readonly List<Skin> skins = new List<Skin>();
    private readonly HashSet<HumanBodyBones> severed = new HashSet<HumanBodyBones>();
    // Kesilen kemiklerin önü (kaval kemiği, soluk borusu bu yanda); düşman ayaktayken ölçülür
    private readonly Dictionary<HumanBodyBones, Vector3> fronts = new Dictionary<HumanBodyBones, Vector3>();
    private static readonly HumanBodyBones[] cutBones =
    {
        HumanBodyBones.Neck,
        HumanBodyBones.LeftUpperArm,
        HumanBodyBones.RightUpperArm,
        HumanBodyBones.LeftLowerArm,
        HumanBodyBones.RightLowerArm,
        HumanBodyBones.LeftUpperLeg,
        HumanBodyBones.RightUpperLeg,
        HumanBodyBones.LeftLowerLeg,
        HumanBodyBones.RightLowerLeg,
    };
    private readonly List<Mesh> stumps = new List<Mesh>();
    private Animator animator;
    private CombatEffectsSettings settings;
    private Material[] woundMaterials;
    private int layerCount;
    private bool hasFaceMarks;
    private float faceDamage;
    private int faceCuts;
    private bool isNoseBroken;
    private bool isSoaking;
    private float nextSoak;
    private int woundFrame;
    private int woundsThisFrame;

    public void Initialize(Animator owner)
    {
        animator = owner;
        settings = CombatEffects.Settings;
        if (settings.BulletWound == null || settings.BloodSoak == null || settings.BloodAmount <= 0f)
            return;
        hasFaceMarks = settings.FaceBruise != null && settings.FaceCut != null && settings.FaceNose != null;
        woundMaterials = hasFaceMarks
            ? new[] { settings.BloodSoak, settings.FaceBruise, settings.FaceCut, settings.FaceNose, settings.BulletWound }
            : new[] { settings.BloodSoak, settings.BloodSoak, settings.BloodSoak, settings.BloodSoak, settings.BulletWound };
        SeveredStump.Preload();
        foreach (HumanBodyBones bone in cutBones)
        {
            Transform t = animator.GetBoneTransform(bone);
            if (t != null)
                fronts[bone] = t.InverseTransformDirection(transform.forward);
        }
        foreach (SkinnedMeshRenderer skinned in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh mesh = skinned.sharedMesh;
            if (mesh == null || !mesh.isReadable || skinned.bones.Length == 0)
                continue;
            Shape shape = Read(mesh);
            if (shape.Weights.Length == shape.Vertices.Length && shape.Normals.Length == shape.Vertices.Length)
                skins.Add(new Skin { Renderer = skinned, Bones = skinned.bones, Shape = shape, IsCloth = IsCloth(skinned.name) });
        }
    }

    private static readonly string[] clothNames = { "shirt", "pant", "shoe", "coat", "jacket", "belt", "button", "palto" };

    private static bool IsCloth(string partName)
    {
        partName = partName.ToLowerInvariant();
        return System.Array.Exists(clothNames, partName.Contains);
    }

    // Adam'ın düğmeleri gibi: küçücük ama bütün gövdeden çok üçgeni var
    public static bool IsDetail(Mesh mesh)
    {
        long indices = 0;
        for (int i = 0; i < mesh.subMeshCount; i++)
            indices += mesh.GetIndexCount(i);
        return indices > DetailIndices;
    }

    private static Shape Read(Mesh mesh)
    {
        if (shapes.TryGetValue(mesh, out Shape shape))
            return shape;
        shape = new Shape
        {
            BindPoses = mesh.bindposes,
            Vertices = mesh.vertices,
            Normals = mesh.normals,
            Tangents = mesh.tangents,
            Uvs = mesh.uv,
            Weights = mesh.boneWeights,
            Parts = new int[mesh.subMeshCount][],
        };
        if (shape.Tangents.Length != shape.Vertices.Length)
        {
            shape.Tangents = new Vector4[shape.Vertices.Length];
            for (int i = 0; i < shape.Tangents.Length; i++)
                shape.Tangents[i] = new Vector4(1f, 0f, 0f, 1f);
        }
        if (shape.Uvs.Length != shape.Vertices.Length)
            shape.Uvs = new Vector2[shape.Vertices.Length];
        for (int i = 0; i < shape.Parts.Length; i++)
            shape.Parts[i] = mesh.GetTriangles(i);
        shape.Sort();
        shapes.Add(mesh, shape);
        return shape;
    }

    private void OnDestroy()
    {
        foreach (Mesh stump in stumps)
            Destroy(stump);
        foreach (Skin skin in skins)
        {
            if (skin.WoundMesh != null)
                Destroy(skin.WoundMesh);
            if (skin.CutMesh != null)
                Destroy(skin.CutMesh);
        }
    }

    #region Kurşun yarası

    // bone: vurulan kemik; size: 1 tabanca, tüfekte daha büyük, saçmada daha küçük
    public void AddWound(Transform bone, Vector3 point, Vector3 direction, float size, bool goesThrough)
    {
        if (woundFrame != Time.frameCount)
            woundsThisFrame = 0;
        woundFrame = Time.frameCount;
        if (++woundsThisFrame > MaxWoundsPerFrame)
            return;
        Mark(bone, point, direction, size, true);
        // Çıkış yarası girişten büyüktür
        if (goesThrough)
            Mark(bone, point + direction.normalized * 0.12f, -direction, size * 1.35f, true);
    }

    // Yüze inen yumruğun izi: önce kızarır ve morarır, dayak birikince deri yarılır, burun kanar.
    // way: yumruğun yönü, up: yüzün üstü. Kemiğin şu anki yerine göre verilir.
    public void HitFace(Transform headBone, Vector3 point, Vector3 way, Vector3 up, Vector3 facing, float weight)
    {
        if (!hasFaceMarks || headBone == null || severed.Contains(HumanBodyBones.Neck))
            return;
        faceDamage += weight;
        Vector3 center = headBone.position + up * FaceHeight;
        // Yumruk kafayı sıyırsa bile iz yüzün üstünde kalsın
        Vector3 inward = (way.normalized + (center - point).normalized).normalized;
        // Hep aynı yere inerse tek leke büyür; elmacık, çene ve kaş arasında dağılır
        point += up * Random.Range(-0.075f, 0.005f) + Vector3.Cross(up, facing) * Random.Range(-0.032f, 0.032f);
        Transform bone = headBone;
        Stamp(bone, point, inward, up, Random.Range(0.034f, 0.044f) * Mathf.Clamp(0.75f + 0.3f * weight, 0.9f, 1.35f), MarkKind.Bruise);
        bool splits = weight > 1.2f ? Random.value < 0.75f : faceDamage > 2.4f && Random.value < 0.45f;
        if (splits && faceCuts < MaxFaceCuts)
        {
            faceCuts++;
            Stamp(bone, point, inward, up, Random.Range(0.03f, 0.04f), MarkKind.Cut);
        }
        if (isNoseBroken || faceDamage < 1.5f)
            return;
        isNoseBroken = true;
        Stamp(bone, center - up * NoseDrop + facing * 0.2f, -facing, up, 0.036f, MarkKind.Nose);
    }

    private const int MaxFaceCuts = 4;

    // Kafa kemiğinden yüzün ortasına ve oradan burun altına (metre)
    private const float FaceHeight = 0.07f;
    private const float NoseDrop = 0.086f;

    private void Stamp(Transform bone, Vector3 point, Vector3 direction, Vector3 up, float radius, MarkKind kind)
    {
        if (!FindSurface(bone, point, direction, out Surface at))
            return;
        // Kan yerçekimiyle iner; resmin üstü yüzün üstüne bakar
        Vector3? above = null;
        if (kind != MarkKind.Bruise)
            above = at.ToMesh.MultiplyVector(up).normalized;
        // Yarığın resmi üst kenara yakındır: yama aşağı kayar ki yarık tam vurulan yere gelsin
        Vector3 spot = at.Spot;
        if (above.HasValue)
            spot -= Vector3.ProjectOnPlane(above.Value, at.Normal).normalized * (radius * at.Unit * 0.66f);
        AddPatch(at.Skin, at.Near, at.Bone, spot, at.Normal, radius * at.Unit, NextLift(kind) * at.Unit, kind, above);
        Finish(at.Skin);
    }

    private float NextLift(MarkKind kind)
    {
        layerCount = (layerCount + 1) % 8;
        float lift = 0.0012f + layerCount * 0.00025f;
        // Kan çürüğün üstünden akar
        return kind == MarkKind.Bruise ? lift * 0.4f : lift;
    }

    private struct Surface
    {
        public Skin Skin;
        public List<int> Near;
        public int Bone;
        public Vector3 Spot;
        public Vector3 Normal;
        public Matrix4x4 ToMesh;
        public float Unit; // Bir metrenin model uzayındaki boyu
    }

    private bool FindSurface(Transform bone, Vector3 point, Vector3 direction, out Surface at)
    {
        // En dıştaki parça yaralanır: ceketin altındaki gömlek değil
        at = default;
        float nearest = float.PositiveInfinity;
        foreach (Skin skin in skins)
        {
            int index = FindBone(skin, bone);
            // Düğme gibi çok ince işlenmiş süsler yara almaz, yara altındaki kumaşa açılır
            if (index < 0 || IsDetail(skin.Renderer.sharedMesh))
                continue;
            Matrix4x4 toMesh = skin.Shape.BindPoses[index].inverse * skin.Bones[index].worldToLocalMatrix;
            float scale = toMesh.MultiplyVector(Vector3.up).magnitude;
            Vector3 way = toMesh.MultiplyVector(direction).normalized;
            Vector3 origin = toMesh.MultiplyPoint3x4(point) - way * (0.3f * scale);
            List<int> near = Near(skin, bone);
            if (!Raycast(skin.Shape, near, origin, way, 0.75f * scale, out float distance, out Vector3 normal))
                continue;
            if (distance / scale >= nearest)
                continue;
            nearest = distance / scale;
            at = new Surface
            {
                Skin = skin,
                Near = near,
                Bone = index,
                Spot = origin + way * distance,
                Normal = normal,
                ToMesh = toMesh,
                Unit = 1f / skin.Bones[index].TransformVector(skin.Shape.BindPoses[index].MultiplyVector(Vector3.up)).magnitude,
            };
        }
        return at.Skin != null;
    }

    private void Mark(Transform bone, Vector3 point, Vector3 direction, float size, bool hasHole)
    {
        if (!FindSurface(bone, point, direction, out Surface at))
            return;
        float lift = NextLift(MarkKind.Soak) * at.Unit;
        AddPatch(at.Skin, at.Near, at.Bone, at.Spot, at.Normal, Random.Range(0.075f, 0.11f) * size * at.Unit, lift, MarkKind.Soak);
        if (hasHole)
            AddPatch(at.Skin, at.Near, at.Bone, at.Spot, at.Normal, Random.Range(0.02f, 0.026f) * size * at.Unit, lift + 0.0022f * at.Unit, MarkKind.Hole);
        Finish(at.Skin);
    }

    private static void Finish(Skin skin)
    {
        while (skin.Wounds.Count > MaxWounds)
            skin.Wounds.RemoveAt(0);
        skin.IsChanged = true;
    }

    private static int FindBone(Skin skin, Transform bone)
    {
        for (Transform t = bone; t != null; t = t.parent)
        {
            int index = System.Array.IndexOf(skin.Bones, t);
            if (index >= 0)
                return index;
        }
        return -1;
    }

    // Vurulan kemik ve komşuları
    private static List<int> Near(Skin skin, Transform bone)
    {
        var near = new List<int>();
        for (int i = 0; i < skin.Bones.Length; i++)
        {
            Transform t = skin.Bones[i];
            if (
                t != null
                && (
                    t == bone
                    || t.parent == bone
                    || bone.parent == t
                    || t.parent != null && t.parent.parent == bone
                    || bone.parent != null && bone.parent.parent == t
                )
                && skin.Shape.TrianglesOf(i).Length > 0
            )
                near.Add(i);
        }
        return near;
    }

    // T-pozundaki modelde, yalnız verilen kemiklere bağlı yüzeylere bakar
    private static bool Raycast(
        Shape shape,
        List<int> near,
        Vector3 origin,
        Vector3 way,
        float reach,
        out float distance,
        out Vector3 normal
    )
    {
        distance = reach;
        normal = default;
        bool found = false;
        Vector3[] vertices = shape.Vertices;
        foreach (int bone in near)
        {
            int[] triangles = shape.TrianglesOf(bone);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 ab = vertices[triangles[i + 1]] - a;
                Vector3 ac = vertices[triangles[i + 2]] - a;
                Vector3 face = Vector3.Cross(ab, ac);
                float facing = -Vector3.Dot(face, way);
                if (facing <= 0f)
                    continue;
                Vector3 ao = origin - a;
                float t = Vector3.Dot(ao, face) / facing;
                if (t < 0f || t >= distance)
                    continue;
                if (!Inside(ao + way * t, ab, ac, face))
                    continue;
                distance = t;
                normal = face.normalized;
                found = true;
            }
        }
        return found;
    }

    private static bool Inside(Vector3 p, Vector3 ab, Vector3 ac, Vector3 face)
    {
        float area = face.sqrMagnitude;
        float v = Vector3.Dot(Vector3.Cross(p, ac), face) / area;
        float w = Vector3.Dot(Vector3.Cross(ab, p), face) / area;
        return v >= 0f && w >= 0f && v + w <= 1f;
    }

    // Yaranın çevresindeki yüzeyi kopyalar ve lekeyi üstüne düz izdüşümle yerleştirir
    private static void AddPatch(Skin skin, List<int> near, int bone, Vector3 spot, Vector3 facing, float radius, float lift, MarkKind kind, Vector3? above = null)
    {
        Vector3 right = Vector3.Cross(facing, Mathf.Abs(facing.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        // above verilirse resim dik durur, verilmezse her yara başka döner
        if (above.HasValue && Vector3.Cross(above.Value, facing).sqrMagnitude > 0.01f)
            right = Vector3.Cross(above.Value, facing).normalized;
        else
            right = Quaternion.AngleAxis(Random.Range(0f, 360f), facing) * right;
        Vector3 up = Vector3.Cross(facing, right);

        var map = new Dictionary<int, int>();
        var source = new List<int>();
        var triangles = new List<int>();
        Vector3[] vertices = skin.Shape.Vertices;
        foreach (int part in near)
        {
            int[] from = skin.Shape.TrianglesOf(part);
            for (int i = 0; i < from.Length; i += 3)
            {
                int ia = from[i];
                int ib = from[i + 1];
                int ic = from[i + 2];
                Vector3 a = vertices[ia] - spot;
                Vector3 b = vertices[ib] - spot;
                Vector3 c = vertices[ic] - spot;
                if (!Overlaps(a, b, c, right, radius) || !Overlaps(a, b, c, up, radius) || !Overlaps(a, b, c, facing, radius))
                    continue;
                if (Vector3.Dot(Vector3.Cross(b - a, c - a).normalized, facing) < 0.15f)
                    continue;
                Take(ia);
                Take(ib);
                Take(ic);
            }
        }
        if (triangles.Count == 0)
            return;

        var wound = new Wound
        {
            Vertices = new Vector3[source.Count],
            Normals = new Vector3[source.Count],
            Tangents = new Vector4[source.Count],
            Uvs = new Vector2[source.Count],
            Weights = new BoneWeight[source.Count],
            Triangles = triangles.ToArray(),
            Bone = bone,
            Kind = kind,
            Born = Time.time,
        };
        for (int i = 0; i < source.Count; i++)
        {
            Vector3 position = vertices[source[i]];
            Vector3 normal = skin.Shape.Normals[source[i]];
            wound.Vertices[i] = position + normal * lift;
            wound.Normals[i] = normal;
            wound.Tangents[i] = new Vector4(right.x, right.y, right.z, 1f);
            wound.Weights[i] = skin.Shape.Weights[source[i]];
            wound.Uvs[i] = new Vector2(Vector3.Dot(position - spot, right), Vector3.Dot(position - spot, up)) * (0.5f / radius);
        }
        skin.Wounds.Add(wound);

        void Take(int vertex)
        {
            if (!map.TryGetValue(vertex, out int index))
            {
                index = source.Count;
                map.Add(vertex, index);
                source.Add(vertex);
            }
            triangles.Add(index);
        }
    }

    private static bool Overlaps(Vector3 a, Vector3 b, Vector3 c, Vector3 axis, float radius)
    {
        float x = Vector3.Dot(a, axis);
        float y = Vector3.Dot(b, axis);
        float z = Vector3.Dot(c, axis);
        return Mathf.Min(x, Mathf.Min(y, z)) < radius && Mathf.Max(x, Mathf.Max(y, z)) > -radius;
    }

    private void Rebuild(Skin skin)
    {
        if (skin.WoundMesh == null)
        {
            var holder = new GameObject("Wounds") { layer = skin.Renderer.gameObject.layer };
            holder.transform.SetParent(skin.Renderer.transform, false);
            var renderer = holder.AddComponent<SkinnedMeshRenderer>();
            skin.WoundMesh = new Mesh { name = "Wounds" };
            skin.WoundMesh.MarkDynamic();
            renderer.bones = skin.Bones;
            renderer.rootBone = skin.Renderer.rootBone;
            renderer.sharedMaterials = woundMaterials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Fill(skin);
            renderer.sharedMesh = skin.WoundMesh;
            renderer.localBounds = skin.Renderer.localBounds;
            renderer.updateWhenOffscreen = skin.Renderer.updateWhenOffscreen;
            return;
        }
        Fill(skin);
    }

    private static void Fill(Skin skin)
    {
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var tangents = new List<Vector4>();
        var weights = new List<BoneWeight>();
        var parts = new List<int>[MarkKinds];
        for (int i = 0; i < parts.Length; i++)
            parts[i] = new List<int>();
        foreach (Wound wound in skin.Wounds)
        {
            foreach (int index in wound.Triangles)
                parts[(int)wound.Kind].Add(index + vertices.Count);
            vertices.AddRange(wound.Vertices);
            normals.AddRange(wound.Normals);
            tangents.AddRange(wound.Tangents);
            weights.AddRange(wound.Weights);
        }
        Mesh mesh = skin.WoundMesh;
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTangents(tangents);
        mesh.SetUVs(0, SpreadUvs(skin, out _));
        mesh.boneWeights = weights.ToArray();
        mesh.bindposes = skin.Shape.BindPoses;
        mesh.subMeshCount = parts.Length;
        for (int i = 0; i < parts.Length; i++)
            mesh.SetTriangles(parts[i], i);
    }

    // Kan kumaşa yayılırken leke büyür
    private static List<Vector2> SpreadUvs(Skin skin, out bool isSpreading)
    {
        isSpreading = false;
        var uvs = new List<Vector2>();
        foreach (Wound wound in skin.Wounds)
        {
            float scale = 1f;
            float grown = 1f;
            if (wound.Kind != MarkKind.Hole)
            {
                float age = Mathf.Clamp01((Time.time - wound.Born) / SoakTime);
                isSpreading |= age < 1f;
                grown = 1f - (1f - age) * (1f - age);
            }
            if (wound.Kind == MarkKind.Cut || wound.Kind == MarkKind.Nose)
            {
                // Yarığın yeri değişmez, kan oradan aşağı uzar
                float run = 1f / Mathf.Lerp(0.3f, 1f, grown);
                foreach (Vector2 uv in wound.Uvs)
                    uvs.Add(new Vector2(uv.x + 0.5f, uv.y > CutLine ? uv.y + 0.5f : CutLine + 0.5f + (uv.y - CutLine) * run));
                continue;
            }
            if (wound.Kind == MarkKind.Soak)
                scale = 1f / Mathf.Lerp(0.35f, 1f, grown);
            else if (wound.Kind == MarkKind.Bruise)
                scale = 1f / Mathf.Lerp(0.6f, 1f, grown);
            foreach (Vector2 uv in wound.Uvs)
                uvs.Add(uv * scale + new Vector2(0.5f, 0.5f));
        }
        return uvs;
    }

    // Yarığın resimdeki yüksekliği (ortası 0, üst kenarı 0.5)
    private const float CutLine = 0.3f;

    private void LateUpdate()
    {
        foreach (Skin skin in skins)
        {
            if (!skin.IsChanged)
                continue;
            skin.IsChanged = false;
            Rebuild(skin);
            isSoaking = true;
        }
        if (!isSoaking || Time.time < nextSoak)
            return;
        nextSoak = Time.time + SoakStep;
        isSoaking = false;
        foreach (Skin skin in skins)
        {
            if (skin.WoundMesh == null || skin.Wounds.Count == 0)
                continue;
            skin.WoundMesh.SetUVs(0, SpreadUvs(skin, out bool isSpreading));
            isSoaking |= isSpreading;
        }
    }

    #endregion

    #region Kopma

    public bool IsSevered(HumanBodyBones bone)
    {
        return severed.Contains(bone);
    }

    // Bölgedeki uzvu gövdeden ayırır ve fırlatır. Kopan parçayı döndürür; kesilemezse null.
    public GameObject Sever(BodyRegion region, Vector3 impulse)
    {
        HumanBodyBones bone;
        HumanBodyBones next;
        float place;
        switch (region)
        {
            case BodyRegion.Head: bone = HumanBodyBones.Neck; next = HumanBodyBones.Head; place = 0.6f; break;
            case BodyRegion.LeftUpperArm: bone = HumanBodyBones.LeftUpperArm; next = HumanBodyBones.LeftLowerArm; place = 0.5f; break;
            case BodyRegion.RightUpperArm: bone = HumanBodyBones.RightUpperArm; next = HumanBodyBones.RightLowerArm; place = 0.5f; break;
            case BodyRegion.LeftForearm: bone = HumanBodyBones.LeftLowerArm; next = HumanBodyBones.LeftHand; place = 0.35f; break;
            case BodyRegion.RightForearm: bone = HumanBodyBones.RightLowerArm; next = HumanBodyBones.RightHand; place = 0.35f; break;
            case BodyRegion.LeftThigh: bone = HumanBodyBones.LeftUpperLeg; next = HumanBodyBones.LeftLowerLeg; place = 0.6f; break;
            case BodyRegion.RightThigh: bone = HumanBodyBones.RightUpperLeg; next = HumanBodyBones.RightLowerLeg; place = 0.6f; break;
            case BodyRegion.LeftShin:
            case BodyRegion.LeftFoot: bone = HumanBodyBones.LeftLowerLeg; next = HumanBodyBones.LeftFoot; place = 0.35f; break;
            case BodyRegion.RightShin:
            case BodyRegion.RightFoot: bone = HumanBodyBones.RightLowerLeg; next = HumanBodyBones.RightFoot; place = 0.35f; break;
            default: return null;
        }
        Transform cutBone = animator.GetBoneTransform(bone);
        Transform endBone = animator.GetBoneTransform(next);
        if (skins.Count == 0 || settings.Stump == null || cutBone == null || endBone == null || severed.Contains(bone))
            return null;
        // Üst kol koptuysa ön kol da onunla gitmiştir
        foreach (HumanBodyBones gone in severed)
            if (cutBone.IsChildOf(animator.GetBoneTransform(gone)))
                return null;

        Vector3 stump = Vector3.Lerp(cutBone.position, endBone.position, place);
        Vector3 along = (endBone.position - cutBone.position).normalized;
        var piece = new GameObject("Severed " + region) { layer = 2 };
        piece.transform.SetPositionAndRotation(stump, Quaternion.LookRotation(along, cutBone.TransformDirection(fronts[bone])));
        bool hasMesh = false;
        skinRim.Clear();
        clothRim.Clear();
        foreach (Skin skin in skins)
            hasMesh |= Cut(skin, cutBone, stump, along, piece.transform, skin.IsCloth ? clothRim : skinRim);
        if (!hasMesh)
        {
            Destroy(piece);
            return null;
        }
        severed.Add(bone);
        SeveredStump.Contour contour = SeveredStump.Measure(skinRim, false) ?? SeveredStump.Measure(clothRim, true);
        if (contour != null)
        {
            Mesh end = SeveredStump.Build(bone, contour, false);
            if (end != null)
                stumps.Add(end);
            AddStump(end, cutBone, stump, piece.transform.rotation, skins[0].Renderer.gameObject.layer);
            AddStump(
                SeveredStump.Build(bone, contour, true),
                piece.transform,
                stump,
                piece.transform.rotation * Quaternion.Euler(0f, 180f, 0f),
                piece.layer
            );
        }

        // Kesiğin üstündeki kumaş kana bulanır
        Vector3 aside = Vector3.Cross(along, Mathf.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        for (int i = 0; i < 3; i++)
            Mark(cutBone, stump - along * 0.035f, Quaternion.AngleAxis(i * 120f, along) * aside, 1.1f, false);

        // Şapka, silah gibi ayrı parçalar uzuvla gider
        foreach (MeshRenderer loose in endBone.GetComponentsInChildren<MeshRenderer>())
            if (loose.transform.parent != null && loose.transform.parent.GetComponentInParent<MeshRenderer>() == null)
                loose.transform.SetParent(piece.transform, true);

        DisableBodies(endBone);
        Launch(piece, impulse, along);
        CombatEffects.FleshChunks(stump, along, impulse);
        CombatEffects.BloodHit(stump, impulse.sqrMagnitude > 0.01f ? impulse : along, 2.6f);
        StartCoroutine(Spurt(cutBone, cutBone.InverseTransformPoint(stump), cutBone.InverseTransformDirection(along)));
        return piece;
    }

    // Kenarın noktaları kopan parçanın uzayında, metre olarak
    private readonly List<Vector3> skinRim = new List<Vector3>();
    private readonly List<Vector3> clothRim = new List<Vector3>();

    private void AddStump(Mesh mesh, Transform parent, Vector3 point, Quaternion rotation, int layer)
    {
        if (mesh == null)
            return;
        var holder = new GameObject("Stump", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
        holder.transform.SetPositionAndRotation(point, rotation);
        holder.transform.SetParent(parent, true);
        holder.GetComponent<MeshFilter>().sharedMesh = mesh;
        holder.GetComponent<MeshRenderer>().sharedMaterial = settings.Stump;
    }

    // Fizik gövdesi durur ama artık vurulamaz ve yere takılmaz
    private static void DisableBodies(Transform root)
    {
        foreach (Collider part in root.GetComponentsInChildren<Collider>())
        {
            Rigidbody body = part.attachedRigidbody;
            // Çarpıştırıcısı kalmayan gövdenin eylemsizliği bozulmasın
            if (body != null && body.transform.IsChildOf(root))
            {
                Vector3 inertia = body.inertiaTensor;
                part.enabled = false;
                body.inertiaTensor = inertia;
                body.inertiaTensorRotation = Quaternion.identity;
            }
            else
                part.enabled = false;
        }
    }

    private static void Launch(GameObject piece, Vector3 impulse, Vector3 along)
    {
        var bounds = new Bounds();
        bool hasBounds = false;
        foreach (MeshFilter filter in piece.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.transform.parent != piece.transform || filter.name != "Skin")
                continue;
            if (hasBounds)
                bounds.Encapsulate(filter.sharedMesh.bounds);
            else
                bounds = filter.sharedMesh.bounds;
            hasBounds = true;
        }
        var capsule = piece.AddComponent<CapsuleCollider>();
        capsule.direction = 2;
        capsule.center = bounds.center;
        capsule.radius = Mathf.Max(0.03f, Mathf.Min(bounds.extents.x, bounds.extents.y) * 0.8f);
        capsule.height = Mathf.Max(capsule.radius * 2f, bounds.size.z);
        var body = piece.AddComponent<Rigidbody>();
        body.mass = 4f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.angularDamping = 0.6f;
        body.linearVelocity =
            Vector3.ClampMagnitude(impulse, 9f) * 0.35f + along * 1.1f + Vector3.up * Random.Range(1f, 2.2f);
        body.angularVelocity = Random.insideUnitSphere * 9f;
        // Oyuncu ve düşmanlar uzuvlara takılmaz
        capsule.excludeLayers = (1 << 6) | (1 << 9) | (1 << 10);

        pieces.Enqueue(piece);
        while (pieces.Count > MaxPieces)
        {
            GameObject oldest = pieces.Dequeue();
            if (oldest != null)
                Destroy(oldest);
        }
        piece.AddComponent<SeveredLimb>();
    }

    private System.Collections.IEnumerator Spurt(Transform bone, Vector3 point, Vector3 along)
    {
        // Kalp attıkça fışkırır, giderek zayıflar
        for (int beat = 0; beat < 11 && bone != null; beat++)
        {
            float strength = 1f - beat / 12f;
            for (int i = 0; i < 4; i++)
            {
                CombatEffects.BloodSpurt(bone.TransformPoint(point), bone.TransformDirection(along), strength);
                yield return new WaitForSeconds(0.045f);
            }
            CombatEffects.BloodDrip(bone.TransformPoint(point) + Random.insideUnitSphere * 0.2f);
            yield return new WaitForSeconds(Random.Range(0.2f, 0.4f));
        }
    }

    private bool Cut(Skin skin, Transform cutBone, Vector3 stump, Vector3 along, Transform piece, List<Vector3> edge)
    {
        int index = System.Array.IndexOf(skin.Bones, cutBone);
        Shape shape = skin.Shape;
        var inLimb = new bool[skin.Bones.Length];
        for (int i = 0; i < inLimb.Length; i++)
            inLimb[i] = skin.Bones[i] != null && skin.Bones[i].IsChildOf(cutBone);
        if (index < 0)
            index = System.Array.FindIndex(inLimb, belongs => belongs);
        if (index < 0)
            return false;

        Matrix4x4 toMesh = skin.Shape.BindPoses[index].inverse * skin.Bones[index].worldToLocalMatrix;
        Vector3 center = toMesh.MultiplyPoint3x4(stump);
        Vector3 normal = toMesh.MultiplyVector(along).normalized;

        // Düz kesilmiş değil, parçalanmış görünsün
        float ragged = toMesh.MultiplyVector(along).magnitude;
        float seed = Random.Range(0f, 50f);
        // Kumaş deriden uzun ve saçak saçak yırtılır
        float tear = skin.IsCloth ? 0.095f : 0.06f;
        float detail = skin.IsCloth ? 30f : 45f;

        // Kesiğin ötesindeki uzva bağlı noktalar artı, gövdede kalanlar eksi
        int count = shape.Vertices.Length;
        var side = new float[count];
        bool hasLimb = false;
        for (int i = 0; i < count; i++)
        {
            BoneWeight w = shape.Weights[i];
            bool isNear = inLimb[w.boneIndex0] || inLimb[w.boneIndex1] || inLimb[w.boneIndex2] || inLimb[w.boneIndex3];
            if (!isNear)
            {
                side[i] = -1f;
                continue;
            }
            float share =
                (inLimb[w.boneIndex0] ? w.weight0 : 0f)
                + (inLimb[w.boneIndex1] ? w.weight1 : 0f)
                + (inLimb[w.boneIndex2] ? w.weight2 : 0f)
                + (inLimb[w.boneIndex3] ? w.weight3 : 0f);
            Vector3 offset = (shape.Vertices[i] - center) / ragged;
            float distance = Vector3.Dot(offset, normal);
            // Yalnız kesiğin yakınında dişli kenar gerekir
            if (distance > -tear && distance < tear)
            {
                Vector3 around = offset - normal * distance;
                distance += (Mathf.PerlinNoise(seed + (around.x + around.y) * detail, seed + (around.z - around.y) * detail) - 0.5f) * tear;
            }
            side[i] = share >= 0.5f ? distance : -Mathf.Abs(distance) - 0.00001f;
            hasLimb |= side[i] > 0f;
        }
        // Düğme, kemer gibi bu uzuvda parçası olmayanlara hiç dokunulmaz
        if (!hasLimb)
            return false;

        var points = new Points(shape);
        int parts = shape.Parts.Length;
        var kept = new List<int>[parts];
        var gone = new List<int>[parts];
        var rim = new List<int>();
        bool hasPiece = false;
        for (int part = 0; part < parts; part++)
        {
            int[] triangles = shape.Parts[part];
            kept[part] = new List<int>(triangles.Length + 384);
            gone[part] = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
                Split(points, side, triangles[i], triangles[i + 1], triangles[i + 2], kept[part], gone[part], rim);
            hasPiece |= gone[part].Count > 0;
        }
        if (!hasPiece)
            return false;

        var bones = new Matrix4x4[skin.Bones.Length];
        for (int i = 0; i < bones.Length; i++)
            bones[i] =
                skin.Bones[i] != null
                    ? piece.worldToLocalMatrix * skin.Bones[i].localToWorldMatrix * shape.BindPoses[i]
                    : Matrix4x4.identity;
        foreach (int i in rim)
        {
            Point point = points[i];
            Vector3 position = Blend(bones, point.Weight).MultiplyPoint3x4(point.Position);
            // Omuz gibi uzaktaki dikişler kesiğin kenarı değildir
            if (Mathf.Abs(position.z) < 0.1f)
                edge.Add(position);
        }
        CreatePiece(points, gone, bones, skin.Renderer.sharedMaterials, piece, settings.BloodSoak);

        // Gövdenin kendi kopyası: ötekiler etkilenmez. Noktalar olduğu gibi kalır, yalnız üçgenler değişir.
        Shape body = points.ToShape(kept);
        Mesh mesh = Upload(body);
        mesh.name = "Severed Body";
        mesh.boneWeights = body.Weights;
        mesh.bindposes = body.BindPoses;
        mesh.bounds = skin.Renderer.sharedMesh.bounds;
        Bounds bounds = skin.Renderer.localBounds;
        skin.Renderer.sharedMesh = mesh;
        if (skin.CutMesh != null)
            Destroy(skin.CutMesh);
        skin.CutMesh = mesh;
        skin.Renderer.localBounds = bounds;
        skin.Shape = body;

        skin.Wounds.RemoveAll(wound => inLimb[wound.Bone]);
        skin.IsChanged |= skin.WoundMesh != null;
        return true;
    }

    // Modelin noktaları ve kesik boyunca eklenen yenileri
    private class Points
    {
        private readonly Shape shape;
        private readonly int count;
        private readonly List<Point> added = new List<Point>(512);

        public Points(Shape source)
        {
            shape = source;
            count = source.Vertices.Length;
        }

        public int Count => count + added.Count;

        public Point this[int i] =>
            i >= count
                ? added[i - count]
                : new Point
                {
                    Position = shape.Vertices[i],
                    Normal = shape.Normals[i],
                    Tangent = shape.Tangents[i],
                    Uv = shape.Uvs[i],
                    Weight = shape.Weights[i],
                };

        public void Add(Point point)
        {
            added.Add(point);
        }

        public Shape ToShape(List<int>[] parts)
        {
            var result = new Shape
            {
                BindPoses = shape.BindPoses,
                Vertices = Grow(shape.Vertices),
                Normals = Grow(shape.Normals),
                Tangents = Grow(shape.Tangents),
                Uvs = Grow(shape.Uvs),
                Weights = Grow(shape.Weights),
                Parts = new int[parts.Length][],
            };
            for (int i = 0; i < added.Count; i++)
            {
                Point point = added[i];
                result.Vertices[count + i] = point.Position;
                result.Normals[count + i] = point.Normal;
                result.Tangents[count + i] = point.Tangent;
                result.Uvs[count + i] = point.Uv;
                result.Weights[count + i] = point.Weight;
            }
            for (int i = 0; i < parts.Length; i++)
                result.Parts[i] = parts[i].ToArray();
            return result;
        }

        private T[] Grow<T>(T[] source)
        {
            var result = new T[Count];
            System.Array.Copy(source, result, count);
            return result;
        }
    }

    private static Mesh Upload(Shape shape)
    {
        var mesh = new Mesh();
        if (shape.Vertices.Length > 65000)
            mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = shape.Vertices;
        mesh.normals = shape.Normals;
        mesh.tangents = shape.Tangents;
        mesh.uv = shape.Uvs;
        mesh.subMeshCount = shape.Parts.Length;
        for (int i = 0; i < shape.Parts.Length; i++)
            mesh.SetTriangles(shape.Parts[i], i, false);
        return mesh;
    }

    private static void Split(
        Points points,
        float[] side,
        int a,
        int b,
        int c,
        List<int> kept,
        List<int> gone,
        List<int> rim
    )
    {
        bool isA = side[a] > 0f;
        bool isB = side[b] > 0f;
        bool isC = side[c] > 0f;
        if (isA == isB && isB == isC)
        {
            Add(isA ? gone : kept, a, b, c);
            return;
        }
        // Tek başına kalan köşe a olsun
        if (isB != isA && isB != isC)
            (a, b, c) = (b, c, a);
        else if (isC != isA && isC != isB)
            (a, b, c) = (c, a, b);
        int ab = Middle(points, side, a, b);
        int ac = Middle(points, side, a, c);
        bool alone = side[a] > 0f;
        Add(alone ? gone : kept, a, ab, ac);
        Add(alone ? kept : gone, ab, b, c);
        Add(alone ? kept : gone, ab, c, ac);
        rim.Add(ab);
        rim.Add(ac);
    }

    private static void Add(List<int> triangles, int a, int b, int c)
    {
        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }

    private static int Middle(Points points, float[] side, int a, int b)
    {
        float t = Mathf.Clamp(side[a] / (side[a] - side[b]), 0.001f, 0.999f);
        points.Add(Point.Lerp(points[a], points[b], t));
        return points.Count - 1;
    }

    // Kopan parça artık bükülmez: o anki duruşunda donmuş, düz bir model olur
    private static void CreatePiece(Points points, List<int>[] parts, Matrix4x4[] bones, Material[] materials, Transform piece, Material blood)
    {
        Mesh mesh = Build(points, parts, bones);
        mesh.name = "Severed";
        var holder = new GameObject("Skin", typeof(MeshFilter), typeof(MeshRenderer)) { layer = piece.gameObject.layer };
        holder.transform.SetParent(piece, false);
        holder.GetComponent<MeshFilter>().sharedMesh = mesh;
        holder.GetComponent<MeshRenderer>().sharedMaterials = materials;
        Mesh stain = Stain(mesh);
        if (stain == null)
            return;
        var stained = new GameObject("Stain", typeof(MeshFilter), typeof(MeshRenderer)) { layer = piece.gameObject.layer };
        stained.transform.SetParent(piece, false);
        stained.GetComponent<MeshFilter>().sharedMesh = stain;
        var stainRenderer = stained.GetComponent<MeshRenderer>();
        stainRenderer.sharedMaterial = blood;
        stainRenderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private const int StainSides = 4;

    // Kopan parçanın kesiğe yakın yüzü kana bulanır: leke dört yandan düz izdüşümle yapışır
    private static Mesh Stain(Mesh piece)
    {
        Vector3[] vertices = piece.vertices;
        Vector3[] normals = piece.normals;
        var positions = new List<Vector3>();
        var outward = new List<Vector3>();
        var tangents = new List<Vector4>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        float turn = Random.Range(0f, 90f);
        float radius = Random.Range(0.06f, 0.085f);
        foreach (int[] part in PartsOf(piece))
            for (int i = 0; i < part.Length; i += 3)
            {
                Vector3 middle = (vertices[part[i]] + vertices[part[i + 1]] + vertices[part[i + 2]]) / 3f;
                if (middle.z > radius || middle.x * middle.x + middle.y * middle.y > 0.04f)
                    continue;
                float angle = Mathf.Atan2(middle.y, middle.x) * Mathf.Rad2Deg - turn;
                float facing = turn + Mathf.Round(angle / (360f / StainSides)) * (360f / StainSides);
                Vector3 aside = Quaternion.AngleAxis(facing + 90f, Vector3.forward) * Vector3.right;
                for (int k = 0; k < 3; k++)
                {
                    int vertex = part[i + k];
                    Vector3 position = vertices[vertex];
                    triangles.Add(positions.Count);
                    positions.Add(position + normals[vertex] * 0.0014f);
                    outward.Add(normals[vertex]);
                    tangents.Add(new Vector4(aside.x, aside.y, aside.z, 1f));
                    uvs.Add(new Vector2(0.5f + Vector3.Dot(position, aside) * 0.5f / radius, 0.5f + position.z * 0.5f / radius));
                }
            }
        if (triangles.Count == 0)
            return null;
        var mesh = new Mesh { name = "Severed Stain" };
        mesh.SetVertices(positions);
        mesh.SetNormals(outward);
        mesh.SetTangents(tangents);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        return mesh;
    }

    private static IEnumerable<int[]> PartsOf(Mesh mesh)
    {
        for (int i = 0; i < mesh.subMeshCount; i++)
            yield return mesh.GetTriangles(i);
    }

    // Yalnız kullanılan noktaları alır ve onları o anki duruşa taşır
    private static Mesh Build(Points points, List<int>[] parts, Matrix4x4[] bones)
    {
        var map = new int[points.Count];
        var used = new List<Point>();
        var triangles = new int[parts.Length][];
        for (int part = 0; part < parts.Length; part++)
        {
            triangles[part] = parts[part].ToArray();
            for (int i = 0; i < triangles[part].Length; i++)
            {
                int source = triangles[part][i];
                if (map[source] == 0)
                {
                    used.Add(points[source]);
                    map[source] = used.Count;
                }
                triangles[part][i] = map[source] - 1;
            }
        }
        var shape = new Shape
        {
            Vertices = new Vector3[used.Count],
            Normals = new Vector3[used.Count],
            Tangents = new Vector4[used.Count],
            Uvs = new Vector2[used.Count],
            Parts = triangles,
        };
        for (int i = 0; i < used.Count; i++)
        {
            Point point = used[i];
            Matrix4x4 pose = Blend(bones, point.Weight);
            shape.Vertices[i] = pose.MultiplyPoint3x4(point.Position);
            shape.Normals[i] = pose.MultiplyVector(point.Normal).normalized;
            Vector3 tangent = pose.MultiplyVector(point.Tangent).normalized;
            shape.Tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, point.Tangent.w);
            shape.Uvs[i] = point.Uv;
        }
        Mesh mesh = Upload(shape);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Matrix4x4 Blend(Matrix4x4[] bones, BoneWeight weight)
    {
        if (weight.weight0 > 0.98f)
            return bones[weight.boneIndex0];
        var result = new Matrix4x4();
        for (int i = 0; i < 16; i++)
            result[i] =
                bones[weight.boneIndex0][i] * weight.weight0
                + bones[weight.boneIndex1][i] * weight.weight1
                + bones[weight.boneIndex2][i] * weight.weight2
                + bones[weight.boneIndex3][i] * weight.weight3;
        return result;
    }

    #endregion
}

// Kopan uzuv: düşerken kan damlatır, durunca altında küçük bir göl bırakır, bir süre sonra kaybolur
public class SeveredLimb : MonoBehaviour
{
    private const float Lifetime = 60f;

    private float age;
    private float nextDrip;
    private bool hasPool;

    private void Update()
    {
        age += Time.deltaTime;
        if (age > Lifetime)
        {
            Destroy(gameObject);
            return;
        }
        if (age < 2.5f && age > nextDrip)
        {
            nextDrip = age + Random.Range(0.12f, 0.3f);
            CombatEffects.BloodDrip(transform.position);
        }
        if (!hasPool && age > 1.8f)
        {
            hasPool = true;
            CombatEffects.BloodPool(transform.position, Random.Range(0.35f, 0.55f));
        }
    }

    private void OnDestroy()
    {
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            if (filter.name == "Skin" || filter.name == "Stump" || filter.name == "Stain")
                Destroy(filter.sharedMesh);
    }
}
