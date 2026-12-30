using UnityEditor;
using UnityEditor.SceneManagement;

public static class LevelMenu
{
    [MenuItem("Sins/Küçük Evi Aç")]
    private static void OpenHouse()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene("Assets/Scenes/KucukEv/KucukEv.unity");
    }
}
