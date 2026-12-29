using UnityEditor;
using UnityEditor.SceneManagement;

public static class TestArenaMenu
{
    [MenuItem("Sins/Test Sahnesini Aç")]
    private static void Open()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene("Assets/Scenes/TestArena/TestArena.unity");
    }
}
