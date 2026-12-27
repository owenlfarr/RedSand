#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
public static class DevMultiplayerChecks
{
    [MenuItem("Tools/Red Sand/Build multiplayer dev regression")]
    public static void Build() => BuildAt("Logs/DevMultiplayer/Build/RedSand.exe");
    public static void BuildSurvey() => BuildAt("Logs/SurveyBuild/RedSand.exe");
    static void BuildAt(string path)
    {
        Directory.CreateDirectory("Logs/DevMultiplayer");
        try
        {
            if (EditorApplication.isPlaying) throw new Exception("Exit Play Mode before building the regression.");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development,
                locationPathName = path });
            if (report.summary.result != BuildResult.Succeeded || report.summary.totalErrors != 0)
                throw new Exception(report.summary.result + " errors=" + report.summary.totalErrors);
            File.WriteAllText("Logs/DevMultiplayer/build.txt", "PASS: production scenes and development fixture built.");
        }
        catch (Exception e) { File.WriteAllText("Logs/DevMultiplayer/build.txt", "FAIL " + e); throw; }
    }
}
#endif
