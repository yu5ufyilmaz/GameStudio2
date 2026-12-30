using System.Text;
using UnityEngine;

namespace DotGalacticos.Sound
{
    // F9: o an hangi seslerin çaldığını ve odanın nasıl ölçüldüğünü ekrana yazar. Sadece editörde ve
    // geliştirme derlemesinde açılır.
    public class SoundScreen : MonoBehaviour
    {
        public static bool IsOn { get; private set; }

        private readonly StringBuilder text = new StringBuilder();
        private GUIStyle style;

        private void Awake()
        {
            IsOn = false;
            enabled = Application.isEditor || Debug.isDebugBuild;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9))
                IsOn = !IsOn;
        }

        private void OnGUI()
        {
            if (!IsOn)
                return;
            if (style == null)
                style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 15, padding = new RectOffset(12, 12, 10, 10) };
            RoomProbe room = GameAudio.Room;
            text.Clear();
            text.AppendLine(GameAudio.Status());
            if (room != null)
                text.AppendLine(
                    $"Oda: %{room.Indoors * 100f:0} kapalı, {room.Size:0.0} m, sertlik %{room.Hardness * 100f:0}"
                    + (room.IsCellar ? ", bodrum" : ""));
            text.AppendLine();
            foreach (string line in GameAudio.History)
                text.AppendLine(line);
            GUI.Box(new Rect(Screen.width - 440f, 90f, 420f, 380f), text.ToString(), style);
        }
    }
}
