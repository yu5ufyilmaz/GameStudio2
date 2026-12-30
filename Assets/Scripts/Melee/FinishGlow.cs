using UnityEngine;
using UnityEngine.Rendering;

namespace DotGalacticos.Melee
{
    // Düşman eldeyken kullanılabilecek infaz yerinin hafif parıltısı. Lavabo, ocak, ayna ve kancada eşyanın kendisi
    // ışır; kenar ve korkuluk boş bir nesne olduğu için üst kenarına ince bir ışık çizgisi konur.
    // Show çağrılmayınca kendiliğinden söner.
    public class FinishGlow : MonoBehaviour
    {
        private const float FadeIn = 0.35f;
        private const float FadeOut = 0.5f;

        // Son çağrıdan sonra bu kadar bekler (saniye)
        private const float Patience = 0.25f;

        // Parıltının nefes alması: saniyede bir turdan az, en sönük anında da görünür
        private const float PulseSpeed = 4.2f;
        private const float PulseLow = 0.6f;

        // Eşyanın kendi parıltısı ile kenar çizgisi (ekranda beyazın payı)
        private static readonly Color BodyLight = new Color(0.17f, 0.062f, 0.018f);
        private static readonly Color LineLight = new Color(0.75f, 0.28f, 0.08f);

        // Çizginin boyu ve kenardan iki yana eni (metre)
        private const float LineLength = 1.15f;
        private const float EdgeWidth = 0.13f;
        private const float RailWidth = 0.05f;

        private static readonly int EmissiveColor = Shader.PropertyToID("_EmissiveColor");
        private static readonly int ExposureWeight = Shader.PropertyToID("_EmissiveExposureWeight");
        private static Mesh lineMesh;

        private Renderer[] shown;
        private MaterialPropertyBlock block;
        private bool isLine;
        private float goal;
        private float strength;
        private float shownUntil;
        private float pulse;

        public static void Show(FinishSpot spot, float strength)
        {
            if (!spot.TryGetComponent(out FinishGlow glow))
                glow = spot.gameObject.AddComponent<FinishGlow>();
            glow.goal = strength;
            glow.shownUntil = Time.time + Patience;
            glow.enabled = true;
        }

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            FinishSpot spot = GetComponent<FinishSpot>();
            isLine = spot.Kind == FinishKind.Edge || spot.Kind == FinishKind.Railing;
            if (isLine)
                shown = new Renderer[] { MakeLine(spot.Kind == FinishKind.Edge ? EdgeWidth : RailWidth) };
            else
                // Hazır eşyada bu nesne, parçalarla yan yana durur; başka bir yere konmuşsa bütün oda parlamasın
                shown = System.Array.FindAll(
                    (transform.parent != null ? transform.parent : transform).GetComponentsInChildren<MeshRenderer>(true),
                    part => (part.bounds.center - transform.position).magnitude < 1.6f && part.bounds.size.magnitude < 3f);
        }

        private Renderer MakeLine(float width)
        {
            if (lineMesh == null)
                lineMesh = LineMesh();
            var line = new GameObject("Infaz Parıltısı");
            line.layer = LayerMask.NameToLayer("Ignore Raycast");
            line.transform.SetParent(transform, false);
            // Yüzeyle çakışıp titremesin
            line.transform.localPosition = new Vector3(0f, 0.006f, 0.006f);
            line.transform.localScale = new Vector3(LineLength, width, width);
            line.AddComponent<MeshFilter>().sharedMesh = lineMesh;
            MeshRenderer view = line.AddComponent<MeshRenderer>();
            view.sharedMaterial = Resources.Load<Material>("Melee/Finish/Glow");
            view.shadowCastingMode = ShadowCastingMode.Off;
            view.receiveShadows = false;
            view.enabled = false;
            return view;
        }

        // Kenardan içeriye yatan ve aşağıya inen iki yüz; ışık kenarda en parlak, uzaklaştıkça söner
        private static Mesh LineMesh()
        {
            return new Mesh
            {
                name = "Finish Glow Line",
                vertices = new[]
                {
                    new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(0.5f, 0f, -1f), new Vector3(-0.5f, 0f, -1f),
                    new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(0.5f, -1f, 0f), new Vector3(-0.5f, -1f, 0f),
                },
                normals = new[]
                {
                    Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                    Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
                },
                uv = new[]
                {
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 },
            };
        }

        private void Update()
        {
            float wanted = Time.time < shownUntil ? goal : 0f;
            strength = Mathf.MoveTowards(strength, wanted, Time.deltaTime / (wanted > strength ? FadeIn : FadeOut));
            if (strength <= 0f && wanted <= 0f)
            {
                enabled = false;
                return;
            }
            pulse += Time.deltaTime * PulseSpeed;
            float light = Mathf.SmoothStep(0f, 1f, strength) * Mathf.Lerp(PulseLow, 1f, 0.5f - 0.5f * Mathf.Cos(pulse));
            block.SetColor(EmissiveColor, (isLine ? LineLight : BodyLight) * light);
            // Karanlık bodrumda da aydınlık odada da aynı görünür
            block.SetFloat(ExposureWeight, 0f);
            foreach (Renderer part in shown)
            {
                if (part == null)
                    continue;
                part.SetPropertyBlock(block);
                if (isLine)
                    part.enabled = true;
            }
        }

        private void OnDisable()
        {
            strength = 0f;
            pulse = 0f;
            if (shown == null)
                return;
            foreach (Renderer part in shown)
            {
                if (part == null)
                    continue;
                part.SetPropertyBlock(null);
                if (isLine)
                    part.enabled = false;
            }
        }
    }
}
