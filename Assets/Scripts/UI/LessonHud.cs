using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Eğitim yazısı: üstte tuşlar, altında işin inceliği ve ne kadarının yapıldığını gösteren çizgi.
// İlk kullanıldığında kendini kurar.
public class LessonHud : MonoBehaviour
{
    private const float BarWidth = 320f;

    private static LessonHud instance;

    private KeyText keys;
    private TextMeshProUGUI tip;
    private TextMeshProUGUI cue;
    private float cueUntil;
    private Image back;
    private Image fill;
    private float share;
    private float shownShare;
    private bool isVisible;
    private float alpha;

    public static LessonHud Get()
    {
        if (instance == null)
        {
            var root = new GameObject("LessonHud");
            UiKit.MakeCanvas(root, 6, false);
            instance = root.AddComponent<LessonHud>();
            instance.Build();
        }
        return instance;
    }

    private void Build()
    {
        var top = new Vector2(0.5f, 1f);
        keys = KeyText.Create(transform, "Keys", top, new Vector2(0f, -190f), 58f, true);
        keys.Show(null);
        tip = UiKit.Text(
            UiKit.Box(transform, "Tip", top, UiKit.Center, new Vector2(0f, -246f), new Vector2(1700f, 40f)),
            UiKit.BodyFont, 32f, Color.clear, TextAlignmentOptions.Center);
        cue = UiKit.Text(
            UiKit.Box(transform, "Cue", UiKit.Center, UiKit.Center, new Vector2(0f, 150f), new Vector2(600f, 90f)),
            UiKit.TitleFont, 76f, Color.clear, TextAlignmentOptions.Center);
        cue.text = "NOW";
        var size = new Vector2(BarWidth, 10f);
        var left = new Vector2(0f, 0.5f);
        var spot = new Vector2(-BarWidth * 0.5f, -282f);
        back = UiKit.Picture(UiKit.Box(transform, "Back", top, left, spot, size), null, Color.clear);
        fill = UiKit.Bar(UiKit.Box(transform, "Fill", top, left, spot, size), UiKit.Load("brush_bar"), Color.clear);
    }

    public void Show(string keyLine, string tipLine)
    {
        keys.Show(keyLine);
        tip.text = tipLine;
        tip.color = Color.clear;
        share = shownShare = 0f;
        isVisible = true;
    }

    // 0-1
    public void Fill(float amount)
    {
        share = Mathf.Clamp01(amount);
    }

    // Tuşa basılacak anı gösterir; çağrıldığı sürece görünür
    public void Cue()
    {
        cueUntil = Time.time + 0.08f;
    }

    public void Praise()
    {
        share = 1f;
        isVisible = true;
        keys.Show("Good");
        tip.text = string.Empty;
    }

    public void Hide()
    {
        keys.Show(null);
        isVisible = false;
    }

    private void Update()
    {
        alpha = Mathf.MoveTowards(alpha, isVisible ? 1f : 0f, Time.unscaledDeltaTime * 5f);
        shownShare = Mathf.MoveTowards(shownShare, share, Time.unscaledDeltaTime * 3f);
        tip.color = UiKit.Fade(UiKit.Bone, 0.9f * alpha);
        float shown = isVisible && Time.time < cueUntil ? 1f : 0f;
        cue.color = UiKit.Fade(UiKit.Ember, Mathf.MoveTowards(cue.color.a, shown, Time.unscaledDeltaTime * 14f));
        back.color = new Color(0f, 0f, 0f, 0.55f * alpha);
        fill.color = UiKit.Fade(UiKit.Ember, alpha);
        fill.fillAmount = shownShare;
    }
}
