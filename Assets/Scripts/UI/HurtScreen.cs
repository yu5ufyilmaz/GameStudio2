using DotGalacticos.Melee;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

// Yumruk yiyince ekranda ve kulakta olanlar: darbenin geldiği kenarda kızarma, sıçrayan kan, ağır darbede
// gözün bir an kararması; sersemleyince solan renkler, boğulan sesler ve kulak çınlaması.
public class HurtScreen : MonoBehaviour
{
    private const float BloodStays = 1.4f;
    private const float BloodFades = 2.6f;

    private const float OpenEar = 22000f;
    private const float DazedEar = 750f;

    private class Stain
    {
        public RawImage Image;
        public float Age = float.PositiveInfinity;
        public float Strength;
        public Vector2 Place;
    }

    private readonly Stain[] stains = new Stain[4];
    private int nextStain;
    private int lastBlood = -1;
    private RawImage leftEdge;
    private RawImage rightEdge;
    private RawImage dark;
    private float leftGlow;
    private float rightGlow;
    private float darkness;
    private float shock;

    private Texture2D gradient;
    private VolumeProfile profile;
    private ChromaticAberration fringe;
    private LensDistortion bend;
    private ColorAdjustments colors;
    private Vignette tunnel;
    private Volume volume;

    private AudioSource ring;
    private AudioLowPassFilter ear;

    // Atlayışın ağır çekimi (0-1): sesler boğulur, kulak çınlamaz
    public float Muffle { get; set; }

    public static HurtScreen Create()
    {
        var screen = new GameObject("HurtScreen").AddComponent<HurtScreen>();
        screen.BuildCanvas();
        screen.BuildVolume();
        return screen;
    }

    // from: darbenin geldiği yan (1 sağ, -1 sol, 0 karşıdan). blood: 0 kan sıçramaz
    public void Hit(float from, float power, float blood)
    {
        float glow = Mathf.Clamp01(0.45f + 0.35f * power);
        if (from <= 0f)
            leftGlow = Mathf.Max(leftGlow, from < 0f ? glow : glow * 0.7f);
        if (from >= 0f)
            rightGlow = Mathf.Max(rightGlow, from > 0f ? glow : glow * 0.7f);
        shock = Mathf.Max(shock, Mathf.Clamp01(0.6f * power));
        if (blood > 0.6f)
            Splash(from, Mathf.Clamp01(0.35f + 0.35f * blood));
        if (blood > 1.4f)
            Blackout(0.75f);
    }

    // Göz bir an kararır
    public void Blackout(float amount)
    {
        darkness = Mathf.Max(darkness, amount);
    }

    public void Pulse()
    {
        shock = 1f;
        leftGlow = rightGlow = 1f;
    }

    // fury: öfkenin oranı; kenarlar kızarır, renkler sertleşir ve kalp gibi atar
    public void Tick(float dizzy, float fury, float deltaTime)
    {
        // İki vuruşlu kalp: güm-güm, ara
        float beatTime = Mathf.Repeat(Time.time * 1.9f, 1f);
        float beat = Mathf.Exp(-9f * beatTime) + 0.7f * Mathf.Exp(-9f * Mathf.Repeat(beatTime - 0.28f, 1f));
        if (fury > 0f)
        {
            float glow = fury * (0.3f + 0.22f * beat);
            leftGlow = Mathf.Max(leftGlow, glow);
            rightGlow = Mathf.Max(rightGlow, glow);
        }
        leftGlow = Fade(leftEdge, leftGlow, 2.6f * deltaTime, 0.8f);
        rightGlow = Fade(rightEdge, rightGlow, 2.6f * deltaTime, 0.8f);
        darkness = Fade(dark, darkness, 4.5f * deltaTime, 1f);
        shock = Mathf.MoveTowards(shock, 0f, 3.2f * deltaTime);

        foreach (Stain stain in stains)
        {
            stain.Age += deltaTime;
            float left = 1f - Mathf.Clamp01((stain.Age - BloodStays) / BloodFades);
            stain.Image.enabled = left > 0f;
            if (left <= 0f)
                continue;
            stain.Image.color = new Color(1f, 1f, 1f, stain.Strength * left);
            // Ağır ağır aşağı süzülür
            stain.Image.rectTransform.anchoredPosition = stain.Place + Vector2.down * (26f * (1f - Mathf.Exp(-0.8f * stain.Age)));
        }

        float daze = Mathf.SmoothStep(0f, 1f, dizzy);
        volume.enabled = daze > 0.001f || shock > 0f || fury > 0f;
        if (volume.enabled)
        {
            fringe.intensity.value = Mathf.Clamp01(shock * 0.8f + daze * 0.7f + fury * (0.12f + 0.12f * beat));
            bend.intensity.value = -0.22f * shock - 0.06f * daze * Mathf.Sin(Time.time * 1.6f);
            bend.scale.value = 1f + 0.05f * shock + 0.02f * daze;
            colors.saturation.value = -55f * daze - 22f * fury;
            colors.contrast.value = 16f * fury;
            colors.colorFilter.value = Color.Lerp(Color.white, new Color(1f, 0.8f, 0.74f), fury);
            tunnel.intensity.value = Mathf.Min(0.55f, 0.42f * daze + 0.18f * shock + fury * (0.24f + 0.06f * beat));
        }
        Listen(daze);
    }

    private void Splash(float from, float strength)
    {
        Texture2D[] bloods = MeleeSettings.Current.HurtBlood;
        if (bloods == null || bloods.Length == 0)
            return;
        // Aynı leke art arda gelmez
        int pick = Random.Range(0, bloods.Length);
        if (pick == lastBlood)
            pick = (pick + 1) % bloods.Length;
        lastBlood = pick;

        Stain stain = stains[nextStain];
        nextStain = (nextStain + 1) % stains.Length;
        stain.Age = 0f;
        stain.Strength = strength;
        // Kenarda kalır, ortayı ve düşmanı kapatmaz
        float side = from != 0f ? from : Random.value < 0.5f ? 1f : -1f;
        stain.Place = new Vector2(side * Random.Range(690f, 930f), Random.Range(-230f, 420f));
        stain.Image.texture = bloods[pick];
        stain.Image.rectTransform.sizeDelta = Vector2.one * Random.Range(560f, 820f);
        stain.Image.rectTransform.localScale = new Vector3(Random.value < 0.5f ? 1f : -1f, 1f, 1f);
    }

    // Sersemken dünya suyun altından gelir gibi duyulur
    private void Listen(float daze)
    {
        float muffle = Mathf.Max(daze, 0.55f * Muffle);
        if (ear == null)
        {
            if (muffle < 0.05f)
                return;
            AudioListener listener = FindFirstObjectByType<AudioListener>();
            if (listener == null)
                return;
            ear = listener.gameObject.AddComponent<AudioLowPassFilter>();
        }
        ear.enabled = muffle > 0.02f;
        ear.cutoffFrequency = OpenEar * Mathf.Pow(DazedEar / OpenEar, muffle);

        float loud = Mathf.InverseLerp(0.35f, 1f, daze) * 0.12f * MeleeSettings.Current.Volume * PlayerPrefs.GetFloat("SFXVolume", 1f);
        if (ring == null)
        {
            if (loud <= 0f || MeleeSettings.Current.HurtRing == null)
                return;
            ring = gameObject.AddComponent<AudioSource>();
            ring.clip = MeleeSettings.Current.HurtRing;
            ring.loop = true;
            ring.spatialBlend = 0f;
            ring.bypassListenerEffects = true;
            ring.volume = 0f;
            ring.Play();
        }
        ring.volume = Mathf.MoveTowards(ring.volume, loud, 0.25f * Time.deltaTime);
    }

    private static float Fade(RawImage image, float now, float step, float alpha)
    {
        now = Mathf.MoveTowards(now, 0f, step);
        image.enabled = now > 0.01f;
        Color color = image.color;
        color.a = alpha * now;
        image.color = color;
        return now;
    }

    private void BuildCanvas()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Öteki yazı ve çubukların altında kalır
        canvas.sortingOrder = -5;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        const int size = 64;
        gradient = new Texture2D(size, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < size; x++)
        {
            float fall = 1f - x / (size - 1f);
            gradient.SetPixel(x, 0, new Color(1f, 1f, 1f, fall * fall));
        }
        gradient.Apply();

        for (int i = 0; i < stains.Length; i++)
        {
            stains[i] = new Stain { Image = Layer("Blood", Color.white) };
            RectTransform rect = stains[i].Image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        }
        leftEdge = Edge(0f);
        rightEdge = Edge(1f);
        dark = Layer("Dark", Color.black);
        dark.rectTransform.anchorMin = Vector2.zero;
        dark.rectTransform.anchorMax = Vector2.one;
        dark.rectTransform.sizeDelta = Vector2.zero;
    }

    private RawImage Layer(string layerName, Color color)
    {
        var layer = new GameObject(layerName);
        layer.transform.SetParent(transform, false);
        RawImage image = layer.AddComponent<RawImage>();
        image.color = color;
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    private RawImage Edge(float side)
    {
        RawImage edge = Layer("Edge", new Color(0.2f, 0.005f, 0.005f));
        edge.texture = gradient;
        RectTransform rect = edge.rectTransform;
        rect.anchorMin = new Vector2(side, 0f);
        rect.anchorMax = new Vector2(side, 1f);
        // Sağdaki, soldakinin aynasıdır
        rect.pivot = new Vector2(0f, 0.5f);
        rect.localScale = new Vector3(side > 0f ? -1f : 1f, 1f, 1f);
        rect.sizeDelta = new Vector2(480f, 0f);
        rect.anchoredPosition = Vector2.zero;
        return edge;
    }

    private void BuildVolume()
    {
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        fringe = profile.Add<ChromaticAberration>();
        fringe.intensity.overrideState = true;
        bend = profile.Add<LensDistortion>();
        bend.intensity.overrideState = true;
        bend.scale.overrideState = true;
        colors = profile.Add<ColorAdjustments>();
        colors.saturation.overrideState = true;
        colors.contrast.overrideState = true;
        colors.colorFilter.overrideState = true;
        tunnel = profile.Add<Vignette>();
        tunnel.intensity.overrideState = true;
        volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 50f;
        volume.sharedProfile = profile;
        volume.enabled = false;
    }

    private void OnDestroy()
    {
        if (ear != null)
            Destroy(ear);
        foreach (VolumeComponent effect in profile.components)
            Destroy(effect);
        Destroy(profile);
        Destroy(gradient);
    }
}
