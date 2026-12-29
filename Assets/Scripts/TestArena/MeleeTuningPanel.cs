using System;
using DotGalacticos.Melee;
using UnityEngine;

// Yumruk hissini oyun durmadan ayarlama paneli. F2 açar kapatır; fare vuruşlara kaldığı için sadece klavye kullanılır.
// Editörde yapılan değişiklik MeleeSettings.asset dosyasına yazılır, oyundan çıkınca kaybolmaz.
public class MeleeTuningPanel : MonoBehaviour
{
    private class Row
    {
        public string Name;
        public Func<MeleeSettings, float> Get;
        public Action<MeleeSettings, float> Set;
        public float Step;
        public float Max;
        public float Default;
    }

    private static readonly Row[] Rows =
    {
        new Row { Name = "Vuruş hızı", Get = s => s.Speed, Set = (s, v) => s.Speed = Mathf.Max(0.5f, v), Step = 0.05f, Max = 2f, Default = 1f },
        new Row { Name = "Temasta donma", Get = s => s.Freeze, Set = (s, v) => s.Freeze = v, Step = 0.1f, Max = 3f, Default = 1f },
        new Row { Name = "Kamera itmesi", Get = s => s.Camera, Set = (s, v) => s.Camera = v, Step = 0.1f, Max = 3f, Default = 1f },
        new Row { Name = "Hedefe çekme", Get = s => s.Pull, Set = (s, v) => s.Pull = v, Step = 0.1f, Max = 1f, Default = 0.6f },
        new Row { Name = "Düşman tepkisi", Get = s => s.Reaction, Set = (s, v) => s.Reaction = v, Step = 0.1f, Max = 3f, Default = 1f },
        new Row { Name = "Atılma (metre)", Get = s => s.Lunge, Set = (s, v) => s.Lunge = v, Step = 0.1f, Max = 2f, Default = 0.9f },
        new Row { Name = "Kroşe eşiği (saniye)", Get = s => s.HookHold, Set = (s, v) => s.HookHold = Mathf.Max(0.05f, v), Step = 0.01f, Max = 0.4f, Default = 0.15f },
        new Row { Name = "Kroşenin dolması (saniye)", Get = s => s.ChargeTime, Set = (s, v) => s.ChargeTime = Mathf.Max(0.1f, v), Step = 0.05f, Max = 1.5f, Default = 0.45f },
        new Row { Name = "Savuşturma süresi (saniye)", Get = s => s.ParryWindow, Set = (s, v) => s.ParryWindow = v, Step = 0.02f, Max = 0.5f, Default = 0.18f },
        new Row { Name = "Düşman hasarı", Get = s => s.EnemyDamage, Set = (s, v) => s.EnemyDamage = v, Step = 0.1f, Max = 3f, Default = 0.9f },
        new Row { Name = "Düşman kurma süresi", Get = s => s.EnemyWindup, Set = (s, v) => s.EnemyWindup = v, Step = 0.05f, Max = 2f, Default = 1f },
        new Row { Name = "Düşman dinlenme süresi", Get = s => s.EnemyRest, Set = (s, v) => s.EnemyRest = v, Step = 0.1f, Max = 3f, Default = 1f },
        new Row { Name = "Düşman bloklama isteği", Get = s => s.EnemyBlock, Set = (s, v) => s.EnemyBlock = v, Step = 0.1f, Max = 3f, Default = 1f },
        new Row { Name = "Yakada tutma (saniye)", Get = s => s.HoldTime, Set = (s, v) => s.HoldTime = v, Step = 0.25f, Max = 8f, Default = 2.5f },
        new Row { Name = "Sersemlik (saniye)", Get = s => s.DazeTime, Set = (s, v) => s.DazeTime = v, Step = 0.2f, Max = 8f, Default = 2.6f },
        new Row { Name = "Vuruşun geldiği kenar kızarsın (0/1)", Get = s => s.ShowThreat ? 1f : 0f, Set = (s, v) => s.ShowThreat = v > 0.5f, Step = 1f, Max = 1f, Default = 1f },
        new Row { Name = "Vuruş sesi", Get = s => s.Volume, Set = (s, v) => s.Volume = v, Step = 0.05f, Max = 1f, Default = 0.9f },
    };

    private bool isOpen;
    private int selected;
    private GUIStyle textStyle;

    public bool IsTargetTough { get; private set; }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F2))
            isOpen = !isOpen;
        MeleeSettings settings = MeleeSettings.Current;
        if (!isOpen || settings == null)
            return;

        if (Input.GetKeyDown(KeyCode.F3))
            selected = (selected + 1) % Rows.Length;
        if (Input.GetKeyDown(KeyCode.F4))
            Change(settings, Rows[selected].Get(settings) - Rows[selected].Step);
        if (Input.GetKeyDown(KeyCode.F5))
            Change(settings, Rows[selected].Get(settings) + Rows[selected].Step);
        if (Input.GetKeyDown(KeyCode.F6))
            Change(settings, Rows[selected].Default);
        if (Input.GetKeyDown(KeyCode.F7))
            IsTargetTough = !IsTargetTough;
    }

    private void Change(MeleeSettings settings, float value)
    {
        Row row = Rows[selected];
        row.Set(settings, Mathf.Round(Mathf.Clamp(value, 0f, row.Max) * 100f) / 100f);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(settings);
#endif
    }

    private void OnGUI()
    {
        MeleeSettings settings = MeleeSettings.Current;
        if (!isOpen || settings == null)
            return;
        if (textStyle == null)
            textStyle = new GUIStyle(GUI.skin.label) { richText = true };
        textStyle.fontSize = Mathf.Max(12, Screen.height / 60);
        float line = textStyle.fontSize * 1.5f;

        string text = "F3: sıradaki ayar    F4 / F5: azalt / artır    F6: eski değeri\n";
        for (int i = 0; i < Rows.Length; i++)
        {
            string row = $"{Rows[i].Name}: {Rows[i].Get(settings):0.00}";
            text += i == selected ? $"<color=#ffb060><b>> {row}</b></color>\n" : $"   {row}\n";
        }
        text += $"F7: yumruk hedefi {(IsTargetTough ? "yıkılmıyor" : "5-6 vuruşta yıkılıyor")}";

        float width = textStyle.fontSize * 28f;
        var area = new Rect(Screen.width - width - line, Screen.height * 0.28f, width, line * (Rows.Length + 2.6f));
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(area.x + 8f, area.y + 4f, area.width - 16f, area.height), text, textStyle);
    }
}
