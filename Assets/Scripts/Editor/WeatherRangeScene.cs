using UnityEditor;
using UnityEditor.SceneManagement;

public static class WeatherRangeScene
{
    public const string ScenePath = "Assets/Scenes/Editor/Weather Test Range.unity";

    [MenuItem("Tools/Red Sand/Open Weather Test Range")]
    private static void Open()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath);
    }
}
