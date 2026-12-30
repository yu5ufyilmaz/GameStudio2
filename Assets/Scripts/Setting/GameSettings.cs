using System.Collections.Generic;
using UnityEngine;

// Oyuncunun ayarları. Duraklatma menüsü ve ana menü aynı yerden okur, aynı yere yazar.
public static class GameSettings
{
    private const string MusicKey = "MusicVolume";
    private const string SoundKey = "SFXVolume";
    private const string QualityKey = "QualityLevel";
    private const string SensitivityKey = "MouseSensitivity";

    private const float FirstVolume = 0.7f;
    public const float MinSensitivity = 0.2f;
    public const float MaxSensitivity = 3f;

    private static float sensitivity = 1f;

    // Fare hassasiyeti çarpanı, 1 varsayılan
    public static float Sensitivity
    {
        get => sensitivity;
        set
        {
            sensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
            PlayerPrefs.SetFloat(SensitivityKey, sensitivity);
        }
    }

    public static float Music
    {
        get => PlayerPrefs.GetFloat(MusicKey, FirstVolume);
        set
        {
            bool wasSilent = Music <= 0f;
            PlayerPrefs.SetFloat(MusicKey, value);
            if (SoundManager.instance != null)
                SoundManager.instance.SetMusicVolume(value);
            // Sesi sıfırken hiç başlamamış müzik, ses açılınca başlasın
            if (wasSilent && value > 0f && BackgroundMusicManager.Instance != null)
                BackgroundMusicManager.Instance.PlayDefaultMusic();
        }
    }

    public static float Sound
    {
        get => PlayerPrefs.GetFloat(SoundKey, FirstVolume);
        set
        {
            PlayerPrefs.SetFloat(SoundKey, value);
            if (SoundManager.instance != null)
                SoundManager.instance.SetSFXVolume(value);
        }
    }

    public static bool IsFullscreen
    {
        get => Screen.fullScreen;
        set => Screen.fullScreen = value;
    }

    public static int Quality
    {
        get => QualitySettings.GetQualityLevel();
        set
        {
            QualitySettings.SetQualityLevel(value);
            PlayerPrefs.SetInt(QualityKey, value);
        }
    }

    // Aynı boyutun farklı yenileme hızları tek satır sayılır
    public static List<Vector2Int> Resolutions()
    {
        var sizes = new List<Vector2Int>();
        foreach (Resolution resolution in Screen.resolutions)
        {
            var size = new Vector2Int(resolution.width, resolution.height);
            if (!sizes.Contains(size))
                sizes.Add(size);
        }
        return sizes;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Restore()
    {
        // Ses ayarı hiç yapılmamış bilgisayarda oyun sessiz başlamasın
        if (!PlayerPrefs.HasKey(MusicKey))
            PlayerPrefs.SetFloat(MusicKey, FirstVolume);
        if (!PlayerPrefs.HasKey(SoundKey))
            PlayerPrefs.SetFloat(SoundKey, FirstVolume);
        sensitivity = PlayerPrefs.GetFloat(SensitivityKey, 1f);
        if (PlayerPrefs.HasKey(QualityKey))
            QualitySettings.SetQualityLevel(PlayerPrefs.GetInt(QualityKey));
    }
}
