using System;
using System.Collections.Generic;
using UnityEngine;

// Ayarlar sayfası: duraklatma menüsünde ve ana menüde aynı
public class OptionsPage : MonoBehaviour
{
    // Çözünürlük ok tuşuyla gezilirken ekran her adımda değişmesin, durunca değişsin
    private const float ResolutionDelay = 0.7f;

    private List<Vector2Int> sizes;
    private int sizeIndex;
    private float applyAt = -1f;
    private MenuPage page;

    public static OptionsPage Create(Transform parent, Vector2 topLeft, float rowHeight, Action goBack)
    {
        MenuPage page = MenuPage.Create(parent, "Options", topLeft, rowHeight);
        var options = page.gameObject.AddComponent<OptionsPage>();
        options.page = page;
        options.FindSize();
        page.AddSlider("Music", () => GameSettings.Music, value => GameSettings.Music = value, () => Percent(GameSettings.Music));
        page.AddSlider("Sound", () => GameSettings.Sound, value => GameSettings.Sound = value, () => Percent(GameSettings.Sound));
        page.AddSlider(
            "Mouse speed",
            () => Mathf.InverseLerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, GameSettings.Sensitivity),
            value => GameSettings.Sensitivity = Mathf.Lerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, value),
            () => GameSettings.Sensitivity.ToString("0.00")
        );
        page.AddChoice("Full screen", options.FullscreenText, way => options.SwitchFullscreen());
        page.AddChoice("Resolution", options.SizeText, options.StepSize);
        page.AddChoice("Quality", () => QualitySettings.names[GameSettings.Quality], StepQuality);
        page.AddGap(18f);
        page.AddButton("Back", goBack);
        return options;
    }

    public void Open()
    {
        FindSize();
        isFullscreen = GameSettings.IsFullscreen;
        page.Open();
    }

    public void Close()
    {
        ApplySize();
        PlayerPrefs.Save();
        page.Close();
    }

    private static string Percent(float value)
    {
        return Mathf.RoundToInt(value * 100f).ToString();
    }

    private static void StepQuality(int way)
    {
        int count = QualitySettings.names.Length;
        GameSettings.Quality = (GameSettings.Quality + way + count) % count;
    }

    // Unity tam ekranı kare sonunda değiştirir; yazı hemen değişsin diye istenen durum tutulur
    private bool isFullscreen;

    private string FullscreenText()
    {
        return isFullscreen ? "On" : "Off";
    }

    private void SwitchFullscreen()
    {
        isFullscreen = !isFullscreen;
        GameSettings.IsFullscreen = isFullscreen;
    }

    private void FindSize()
    {
        sizes = GameSettings.Resolutions();
        var now = new Vector2Int(Screen.width, Screen.height);
        if (!sizes.Contains(now))
            sizes.Add(now);
        sizeIndex = sizes.IndexOf(now);
        applyAt = -1f;
    }

    private string SizeText()
    {
        return sizes[sizeIndex].x + " x " + sizes[sizeIndex].y;
    }

    private void StepSize(int way)
    {
        sizeIndex = (sizeIndex + way + sizes.Count) % sizes.Count;
        applyAt = Time.unscaledTime + ResolutionDelay;
    }

    private void Update()
    {
        if (applyAt > 0f && Time.unscaledTime >= applyAt)
            ApplySize();
    }

    private void ApplySize()
    {
        if (applyAt < 0f)
            return;
        applyAt = -1f;
        Screen.SetResolution(sizes[sizeIndex].x, sizes[sizeIndex].y, isFullscreen);
    }
}
