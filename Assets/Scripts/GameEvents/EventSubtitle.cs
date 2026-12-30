using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DotGalacticos.Events
{
    // Ekranın altındaki tek satırlık altyazı; ilk kullanıldığında kendini kurar
    public class EventSubtitle : MonoBehaviour
    {
        private const float FadeTime = 0.25f;

        private static EventSubtitle instance;

        private TextMeshProUGUI label;
        private float hideAt;
        private float alpha;

        public static void Show(string text, float seconds)
        {
            if (string.IsNullOrEmpty(text))
                return;
            if (instance == null)
            {
                instance = new GameObject("EventSubtitle").AddComponent<EventSubtitle>();
                instance.Build();
            }
            instance.label.text = text;
            instance.hideAt = Time.time + seconds;
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 6;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            var child = new GameObject("Label");
            child.transform.SetParent(transform, false);
            label = child.AddComponent<TextMeshProUGUI>();
            label.fontSize = 34f;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.color = new Color(1f, 1f, 1f, 0f);
            label.rectTransform.sizeDelta = new Vector2(1300f, 120f);
            label.rectTransform.anchoredPosition = new Vector2(0f, -360f);
        }

        private void Update()
        {
            alpha = Mathf.MoveTowards(alpha, Time.time < hideAt ? 1f : 0f, Time.deltaTime / FadeTime);
            label.color = new Color(1f, 1f, 1f, alpha);
        }
    }
}
