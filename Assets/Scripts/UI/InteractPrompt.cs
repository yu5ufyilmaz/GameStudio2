using UnityEngine;

// Bakılan kapı ya da ceset için ekranın ortasının altında "[E] Open" yazısı gösterir.
// Köşeli parantezin içi tuş resmi olarak çizilir.
public class InteractPrompt : MonoBehaviour
{
    private KeyText label;

    public static InteractPrompt Create()
    {
        var root = new GameObject("InteractPrompt");
        var prompt = root.AddComponent<InteractPrompt>();
        UiKit.MakeCanvas(root, 5, false);
        prompt.label = KeyText.Create(root.transform, "Label", UiKit.Center, new Vector2(0f, -150f), 42f, true);
        prompt.label.Show(null);
        return prompt;
    }

    // Boş metin yazıyı gizler.
    public void Show(string text)
    {
        label.Show(text);
    }
}
