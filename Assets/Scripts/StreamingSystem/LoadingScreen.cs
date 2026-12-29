using UnityEngine;
using UnityEngine.UI;

// Full screen loading picture that survives scene changes. The red pentagram fills up with progress.
public class LoadingScreen : MonoBehaviour
{
    static LoadingScreen Instance;

    public static bool IsVisible => Instance != null;

    Image Fill;
    float Progress;

    public static void Show()
    {
        if (IsVisible)
            return;

        var Root = new GameObject("LoadingScreen");
        DontDestroyOnLoad(Root);
        Instance = Root.AddComponent<LoadingScreen>();
        Instance.Build();
    }

    // InProgress is between 0 and 1. The bar never moves backwards.
    public static void SetProgress(float InProgress)
    {
        if (IsVisible)
            Instance.Progress = Mathf.Max(Instance.Progress, InProgress);
    }

    public static void Hide()
    {
        if (!IsVisible)
            return;

        Destroy(Instance.gameObject);
        Instance = null;
    }

    void Build()
    {
        var ScreenCanvas = gameObject.AddComponent<Canvas>();
        ScreenCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        ScreenCanvas.sortingOrder = 1000;

        // The picture always covers the whole screen; wider or taller screens crop its edges.
        var Scaler = gameObject.AddComponent<CanvasScaler>();
        Scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        Scaler.referenceResolution = new Vector2(1920, 1080);
        Scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink;

        // Keeps clicks away from the menus underneath.
        gameObject.AddComponent<GraphicRaycaster>();

        AddImage("loading_background", new Vector2(1920, 1080), Vector2.zero);

        // Matches the grey pentagram in the background picture.
        Fill = AddImage("loading", new Vector2(437, 592), new Vector2(0, -4));
        Fill.type = Image.Type.Filled;
        Fill.fillMethod = Image.FillMethod.Vertical;
        Fill.fillOrigin = (int)Image.OriginVertical.Bottom;
        Fill.fillAmount = 0;
    }

    Image AddImage(string SpriteName, Vector2 Size, Vector2 Offset)
    {
        var Child = new GameObject(SpriteName);
        Child.transform.SetParent(transform, false);

        var Picture = Child.AddComponent<Image>();
        Picture.sprite = Resources.Load<Sprite>("Loading/" + SpriteName);
        Picture.rectTransform.sizeDelta = Size;
        Picture.rectTransform.anchoredPosition = Offset;
        return Picture;
    }

    void Update()
    {
        Fill.fillAmount = Mathf.MoveTowards(Fill.fillAmount, Progress, Time.unscaledDeltaTime);
    }
}
