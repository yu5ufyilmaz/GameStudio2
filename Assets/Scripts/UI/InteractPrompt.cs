using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Bakılan kapı ya da ceset için ekranın ortasının altında "[E] Open" yazısı gösterir.
public class InteractPrompt : MonoBehaviour
{
    private TextMeshProUGUI label;

    public static InteractPrompt Create()
    {
        var root = new GameObject("InteractPrompt");
        var prompt = root.AddComponent<InteractPrompt>();
        prompt.Build();
        root.SetActive(false);
        return prompt;
    }

    // Boş metin yazıyı gizler.
    public void Show(string text)
    {
        bool visible = !string.IsNullOrEmpty(text);
        if (visible && label.text != text)
            label.text = text;
        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
    }

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;

        var child = new GameObject("Label");
        child.transform.SetParent(transform, false);
        label = child.AddComponent<TextMeshProUGUI>();
        label.fontSize = 30f;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.rectTransform.sizeDelta = new Vector2(1100f, 60f);
        label.rectTransform.anchoredPosition = new Vector2(0f, -140f);
    }
}
