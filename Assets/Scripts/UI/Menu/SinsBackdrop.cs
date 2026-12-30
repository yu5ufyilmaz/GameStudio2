using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Tab'a basınca günah kartlarının arkasında duran perde: başlık ve altı günahın mührü.
// Yenilen günahın mührü kızarır.
public class SinsBackdrop : MonoBehaviour
{
    // SinMenu'deki kart sırası
    private static readonly string[] Names = { "Pride", "Gluttony", "Sloth", "Envy", "Greed", "Lust" };

    private readonly Image[] seals = new Image[6];
    private readonly TextMeshProUGUI[] labels = new TextMeshProUGUI[6];
    private TextMeshProUGUI count;

    // Kartların tuvalinin hemen altında çizilir
    public static SinsBackdrop Create(int cardsOrder)
    {
        var backdrop = new GameObject("SinsBackdrop").AddComponent<SinsBackdrop>();
        backdrop.Build(cardsOrder - 1);
        backdrop.gameObject.SetActive(false);
        return backdrop;
    }

    public void Show(System.Func<int, bool> isDefeated)
    {
        gameObject.SetActive(true);
        int defeated = 0;
        for (int i = 0; i < seals.Length; i++)
        {
            bool isDone = isDefeated(i);
            defeated += isDone ? 1 : 0;
            seals[i].color = isDone ? UiKit.Ember : UiKit.Fade(UiKit.Bone, 0.16f);
            labels[i].color = UiKit.Fade(UiKit.Bone, isDone ? 0.95f : 0.35f);
        }
        count.text = defeated + " / " + seals.Length;
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    private void Build(int order)
    {
        UiKit.MakeCanvas(gameObject, order, false);
        UiKit.Picture(
            UiKit.Stretch(UiKit.Box(transform, "Dark", UiKit.Center, UiKit.Center, Vector2.zero, Vector2.zero)), null, new Color(0.02f, 0.012f, 0.01f, 0.86f));
        var top = new Vector2(0.5f, 1f);
        UiKit.Text(
            UiKit.Box(transform, "Title", top, top, new Vector2(0f, -44f), new Vector2(900f, 130f)), UiKit.TitleFont, 112f, UiKit.Bone, TextAlignmentOptions.Center)
            .text = "Sins";
        count = UiKit.Text(
            UiKit.Box(transform, "Count", top, top, new Vector2(0f, -170f), new Vector2(400f, 44f)), UiKit.BodyFont, 36f, UiKit.Ash, TextAlignmentOptions.Center);
        for (int i = 0; i < seals.Length; i++)
        {
            float x = (i - 2.5f) * 170f;
            seals[i] = UiKit.Picture(
                UiKit.Box(transform, Names[i], top, UiKit.Center, new Vector2(x, -290f), new Vector2(104f, 104f)), UiKit.Load("sin_" + Names[i].ToLowerInvariant()), UiKit.Bone);
            labels[i] = UiKit.Text(
                UiKit.Box(transform, Names[i] + " Name", top, UiKit.Center, new Vector2(x, -372f), new Vector2(170f, 40f)), UiKit.TitleFont, 32f, UiKit.Bone, TextAlignmentOptions.Center);
            labels[i].text = Names[i];
        }
        KeyText.Create(transform, "Close", new Vector2(0.5f, 0f), new Vector2(0f, 46f), 34f, true).Show("[Tab] Close");
    }
}
