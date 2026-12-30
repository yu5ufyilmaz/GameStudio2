using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Arayüzün ortak dili: renkler, yazı tipleri ve kodla kurulan parçalar.
// Resimler ve yazı tipleri Resources/UI klasöründedir; resimler beyazdır, rengi buradan alır.
public static class UiKit
{
    public static readonly Color Bone = new Color(0.91f, 0.88f, 0.82f);
    public static readonly Color Ash = new Color(0.60f, 0.57f, 0.53f);
    public static readonly Color Blood = new Color(0.64f, 0.05f, 0.035f);
    public static readonly Color Ember = new Color(0.90f, 0.17f, 0.09f);
    public static readonly Color DriedBlood = new Color(0.33f, 0.015f, 0.01f);

    public static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
    private static TMP_FontAsset titleFont;
    private static TMP_FontAsset bodyFont;
    private static Sprite shade;

    // Kartlardaki yazıya yakın gotik yazı: başlıklar ve menü satırları
    public static TMP_FontAsset TitleFont
    {
        get
        {
            if (titleFont == null)
                titleFont = LoadFont("SinsTitle");
            return titleFont;
        }
    }

    // Sayılar, tuşlar ve kısa bilgiler
    public static TMP_FontAsset BodyFont
    {
        get
        {
            if (bodyFont == null)
                bodyFont = LoadFont("Bebas-Regular");
            return bodyFont;
        }
    }

    private static TMP_FontAsset LoadFont(string fileName)
    {
        Font font = Resources.Load<Font>("UI/" + fileName);
        TMP_FontAsset asset = font != null ? TMP_FontAsset.CreateFontAsset(font) : null;
        return asset != null ? asset : TMP_Settings.defaultFontAsset;
    }

    public static Sprite Load(string spriteName)
    {
        if (!Sprites.TryGetValue(spriteName, out Sprite sprite) || sprite == null)
        {
            sprite = Resources.Load<Sprite>("UI/" + spriteName);
            Sprites[spriteName] = sprite;
        }
        return sprite;
    }

    // Soldan sağa sönen beyaz geçiş
    public static Sprite Shade
    {
        get
        {
            if (shade == null)
            {
                const int size = 64;
                var texture = new Texture2D(size, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int x = 0; x < size; x++)
                {
                    float fall = 1f - x / (size - 1f);
                    texture.SetPixel(x, 0, new Color(1f, 1f, 1f, fall * fall));
                }
                texture.Apply();
                shade = Sprite.Create(texture, new Rect(0f, 0f, size, 1f), Center);
            }
            return shade;
        }
    }

    public static Color Fade(Color color, float alpha)
    {
        return new Color(color.r, color.g, color.b, alpha);
    }

    public static Canvas MakeCanvas(GameObject root, int order, bool isClickable)
    {
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        if (isClickable)
            root.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    public static RectTransform Box(Transform parent, string boxName, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(boxName, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    // Üst nesnenin tamamını kaplar
    public static RectTransform Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        rect.anchoredPosition = Vector2.zero;
        return rect;
    }

    // Resim verilmezse düz dikdörtgen olur
    public static Image Picture(RectTransform rect, Sprite sprite, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    public static Image Bar(RectTransform rect, Sprite sprite, Color color)
    {
        Image image = Picture(rect, sprite, color);
        image.type = Image.Type.Filled;
        image.fillMethod = Image.FillMethod.Horizontal;
        image.fillOrigin = (int)Image.OriginHorizontal.Left;
        return image;
    }

    public static TextMeshProUGUI Text(RectTransform rect, TMP_FontAsset font, float size, Color color, TextAlignmentOptions alignment)
    {
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.raycastTarget = false;
        return label;
    }
}
