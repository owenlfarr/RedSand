using UnityEditor;
using UnityEditor.SceneManagement;

[InitializeOnLoad]
public static class WeatherRangeScene
{
    public const string ScenePath = "Assets/Scenes/Editor/Weather Test Range.unity";

    static WeatherRangeScene()
    {
        EditorApplication.delayCall += SetPlayModeStartScene;
    }

    private static void SetPlayModeStartScene()
    {
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/MainMenu.unity");
    }

    [MenuItem("Tools/Red Sand/Open Weather Test Range")]
    private static void Open()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath);
    }
}
