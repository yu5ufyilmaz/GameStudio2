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
    private const int MaxPieces = 14;

    // Modelin bir parçası (gövde, ceket, saç...) ve üstündeki yaralar
    private class Skin
    {
        public SkinnedMeshRenderer Renderer;
        public Transform[] Bones;
        public Matrix4x4[] BindPoses;
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public BoneWeight[] Weights;
        public int[] Triangles;
        public Mesh WoundMesh;
        public Mesh CutMesh; // Uzvu kopunca gövdenin kendi kopyası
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
        public bool IsHole;
        public float Born;
    }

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

    private static readonly Queue<GameObject> pieces = new Queue<GameObject>();

    private readonly List<Skin> skins = new List<Skin>();
    private readonly HashSet<HumanBodyBones> severed = new HashSet<HumanBodyBones>();
    private Animator animator;
    private CombatEffectsSettings settings;
    private Material[] woundMaterials;
    private int layerCount;
    private bool isSoaking;

    public void Initialize(Animator owner)
    {
        animator = owner;
        settings = CombatEffects.Settings;
        if (settings.BulletWound == null || settings.BloodSoak == null || settings.BloodAmount <= 0f)
            return;
        woundMaterials = new[] { settings.BloodSoak, settings.BulletWound };
        foreach (SkinnedMeshRenderer skinned in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh mesh = skinned.sharedMesh;
            if (mesh == null || !mesh.isReadable || skinned.bones.Length == 0)
                continue;
            var skin = new Skin { Renderer = skinned, Bones = skinned.bones, BindPoses = mesh.bindposes };
            Read(skin, mesh);
            if (skin.Weights.Length == skin.Vertices.Length && skin.Normals.Length == skin.Vertices.Length)
                skins.Add(skin);
        }
    }

    private static void Read(Skin skin, Mesh mesh)
    {
        skin.Vertices = mesh.vertices;
        skin.Normals = mesh.normals;
        skin.Weights = mesh.boneWeights;
        skin.Triangles = mesh.triangles;
    }

    private void OnDestroy()
    {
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
        Mark(bone, point, direction, size, true);
        // Çıkış yarası girişten büyüktür
        if (goesThrough)
            Mark(bone, point + direction.normalized * 0.12f, -direction, size * 1.35f, true);
    }

    private void Mark(Transform bone, Vector3 point, Vector3 direction, float size, bool hasHole)
    {
        // En dıştaki parça yaralanır: ceketin altındaki gömlek değil
        Skin struck = null;
        int struckBone = -1;
        float nearest = float.PositiveInfinity;
        Vector3 spot = default;
        Vector3 facing = default;
        foreach (Skin skin in skins)
        {
            int index = FindBone(skin, bone);
            if (index < 0)
                continue;
            Matrix4x4 toMesh = skin.BindPoses[index].inverse * skin.Bones[index].worldToLocalMatrix;
            float scale = toMesh.MultiplyVector(Vector3.up).magnitude;
            Vector3 way = toMesh.MultiplyVector(direction).normalized;
            Vector3 origin = toMesh.MultiplyPoint3x4(point) - way * (0.3f * scale);
            if (!Raycast(skin, bone, origin, way, 0.75f * scale, out float distance, out Vector3 normal))
                continue;
            if (distance / scale >= nearest)
                continue;
            nearest = distance / scale;
            struck = skin;
            struckBone = index;
            spot = origin + way * distance;
            facing = normal;
        }
        if (struck == null)
            return;

        float unit = 1f / struck.Bones[struckBone].TransformVector(struck.BindPoses[struckBone].MultiplyVector(Vector3.up)).magnitude;
        layerCount = (layerCount + 1) % 8;
        float lift = (0.0012f + layerCount * 0.00025f) * unit;
        AddPatch(struck, struckBone, spot, facing, Random.Range(0.075f, 0.11f) * size * unit, lift, false);
        if (hasHole)
            AddPatch(struck, struckBone, spot, facing, Random.Range(0.02f, 0.026f) * size * unit, lift + 0.0022f * unit, true);
        while (struck.Wounds.Count > MaxWounds)
            struck.Wounds.RemoveAt(0);
        Rebuild(struck);
        isSoaking = true;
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

    // T-pozundaki modelde, yalnız vurulan kemiğe ve komşularına bağlı yüzeylere bakar
    private static bool Raycast(
        Skin skin,
        Transform bone,
        Vector3 origin,
        Vector3 way,
        float reach,
        out float distance,
        out Vector3 normal
    )
    {
        var near = new bool[skin.Bones.Length];
        for (int i = 0; i < near.Length; i++)
        {
            Transform t = skin.Bones[i];
            near[i] =
                t != null
                && (
                    t == bone
                    || t.parent == bone
                    || bone.parent == t
                    || t.parent != null && t.parent.parent == bone
                    || bone.parent != null && bone.parent.parent == t
                );
        }

        distance = reach;
        normal = default;
        bool found = false;
        for (int i = 0; i < skin.Triangles.Length; i += 3)
        {
            int ia = skin.Triangles[i];
            if (!near[skin.Weights[ia].boneIndex0])
                continue;
            Vector3 a = skin.Vertices[ia];
            Vector3 ab = skin.Vertices[skin.Triangles[i + 1]] - a;
            Vector3 ac = skin.Vertices[skin.Triangles[i + 2]] - a;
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
    private static void AddPatch(Skin skin, int bone, Vector3 spot, Vector3 facing, float radius, float lift, bool isHole)
    {
        Vector3 right = Vector3.Cross(facing, Mathf.Abs(facing.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        right = Quaternion.AngleAxis(Random.Range(0f, 360f), facing) * right;
        Vector3 up = Vector3.Cross(facing, right);

        var map = new Dictionary<int, int>();
        var source = new List<int>();
        var triangles = new List<int>();
        for (int i = 0; i < skin.Triangles.Length; i += 3)
        {
            int ia = skin.Triangles[i];
            int ib = skin.Triangles[i + 1];
            int ic = skin.Triangles[i + 2];
            Vector3 a = skin.Vertices[ia] - spot;
            Vector3 b = skin.Vertices[ib] - spot;
            Vector3 c = skin.Vertices[ic] - spot;
            if (!Overlaps(a, b, c, right, radius) || !Overlaps(a, b, c, up, radius) || !Overlaps(a, b, c, facing, radius))
                continue;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a).normalized, facing) < 0.15f)
                continue;
            Take(ia);
            Take(ib);
            Take(ic);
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
            IsHole = isHole,
            Born = Time.time,
        };
        for (int i = 0; i < source.Count; i++)
        {
            Vector3 position = skin.Vertices[source[i]];
            Vector3 normal = skin.Normals[source[i]];
            wound.Vertices[i] = position + normal * lift;
            wound.Normals[i] = normal;
            wound.Tangents[i] = new Vector4(right.x, right.y, right.z, 1f);
            wound.Weights[i] = skin.Weights[source[i]];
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
        var soaks = new List<int>();
        var holes = new List<int>();
        foreach (Wound wound in skin.Wounds)
        {
            foreach (int index in wound.Triangles)
                (wound.IsHole ? holes : soaks).Add(index + vertices.Count);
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
        mesh.bindposes = skin.BindPoses;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(soaks, 0);
        mesh.SetTriangles(holes, 1);
    }

    // Kan kumaşa yayılırken leke büyür
    private static List<Vector2> SpreadUvs(Skin skin, out bool isSpreading)
    {
        isSpreading = false;
        var uvs = new List<Vector2>();
        foreach (Wound wound in skin.Wounds)
        {
            float scale = 1f;
            if (!wound.IsHole)
            {
                float age = Mathf.Clamp01((Time.time - wound.Born) / SoakTime);
                isSpreading |= age < 1f;
                scale = 1f / Mathf.Lerp(0.35f, 1f, 1f - (1f - age) * (1f - age));
            }
            foreach (Vector2 uv in wound.Uvs)
                uvs.Add(uv * scale + new Vector2(0.5f, 0.5f));
        }
        return uvs;
    }

    private void Update()
    {
        if (!isSoaking)
            return;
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
        if (skins.Count == 0 || settings.Flesh == null || cutBone == null || endBone == null || severed.Contains(bone))
            return null;
        // Üst kol koptuysa ön kol da onunla gitmiştir
        foreach (HumanBodyBones gone in severed)
            if (cutBone.IsChildOf(animator.GetBoneTransform(gone)))
                return null;

        Vector3 stump = Vector3.Lerp(cutBone.position, endBone.position, place);
        Vector3 along = (endBone.position - cutBone.position).normalized;
        var piece = new GameObject("Severed " + region) { layer = 2 };
        piece.transform.SetPositionAndRotation(stump, Quaternion.LookRotation(along));
        bool hasMesh = false;
        foreach (Skin skin in skins)
            hasMesh |= Cut(skin, cutBone, stump, along, piece.transform);
        if (!hasMesh)
        {
            Destroy(piece);
            return null;
        }
        severed.Add(bone);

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
        CombatEffects.BloodHit(stump, impulse.sqrMagnitude > 0.01f ? impulse : along, 2.6f);
        StartCoroutine(Spurt(cutBone, cutBone.InverseTransformPoint(stump), cutBone.InverseTransformDirection(along)));
        return piece;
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

    private bool Cut(Skin skin, Transform cutBone, Vector3 stump, Vector3 along, Transform piece)
    {
        int index = System.Array.IndexOf(skin.Bones, cutBone);
        Mesh mesh = skin.Renderer.sharedMesh;
        var inLimb = new bool[skin.Bones.Length];
        for (int i = 0; i < inLimb.Length; i++)
            inLimb[i] = skin.Bones[i] != null && skin.Bones[i].IsChildOf(cutBone);
        if (index < 0)
            index = System.Array.FindIndex(inLimb, belongs => belongs);
        if (index < 0)
            return false;

        Matrix4x4 toMesh = skin.BindPoses[index].inverse * skin.Bones[index].worldToLocalMatrix;
        Vector3 center = toMesh.MultiplyPoint3x4(stump);
        Vector3 normal = toMesh.MultiplyVector(along).normalized;

        // Düz kesilmiş değil, parçalanmış görünsün
        float ragged = toMesh.MultiplyVector(along).magnitude;
        float seed = Random.Range(0f, 50f);

        // Kesiğin ötesindeki uzva bağlı noktalar artı, gövdede kalanlar eksi
        var side = new float[skin.Vertices.Length];
        for (int i = 0; i < side.Length; i++)
        {
            BoneWeight w = skin.Weights[i];
            float share =
                (inLimb[w.boneIndex0] ? w.weight0 : 0f)
                + (inLimb[w.boneIndex1] ? w.weight1 : 0f)
                + (inLimb[w.boneIndex2] ? w.weight2 : 0f)
                + (inLimb[w.boneIndex3] ? w.weight3 : 0f);
            Vector3 offset = (skin.Vertices[i] - center) / ragged;
            float distance = Vector3.Dot(offset, normal);
            Vector3 around = offset - normal * distance;
            distance += (Mathf.PerlinNoise(seed + (around.x + around.y) * 45f, seed + (around.z - around.y) * 45f) - 0.5f) * 0.05f;
            side[i] = share >= 0.5f ? distance : -Mathf.Abs(distance) - 0.00001f;
        }

        var points = new List<Point>(skin.Vertices.Length + 256);
        Vector4[] tangents = mesh.tangents;
        Vector2[] uvs = mesh.uv;
        for (int i = 0; i < skin.Vertices.Length; i++)
            points.Add(
                new Point
                {
                    Position = skin.Vertices[i],
                    Normal = skin.Normals[i],
                    Tangent = tangents.Length > i ? tangents[i] : new Vector4(1f, 0f, 0f, 1f),
                    Uv = uvs.Length > i ? uvs[i] : Vector2.zero,
                    Weight = skin.Weights[i],
                }
            );

        int parts = mesh.subMeshCount;
        var kept = new List<int>[parts + 1];
        var gone = new List<int>[parts + 1];
        var rim = new List<int>();
        for (int part = 0; part < parts; part++)
        {
            kept[part] = new List<int>();
            gone[part] = new List<int>();
            int[] triangles = mesh.GetTriangles(part);
            for (int i = 0; i < triangles.Length; i += 3)
                Split(points, side, triangles[i], triangles[i + 1], triangles[i + 2], kept[part], gone[part], rim);
        }
        bool hasPiece = false;
        for (int part = 0; part < parts; part++)
            hasPiece |= gone[part].Count > 0;
        if (!hasPiece)
            return false;

        kept[parts] = new List<int>();
        gone[parts] = new List<int>();
        AddCaps(points, rim, normal, kept[parts], gone[parts]);

        Material[] materials = skin.Renderer.sharedMaterials;
        var withFlesh = new Material[parts + 1];
        for (int i = 0; i < parts; i++)
            withFlesh[i] = i < materials.Length ? materials[i] : materials.Length > 0 ? materials[0] : null;
        withFlesh[parts] = settings.Flesh;

        CreatePiece(skin, points, gone, withFlesh, piece);

        // Gövdenin kendi kopyası: ötekiler etkilenmez
        Mesh body = Build(points, kept, true, null);
        body.name = mesh.name + " (Severed)";
        body.bindposes = mesh.bindposes;
        Bounds bounds = skin.Renderer.localBounds;
        skin.Renderer.sharedMesh = body;
        if (skin.CutMesh != null)
            Destroy(skin.CutMesh);
        skin.CutMesh = body;
        skin.Renderer.sharedMaterials = withFlesh;
        skin.Renderer.localBounds = bounds;
        Read(skin, body);

        skin.Wounds.RemoveAll(wound => inLimb[wound.Bone]);
        if (skin.WoundMesh != null)
            Fill(skin);
        return true;
    }

    private static void Split(
        List<Point> points,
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
            (isA ? gone : kept).AddRange(new[] { a, b, c });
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
        (alone ? gone : kept).AddRange(new[] { a, ab, ac });
        (alone ? kept : gone).AddRange(new[] { ab, b, c, ab, c, ac });
        rim.Add(ab);
        rim.Add(ac);
    }

    private static int Middle(List<Point> points, float[] side, int a, int b)
    {
        float t = Mathf.Clamp(side[a] / (side[a] - side[b]), 0.001f, 0.999f);
        points.Add(Point.Lerp(points[a], points[b], t));
        return points.Count - 1;
    }

    // Kesik yüzeyi et dokusuyla kapatır. İki yüzü de çizilir, bu yüzden kenarın sırası önemsizdir.
    private static void AddCaps(List<Point> points, List<int> rim, Vector3 normal, List<int> kept, List<int> gone)
    {
        if (rim.Count < 6)
            return;
        Vector3 center = Vector3.zero;
        foreach (int index in rim)
            center += points[index].Position;
        center /= rim.Count;
        float radius = 0.0001f;
        foreach (int index in rim)
            radius = Mathf.Max(radius, (points[index].Position - center).magnitude);
        Vector3 right = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 up = Vector3.Cross(normal, right);

        for (int end = 0; end < 2; end++)
        {
            Vector3 outward = end == 0 ? normal : -normal;
            List<int> target = end == 0 ? kept : gone;
            int middle = points.Count;
            Point core = points[rim[0]];
            core.Position = center + outward * (radius * 0.22f);
            core.Normal = outward;
            core.Tangent = new Vector4(right.x, right.y, right.z, 1f);
            core.Uv = new Vector2(0.5f, 0.5f);
            points.Add(core);
            for (int i = 0; i < rim.Count; i += 2)
            {
                int first = points.Count;
                for (int k = 0; k < 2; k++)
                {
                    Point edge = points[rim[i + k]];
                    Vector3 offset = (edge.Position - center) / radius;
                    edge.Normal = outward;
                    edge.Tangent = core.Tangent;
                    edge.Uv = new Vector2(0.5f, 0.5f) + new Vector2(Vector3.Dot(offset, right), Vector3.Dot(offset, up)) * 0.48f;
                    points.Add(edge);
                }
                target.AddRange(new[] { middle, first, first + 1, middle, first + 1, first });
            }
        }
    }

    // Kopan parça artık bükülmez: o anki duruşunda donmuş, düz bir model olur
    private static void CreatePiece(Skin skin, List<Point> points, List<int>[] parts, Material[] materials, Transform piece)
    {
        var bones = new Matrix4x4[skin.Bones.Length];
        for (int i = 0; i < bones.Length; i++)
            bones[i] =
                skin.Bones[i] != null
                    ? piece.worldToLocalMatrix * skin.Bones[i].localToWorldMatrix * skin.BindPoses[i]
                    : Matrix4x4.identity;
        Mesh mesh = Build(points, parts, false, bones);
        mesh.name = "Severed";
        var holder = new GameObject("Skin", typeof(MeshFilter), typeof(MeshRenderer)) { layer = piece.gameObject.layer };
        holder.transform.SetParent(piece, false);
        holder.GetComponent<MeshFilter>().sharedMesh = mesh;
        holder.GetComponent<MeshRenderer>().sharedMaterials = materials;
    }

    // Yalnız kullanılan noktaları alır. bones verilirse noktalar o duruşa taşınır.
    private static Mesh Build(List<Point> points, List<int>[] parts, bool isSkinned, Matrix4x4[] bones)
    {
        var map = new int[points.Count];
        for (int i = 0; i < map.Length; i++)
            map[i] = -1;
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var tangents = new List<Vector4>();
        var uvs = new List<Vector2>();
        var weights = new List<BoneWeight>();
        foreach (List<int> triangles in parts)
        {
            for (int i = 0; i < triangles.Count; i++)
            {
                int source = triangles[i];
                if (map[source] < 0)
                {
                    map[source] = vertices.Count;
                    Point point = points[source];
                    if (bones != null)
                    {
                        Matrix4x4 pose = Blend(bones, point.Weight);
                        point.Position = pose.MultiplyPoint3x4(point.Position);
                        point.Normal = pose.MultiplyVector(point.Normal).normalized;
                        Vector3 tangent = pose.MultiplyVector(point.Tangent).normalized;
                        point.Tangent = new Vector4(tangent.x, tangent.y, tangent.z, point.Tangent.w);
                    }
                    vertices.Add(point.Position);
                    normals.Add(point.Normal);
                    tangents.Add(point.Tangent);
                    uvs.Add(point.Uv);
                    weights.Add(point.Weight);
                }
                triangles[i] = map[source];
            }
        }
        var mesh = new Mesh();
        if (vertices.Count > 65000)
            mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTangents(tangents);
        mesh.SetUVs(0, uvs);
        if (isSkinned)
            mesh.boneWeights = weights.ToArray();
        mesh.subMeshCount = parts.Length;
        for (int i = 0; i < parts.Length; i++)
            mesh.SetTriangles(parts[i], i);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Matrix4x4 Blend(Matrix4x4[] bones, BoneWeight weight)
    {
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
            if (filter.name == "Skin")
                Destroy(filter.sharedMesh);
    }
}
