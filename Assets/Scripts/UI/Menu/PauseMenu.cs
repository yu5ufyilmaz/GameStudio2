using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Duraklatma menüsü: devam, ayarlar, tuşlar, yeniden başlat, ana menü, çıkış.
// Açıp kapatan PauseGame'dir.
public class PauseMenu : MonoBehaviour
{
    private const float Left = 168f;
    private const float Top = -330f;

    // Oyunun tuşları değişince burası da değişmeli
    private static readonly string[,] Controls =
    {
        { "[W] [A] [S] [D]", "Move" },
        { "[Shift]", "Run" },
        { "[Ctrl]", "Crouch" },
        { "[Space]", "With a gun: slow motion leap" },
        { "[E]", "Open, search, pick up" },
        { "[1] [2]", "Gun, pistol" },
        { "[2]", "Again: one pistol or both" },
        { "[3]", "Empty hands" },
        { "[LMB] [RMB]", "Fire, aim" },
        { "[LMB] [RMB]", "Two pistols: fire left, right" },
        { "[R]", "Reload" },
        { "[G]", "Throw the gun" },
        { "[Tab]", "Sins" },
        { "[LMB] [RMB]", "Left, right punch" },
        { "[Hold LMB]", "Hook" },
        { "[V]", "Kick" },
        { "[Wheel Up]", "Shove" },
        { "[Space]", "Block" },
        { "[Space]", "Just before the hit: parry" },
        { "[Q]", "Grab" },
        { "[Q]", "While holding: throw" },
        { "[F]", "Execute" },
    };
    private const int FirstFistRow = 13;

    private CanvasGroup group;
    private TextMeshProUGUI title;
    private MenuPage main;
    private OptionsPage options;
    private GameObject controls;
    private MenuPage controlsBack;
    private Action resume;
    private bool isOpen;

    public static PauseMenu Create(Action resume)
    {
        var menu = new GameObject("PauseMenuUI").AddComponent<PauseMenu>();
        menu.resume = resume;
        menu.Build();
        menu.gameObject.SetActive(false);
        return menu;
    }

    public void Open()
    {
        isOpen = true;
        gameObject.SetActive(true);
        ShowMain();
    }

    public void Close()
    {
        if (!isOpen)
            return;
        isOpen = false;
        options.Close();
        group.blocksRaycasts = false;
        gameObject.SetActive(false);
        group.alpha = 0f;
    }

    // Esc: alt sayfadan ana sayfaya döner; ana sayfadaysa false döner ve menü kapanır
    public bool GoBack()
    {
        if (main.gameObject.activeSelf)
            return false;
        ShowMain();
        return true;
    }

    private void Update()
    {
        group.alpha = Mathf.MoveTowards(group.alpha, 1f, 9f * Time.unscaledDeltaTime);
    }

    public void ShowMain()
    {
        Switch("Paused");
        main.Open();
    }

    public void ShowOptions()
    {
        Switch("Options");
        options.Open();
    }

    public void ShowControls()
    {
        Switch("Controls");
        controls.SetActive(true);
        controlsBack.Open();
    }

    private void Switch(string newTitle)
    {
        title.text = newTitle;
        main.Close();
        options.Close();
        controls.SetActive(false);
        controlsBack.Close();
        group.blocksRaycasts = true;
    }

    private static void Leave(string sceneName)
    {
        // Zamanı yeni sahne kendisi başlatır
        SceneManagerr loader = FindFirstObjectByType<SceneManagerr>();
        if (loader != null)
            loader.LoadScene(sceneName);
        else
            SceneManager.LoadScene(sceneName);
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void Build()
    {
        UiKit.MakeCanvas(gameObject, 50, true);
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;

        Cover("Dark", null, new Color(0.02f, 0.012f, 0.01f, 0.8f));
        Image side = Cover("Side", UiKit.Shade, new Color(0f, 0f, 0f, 0.92f));
        side.rectTransform.anchorMax = new Vector2(0.75f, 1f);

        var corner = new Vector2(0f, 1f);
        UiKit.Picture(UiKit.Box(transform, "Rail", corner, corner, new Vector2(94f, -110f), new Vector2(32f, 860f)), UiKit.Load("rail"), UiKit.Fade(UiKit.Bone, 0.8f));
        title = UiKit.Text(
            UiKit.Box(transform, "Title", corner, corner, new Vector2(Left - 4f, -120f), new Vector2(900f, 160f)),
            UiKit.TitleFont, 138f, UiKit.Bone, TextAlignmentOptions.Left);

        main = MenuPage.Create(transform, "Main", new Vector2(Left, Top), 66f);
        main.AddButton("Continue", () => resume());
        main.AddButton("Options", ShowOptions);
        main.AddButton("Controls", ShowControls);
        main.AddGap(40f);
        main.AddButton("Restart", () => Leave(SceneManager.GetActiveScene().name), true);
        main.AddButton("Main menu", () => Leave("StartMenu"), true);
        main.AddButton("Quit", Quit, true);
        options = OptionsPage.Create(transform, new Vector2(Left, Top), 60f, ShowMain);
        BuildControls();
    }

    private Image Cover(string coverName, Sprite sprite, Color color)
    {
        return UiKit.Picture(UiKit.Stretch(UiKit.Box(transform, coverName, UiKit.Center, UiKit.Center, Vector2.zero, Vector2.zero)), sprite, color);
    }

    private void BuildControls()
    {
        var corner = new Vector2(0f, 1f);
        RectTransform root = UiKit.Box(transform, "Controls", corner, corner, new Vector2(Left, Top), Vector2.zero);
        controls = root.gameObject;
        for (int i = 0; i < Controls.GetLength(0); i++)
        {
            bool isFist = i >= FirstFistRow;
            float left = isFist ? 760f : 0f;
            int row = isFist ? i - FirstFistRow : i;
            if (row == 0)
                UiKit.Text(
                    UiKit.Box(root, "Head", corner, corner, new Vector2(left, 0f), new Vector2(600f, 60f)),
                    UiKit.TitleFont, 50f, UiKit.Ember, TextAlignmentOptions.Left).text = isFist ? "Fists" : "General";
            float top = -96f - row * 42f;
            KeyText.Create(root, "Keys", corner, new Vector2(left, top), 36f, false).Show(Controls[i, 0]);
            UiKit.Text(
                UiKit.Box(root, "What", corner, new Vector2(0f, 0.5f), new Vector2(left + 250f, top), new Vector2(460f, 44f)),
                UiKit.BodyFont, 30f, UiKit.Fade(UiKit.Bone, 0.85f), TextAlignmentOptions.Left).text = Controls[i, 1];
        }
        controlsBack = MenuPage.Create(transform, "Controls Back", new Vector2(Left, -900f), 60f);
        controlsBack.AddButton("Back", ShowMain);
    }
}
