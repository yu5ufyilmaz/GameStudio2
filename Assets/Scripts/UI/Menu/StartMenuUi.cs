using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Ana menünün düğmelerini oyunun yeni menü satırlarıyla değiştirir. Resim ve logo aynı kalır.
// Satırlar eski düğmelerin yaptığı işi çağırır; ayarlar ayrı sahne yerine aynı ekranda açılır.
public class StartMenuUi : MonoBehaviour
{
    private const string SceneName = "StartMenu";
    private static readonly Vector2 Corner = new Vector2(150f, -590f);

    private MenuPage main;
    private OptionsPage options;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Watch()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SceneName)
            return;
        // Oyun duraklatılmışken dönülmüş olabilir
        Time.timeScale = 1f;
        Action play = Take("Start Game");
        if (play == null)
            return;
        Take("Options");
        Create(play, Take("Credit"), Take("Quit Game"));
    }

    // Eski düğmeyi gizler, yaptığı işi verir
    private static Action Take(string buttonName)
    {
        GameObject found = GameObject.Find(buttonName);
        if (found == null || !found.TryGetComponent(out Button button))
            return null;
        found.SetActive(false);
        return () => button.onClick.Invoke();
    }

    public static StartMenuUi Create(Action play, Action credits, Action quit)
    {
        var root = new GameObject("StartMenuUI");
        UiKit.MakeCanvas(root, 1, true);
        var menu = root.AddComponent<StartMenuUi>();
        menu.main = MenuPage.Create(root.transform, "Main", Corner, 64f);
        menu.main.AddButton("Play", play);
        menu.main.AddButton("Options", menu.ShowOptions);
        if (credits != null)
            menu.main.AddButton("Credits", credits);
        menu.main.AddGap(24f);
        if (quit != null)
            menu.main.AddButton("Quit", quit);
        menu.options = OptionsPage.Create(root.transform, Corner + new Vector2(0f, 24f), 46f, menu.ShowMain);
        menu.ShowMain();
        return menu;
    }

    public void ShowMain()
    {
        options.Close();
        main.Open();
    }

    public void ShowOptions()
    {
        main.Close();
        options.Open();
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) && !main.gameObject.activeSelf)
            ShowMain();
    }
}
