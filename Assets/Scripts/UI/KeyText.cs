using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// "[E] Open" gibi yazıları tuş resmiyle çizer: köşeli parantezin içi tuş olur.
// Birkaç ipucu yan yana verilecekse aralarında en az üç boşluk olur.
public class KeyText : MonoBehaviour
{
    private class Piece
    {
        public RectTransform Root;
        public Image Back;
        public Image Frame;
        public TextMeshProUGUI Label;
    }

    private const float KeyPadding = 24f;
    private const float Gap = 10f;
    private const float WideGap = 40f;
    private static readonly Regex Keys = new Regex(@"\[([^\]]+)\]");

    private readonly List<Piece> pieces = new List<Piece>();
    private RectTransform rect;
    private RectTransform backing;
    private string shown = string.Empty;
    private int used;
    private float width;
    private float height;
    private bool isCentered;

    public static KeyText Create(Transform parent, string objectName, Vector2 anchor, Vector2 position, float height, bool isCentered)
    {
        var pivot = new Vector2(isCentered ? 0.5f : 0f, 0.5f);
        RectTransform rect = UiKit.Box(parent, objectName, anchor, pivot, position, new Vector2(0f, height));
        var text = rect.gameObject.AddComponent<KeyText>();
        text.rect = rect;
        text.height = height;
        text.isCentered = isCentered;
        if (isCentered)
        {
            // Aydınlık yerde de okunsun
            text.backing = UiKit.Box(rect, "Backing", UiKit.Center, UiKit.Center, Vector2.zero, Vector2.zero);
            UiKit.Picture(text.backing, UiKit.Load("soft_spot"), new Color(0f, 0f, 0f, 0.6f));
        }
        return text;
    }

    // Boş metin yazıyı gizler
    public void Show(string text)
    {
        bool isVisible = !string.IsNullOrEmpty(text);
        if (gameObject.activeSelf != isVisible)
            gameObject.SetActive(isVisible);
        if (!isVisible || shown == text)
            return;

        shown = text;
        used = 0;
        width = 0f;
        int from = 0;
        foreach (Match key in Keys.Matches(text))
        {
            Words(text.Substring(from, key.Index - from));
            Place(key.Groups[1].Value, true);
            from = key.Index + key.Length;
        }
        Words(text.Substring(from));
        for (int i = used; i < pieces.Count; i++)
            pieces[i].Root.gameObject.SetActive(false);

        rect.sizeDelta = new Vector2(width, height);
        if (isCentered)
            backing.sizeDelta = new Vector2(width + 260f, height * 3.2f);
    }

    private void Words(string text)
    {
        foreach (string part in Regex.Split(text, @"\s{3,}"))
        {
            string words = part.Trim();
            if (words.Length > 0)
                Place(words, false);
        }
        // Sondaki uzun boşluk, sıradaki ipucunu ayırır
        if (text.Length > 0 && text.EndsWith("   "))
            width += WideGap - Gap;
    }

    private void Place(string text, bool isKey)
    {
        Piece piece = Take();
        piece.Label.text = text;
        piece.Label.fontSize = height * (isKey ? 0.62f : 0.72f);
        piece.Label.color = isKey ? UiKit.Bone : UiKit.Fade(UiKit.Bone, 0.92f);
        piece.Back.enabled = isKey;
        piece.Frame.enabled = isKey;
        float size = piece.Label.GetPreferredValues(text).x;
        if (isKey)
            size = Mathf.Max(height, size + KeyPadding);
        if (used > 1)
            width += Gap;
        piece.Root.sizeDelta = new Vector2(size, height);
        piece.Root.anchoredPosition = new Vector2(width, 0f);
        width += size;
    }

    private Piece Take()
    {
        if (used == pieces.Count)
        {
            var piece = new Piece();
            piece.Root = UiKit.Box(transform, "Piece", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            piece.Back = UiKit.Picture(Fill(piece.Root, "Back"), UiKit.Load("key_back"), new Color(0f, 0f, 0f, 0.65f));
            piece.Back.type = Image.Type.Sliced;
            piece.Frame = UiKit.Picture(Fill(piece.Root, "Frame"), UiKit.Load("key_frame"), UiKit.Bone);
            piece.Frame.type = Image.Type.Sliced;
            piece.Label = UiKit.Text(Fill(piece.Root, "Label"), UiKit.BodyFont, height, UiKit.Bone, TextAlignmentOptions.Center);
            pieces.Add(piece);
        }
        Piece taken = pieces[used];
        taken.Root.gameObject.SetActive(true);
        used++;
        return taken;
    }

    private static RectTransform Fill(Transform parent, string childName)
    {
        return UiKit.Stretch(UiKit.Box(parent, childName, UiKit.Center, UiKit.Center, Vector2.zero, Vector2.zero));
    }
}
