using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Kan borcunun göstergesi: üstte adı olan düşmanlar, borçluların başında taşıdıkları kan, geri alınınca kısa bir yazı.
public class BloodDebtHud : MonoBehaviour
{
    private const int MarkCount = 8;
    private const float MarkRange = 32f;
    private const float NoticeTime = 2.2f;

    // Default, Obstacle, Ground
    private const int WallMask = (1 << 0) | (1 << 7) | (1 << 8);

    private class Mark
    {
        public RectTransform Root;
        public Image Icon;
        public TextMeshProUGUI Label;
    }

    private readonly Dictionary<string, TextMeshProUGUI> names = new Dictionary<string, TextMeshProUGUI>();
    private readonly Dictionary<string, GameObject> lines = new Dictionary<string, GameObject>();
    private readonly List<Mark> marks = new List<Mark>();
    private BloodDebt debt;
    private Camera eye;
    private TextMeshProUGUI notice;
    private TextMeshProUGUI saved;
    private float savedUntil;
    private Color noticeColor;
    private float noticeUntil;

    public static BloodDebtHud Create(BloodDebt debt, List<string> titles)
    {
        var root = new GameObject("Blood Debt Hud");
        UiKit.MakeCanvas(root, 4, false);
        var hud = root.AddComponent<BloodDebtHud>();
        hud.debt = debt;
        hud.Build(titles);
        return hud;
    }

    private void Build(List<string> titles)
    {
        var top = new Vector2(0.5f, 1f);
        const float width = 190f;
        for (int i = 0; i < titles.Count; i++)
        {
            var spot = new Vector2((i - (titles.Count - 1) * 0.5f) * width, -34f);
            RectTransform box = UiKit.Box(transform, titles[i], top, top, spot, new Vector2(width, 40f));
            names[titles[i]] = UiKit.Text(box, UiKit.TitleFont, 30f, UiKit.Fade(UiKit.Bone, 0.85f), TextAlignmentOptions.Center);
            names[titles[i]].text = titles[i];
            RectTransform line = UiKit.Box(box, "Line", UiKit.Center, UiKit.Center, Vector2.zero, new Vector2(width * 0.72f, 9f));
            UiKit.Picture(line, UiKit.Load("brush_bar"), UiKit.Blood);
            lines[titles[i]] = line.gameObject;
            line.gameObject.SetActive(false);
        }

        for (int i = 0; i < MarkCount; i++)
        {
            var mark = new Mark { Root = UiKit.Box(transform, "Mark", Vector2.zero, UiKit.Center, Vector2.zero, new Vector2(40f, 40f)) };
            mark.Icon = UiKit.Picture(
                UiKit.Box(mark.Root, "Icon", UiKit.Center, UiKit.Center, Vector2.zero, new Vector2(34f, 34f)), UiKit.Load("sin_wrath"), UiKit.Ember);
            mark.Label = UiKit.Text(
                UiKit.Box(mark.Root, "Label", UiKit.Center, UiKit.Center, new Vector2(0f, 32f), new Vector2(220f, 34f)),
                UiKit.BodyFont, 28f, UiKit.Bone, TextAlignmentOptions.Center);
            mark.Root.gameObject.SetActive(false);
            marks.Add(mark);
        }

        notice = UiKit.Text(
            UiKit.Box(transform, "Notice", UiKit.Center, UiKit.Center, new Vector2(0f, -235f), new Vector2(900f, 60f)),
            UiKit.BodyFont, 44f, Color.clear, TextAlignmentOptions.Center);
        saved = UiKit.Text(
            UiKit.Box(transform, "Checkpoint", top, top, new Vector2(0f, -88f), new Vector2(400f, 36f)),
            UiKit.BodyFont, 26f, Color.clear, TextAlignmentOptions.Center);
        saved.text = "Checkpoint";
    }

    // Borcunu ödeyenin adı çizilir
    public void Strike(string title)
    {
        if (!names.TryGetValue(title, out TextMeshProUGUI label))
            return;
        label.color = UiKit.Fade(UiKit.Ash, 0.55f);
        lines[title].SetActive(true);
    }

    public void ShowSaved()
    {
        savedUntil = Time.time + NoticeTime;
    }

    public void Notice(string text, bool isStrong)
    {
        notice.text = text;
        noticeColor = isStrong ? UiKit.Ember : UiKit.Ash;
        noticeUntil = Time.time + NoticeTime;
    }

    private void LateUpdate()
    {
        notice.color = UiKit.Fade(noticeColor, Mathf.Clamp01((noticeUntil - Time.time) / 0.6f));
        saved.color = UiKit.Fade(UiKit.Bone, 0.8f * Mathf.Clamp01((savedUntil - Time.time) / 0.6f));

        if (eye == null)
            eye = Camera.main;
        int shown = 0;
        if (eye != null)
            foreach (BloodDebt.Debtor debtor in debt.Debtors)
            {
                if (shown == MarkCount)
                    break;
                if (Place(marks[shown], debtor))
                    shown++;
            }
        for (int i = 0; i < MarkCount; i++)
            marks[i].Root.gameObject.SetActive(i < shown);
    }

    private bool Place(Mark mark, BloodDebt.Debtor debtor)
    {
        if (debtor.Enemy == null || debtor.Body == null || !debtor.Body.IsReady || debtor.Owed <= 0 && !debtor.IsNamed)
            return false;
        Vector3 head = debtor.Body.HeadPoint;
        Vector3 from = eye.transform.position;
        if ((head - from).sqrMagnitude > MarkRange * MarkRange)
            return false;
        Vector3 screen = eye.WorldToScreenPoint(head + Vector3.up * 0.38f);
        if (screen.z <= 0.2f)
            return false;

        // Duvar arkasındaki borçlu da görünür, ama silik: kanın nereye gittiğini oyuncu bilir
        bool isHidden = Physics.Linecast(from, head, WallMask, QueryTriggerInteraction.Ignore);
        float alpha = isHidden ? 0.35f : 1f;
        mark.Root.position = new Vector3(screen.x, screen.y, 0f);
        mark.Icon.color = UiKit.Fade(debtor.Owed > 0 ? UiKit.Ember : UiKit.Bone, alpha);
        mark.Label.color = UiKit.Fade(debtor.Owed > 0 ? UiKit.Ember : UiKit.Bone, alpha);
        mark.Label.text = debtor.IsNamed ? debtor.Owed > 0 ? $"{debtor.Title}  {debtor.Owed}" : debtor.Title : debtor.Owed.ToString();
        return true;
    }
}
