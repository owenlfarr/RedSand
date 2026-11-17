#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class FourPlayerTransferChecks
{
    public static void Build()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        new NetworkSceneIdentityBuildCheck().OnPreprocessBuild(null);
        var scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray();
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=scenes,target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development,locationPathName="Logs/FourPlayerTransferBuild/RedSand.exe"});
        File.WriteAllText("Logs/FourPlayerTransferBuild.txt",report.summary.result+" errors="+report.summary.totalErrors);
        if(report.summary.result!=BuildResult.Succeeded||report.summary.totalErrors!=0)throw new Exception("Four-player regression build failed");
    }
}
#endif
