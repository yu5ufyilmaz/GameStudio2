using System.Collections.Generic;
using UnityEngine;

// Kopan yerin modeli: yırtık deri, yağ, lif lif kas ve kırık kemik. Modeller Resources/Combat/Kopma içinde
// birim yarıçapta durur (A gövdede kalan uç, B kopan parçanın ucu); koparken kesiğin gerçek kenarına oturtulur.
// Model +z yönünde dışarı bakar, +y bedenin önüdür.
public static class SeveredStump
{
    // Modelin yan duvarı bu kadar içeri iner; içe aktarmanın ölçeği buradan bulunur
    private const float WallDepth = 1.2f;
    private const int Bins = 48;
    private const int MinRim = 12;

    private class Template
    {
        public Vector3[] Vertices;
        public Vector3[] Normals;
        public Vector4[] Tangents;
        public Vector2[] Uvs;
        public int[] Triangles;
    }

    private static readonly Dictionary<string, Template> templates = new Dictionary<string, Template>();
    private static readonly string[] names = { "UstKol", "OnKol", "Uyluk", "Baldir", "Boyun" };

    // İlk kopmada takılmasın diye düşman kurulurken okunur
    public static void Preload()
    {
        foreach (string name in names)
        {
            Load(name + "A");
            Load(name + "B");
        }
    }

    public static string NameOf(HumanBodyBones bone)
    {
        switch (bone)
        {
            case HumanBodyBones.LeftUpperArm:
            case HumanBodyBones.RightUpperArm: return "UstKol";
            case HumanBodyBones.LeftLowerArm:
            case HumanBodyBones.RightLowerArm: return "OnKol";
            case HumanBodyBones.LeftUpperLeg:
            case HumanBodyBones.RightUpperLeg: return "Uyluk";
            case HumanBodyBones.LeftLowerLeg:
            case HumanBodyBones.RightLowerLeg: return "Baldir";
            default: return "Boyun";
        }
    }

    private static Template Load(string name)
    {
        if (templates.TryGetValue(name, out Template template))
            return template;
        var model = Resources.Load<GameObject>("Combat/Kopma/" + name);
        MeshFilter filter = model != null ? model.GetComponentInChildren<MeshFilter>() : null;
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null || !mesh.isReadable)
        {
            Debug.LogWarning("Kopma modeli okunamadı: " + name);
            templates.Add(name, null);
            return null;
        }
        template = new Template
        {
            Vertices = mesh.vertices,
            Normals = mesh.normals,
            Tangents = mesh.tangents,
            Uvs = mesh.uv,
            Triangles = mesh.triangles,
        };
        float deepest = 0.0001f;
        foreach (Vector3 vertex in template.Vertices)
            deepest = Mathf.Max(deepest, -vertex.z);
        for (int i = 0; i < template.Vertices.Length; i++)
            template.Vertices[i] *= WallDepth / deepest;
        templates.Add(name, template);
        return template;
    }

    // Kesiğin kenarı: merkezden her yöne uzaklığı ve yüksekliği
    public class Contour
    {
        public readonly float[] Radius = new float[Bins];
        public readonly float[] Height = new float[Bins];
        public float Mean;
        public bool IsCloth;
    }

    // rim: kenar noktaları (metre), merkez kemiğin üstünde, z dışarı. Kumaşsa et onun içinde kalır; altında deri modeli yoktur.
    public static Contour Measure(List<Vector3> rim, bool isCloth)
    {
        if (rim.Count < MinRim)
            return null;
        var contour = new Contour { IsCloth = isCloth };
        var counts = new int[Bins];
        foreach (Vector3 point in rim)
        {
            int bin = Mathf.FloorToInt((Mathf.Atan2(point.y, point.x) / (2f * Mathf.PI) + 1f) * Bins) % Bins;
            contour.Radius[bin] += new Vector2(point.x, point.y).magnitude;
            contour.Height[bin] += point.z;
            counts[bin]++;
        }
        int filled = 0;
        for (int i = 0; i < Bins; i++)
        {
            if (counts[i] == 0)
                continue;
            filled++;
            contour.Radius[i] *= (isCloth ? 0.86f : 1f) / counts[i];
            contour.Height[i] = isCloth ? 0f : contour.Height[i] / counts[i];
        }
        // Yarım bir halka (dikişin ucu gibi) kesik sayılmaz
        if (filled < Bins / 4)
            return null;
        for (int i = 0; i < Bins; i++)
        {
            if (counts[i] > 0)
                continue;
            int before = 1;
            int after = 1;
            while (counts[(i - before + Bins) % Bins] == 0)
                before++;
            while (counts[(i + after) % Bins] == 0)
                after++;
            float t = before / (float)(before + after);
            int from = (i - before + Bins) % Bins;
            int to = (i + after) % Bins;
            contour.Radius[i] = Mathf.Lerp(contour.Radius[from], contour.Radius[to], t);
            contour.Height[i] = Mathf.Lerp(contour.Height[from], contour.Height[to], t);
        }
        foreach (float radius in contour.Radius)
            contour.Mean += radius / Bins;
        return contour;
    }

    // Modeli kenara oturtur. isPiece: kopan parçanın ucu (y ekseninde ters döner)
    public static Mesh Build(HumanBodyBones bone, Contour contour, bool isPiece)
    {
        Template template = Load(NameOf(bone) + (isPiece ? "B" : "A"));
        if (template == null)
            return null;
        float flip = isPiece ? -1f : 1f;
        int count = template.Vertices.Length;
        var vertices = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            Vector3 v = template.Vertices[i];
            float reach = Mathf.Sqrt(v.x * v.x + v.y * v.y);
            float place = (Mathf.Atan2(v.y, v.x * flip) / (2f * Mathf.PI) + 1f) * Bins - 0.5f;
            int bin = Mathf.FloorToInt(place);
            float t = place - bin;
            float radius = Mathf.Lerp(contour.Radius[bin % Bins], contour.Radius[(bin + 1) % Bins], t);
            float height = Mathf.Lerp(contour.Height[bin % Bins], contour.Height[(bin + 1) % Bins], t) * flip;
            // Kemik yuvarlak kalır, dışa doğru etler kesiğin biçimini alır
            radius = Mathf.Lerp(contour.Mean, radius, Mathf.SmoothStep(0f, 1f, (reach - 0.3f) / 0.6f));
            height *= Mathf.SmoothStep(0f, 1f, (reach - 0.45f) / 0.5f);
            if (v.z < -0.1f && reach > 0.9f)
            {
                // Duvar derinin altında gizlenir; uzuv incelirken dışarı taşmasın
                float depth = Mathf.Min(1f, (-0.1f - v.z) / WallDepth);
                radius *= 1f - depth * (contour.IsCloth ? 0.22f : 0.14f);
                if (!contour.IsCloth)
                    v.z = -0.1f + (v.z + 0.1f) * 0.2f;
            }
            vertices[i] = new Vector3(v.x * radius, v.y * radius, v.z * contour.Mean + height);
        }
        var mesh = new Mesh { name = "Stump" };
        mesh.vertices = vertices;
        mesh.normals = template.Normals;
        mesh.tangents = template.Tangents;
        mesh.uv = template.Uvs;
        mesh.SetTriangles(template.Triangles, 0, true);
        return mesh;
    }
}
