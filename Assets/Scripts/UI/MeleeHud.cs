using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Yakın dövüşün ekrandaki işaretleri: vuruşun geleceği kenarın kızarması ve kısa tuş ipuçları.
public class MeleeHud : MonoBehaviour
{
    private const float EdgeWidth = 340f;
    private static readonly Color EdgeColor = new Color(0.45f, 0.02f, 0.01f);

    private Image leftEdge;
    private Image rightEdge;
    private TextMeshProUGUI label;
    private float left;
    private float right;

    public static MeleeHud Create()
    {
        var hud = new GameObject("MeleeHud").AddComponent<MeleeHud>();
        hud.Build();
        return hud;
    }

    // 0 yok, 1 vuruş değmek üzere
    public void ShowThreat(float onLeft, float onRight)
    {
        left = Fade(leftEdge, left, onLeft);
        right = Fade(rightEdge, right, onRight);
    }

    // Boş metin yazıyı gizler
    public void ShowHint(string text)
    {
        bool isVisible = !string.IsNullOrEmpty(text);
        if (isVisible && label.text != text)
            label.text = text;
        if (label.enabled != isVisible)
            label.enabled = isVisible;
    }

    private static float Fade(Image edge, float now, float goal)
    {
        now = Mathf.MoveTowards(now, goal, (goal > now ? 9f : 4f) * Time.deltaTime);
        edge.enabled = now > 0.01f;
        edge.color = new Color(EdgeColor.r, EdgeColor.g, EdgeColor.b, 0.7f * now);
        return now;
    }

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 4;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;

        const int size = 64;
        var texture = new Texture2D(size, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < size; x++)
        {
            float fall = 1f - x / (size - 1f);
            texture.SetPixel(x, 0, new Color(1f, 1f, 1f, fall * fall));
        }
        texture.Apply();
        Sprite gradient = Sprite.Create(texture, new Rect(0f, 0f, size, 1f), new Vector2(0.5f, 0.5f));
        leftEdge = Edge("Left", gradient, 0f);
        rightEdge = Edge("Right", gradient, 1f);

        label = Child("Hint").AddComponent<TextMeshProUGUI>();
        label.fontSize = 28f;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.enabled = false;
        label.rectTransform.sizeDelta = new Vector2(1100f, 60f);
        label.rectTransform.anchoredPosition = new Vector2(0f, -200f);
    }

    private GameObject Child(string childName)
    {
        var child = new GameObject(childName);
        child.transform.SetParent(transform, false);
        return child;
    }

    private Image Edge(string edgeName, Sprite gradient, float side)
    {
        Image edge = Child(edgeName).AddComponent<Image>();
        edge.sprite = gradient;
        edge.raycastTarget = false;
        edge.enabled = false;
        RectTransform rect = edge.rectTransform;
        rect.anchorMin = new Vector2(side, 0f);
        rect.anchorMax = new Vector2(side, 1f);
        // Sağdaki, soldakinin aynasıdır
        rect.pivot = new Vector2(0f, 0.5f);
        rect.localScale = new Vector3(side > 0f ? -1f : 1f, 1f, 1f);
        rect.sizeDelta = new Vector2(EdgeWidth, 0f);
        rect.anchoredPosition = Vector2.zero;
        return edge;
    }
}
