using UnityEngine;
using UnityEngine.UI;

// Yakın dövüşün ekrandaki işaretleri: vuruşun geleceği kenarın kızarması ve kısa tuş ipuçları.
public class MeleeHud : MonoBehaviour
{
    private const float EdgeWidth = 340f;
    private static readonly Color EdgeColor = new Color(0.45f, 0.02f, 0.01f);

    private Image leftEdge;
    private Image rightEdge;
    private KeyText label;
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
        label.Show(text);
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
        UiKit.MakeCanvas(gameObject, 4, false);
        leftEdge = Edge("Left", 0f);
        rightEdge = Edge("Right", 1f);

        label = KeyText.Create(transform, "Hint", UiKit.Center, new Vector2(0f, -215f), 40f, true);
        label.Show(null);
    }

    private GameObject Child(string childName)
    {
        var child = new GameObject(childName);
        child.transform.SetParent(transform, false);
        return child;
    }

    private Image Edge(string edgeName, float side)
    {
        Image edge = Child(edgeName).AddComponent<Image>();
        edge.sprite = UiKit.Shade;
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
