using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class RedSandChecklistChecks
{
    const BindingFlags HiddenStatic = BindingFlags.Static | BindingFlags.NonPublic;

    [MenuItem("Tools/RedSand/Run Checklist Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run the checklist from Edit Mode.");

        CoinAndMeteorChecks.Run();
        var mark = typeof(CustomNight).GetMethod("MarkClear", HiddenStatic);
        int mask = 0;
        foreach (var scene in new[] { "Night1_MultiplayerTest", "Night 2", "Night 3", "Night 4", "Night 5" })
        {
            int next = (int)mark.Invoke(null, new object[] { mask, scene });
            Check(next == (mask << 1) + 1, $"Clear recorded for {scene}");
            Check((int)mark.Invoke(null, new object[] { next, scene }) == next, "A repeated clear is idempotent");
            mask = next;
        }
        Check(mask == 31 && (int)mark.Invoke(null, new object[] { 0, "MainMenu" }) == 0, "Only the five campaign nights count");

        foreach (string sound in new[] { "BunkerPowerDrop", "BunkerPowerRestore", "BunkerVentilation",
            "PerimeterSpeakerDecoy", "PlayerMovement/Metal/Step1", "PlayerMovement/Metal/Step2", "PlayerMovement/Metal/Step3" })
            Check(Resources.Load<AudioClip>(sound)?.samples > 0, $"Imported audio clip {sound}");

        var names = new[] { "Night 1", "Night 2", "Night 3", "Night 4", "Night 5", "Night1_MultiplayerTest" };
        foreach (string name in names)
        {
            string path = $"Assets/Scenes/{name}.unity";
            var level = SceneManager.GetSceneByPath(path);
            bool opened = !level.isLoaded;
            if (opened) level = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var consoles = level.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SCameraNightVisionInteraction>(true));
                var console = consoles.Single();
                Check(console.sCamera != null && !console.sCamera.enabled && console.sCamera.targetTexture != null,
                    $"{name} keeps the legacy camera disabled and the authored monitor binding intact");
                Check(console.stations.Length == 8 && console.stations.All(x => x != null && x.lens != null),
                    $"{name} has eight exterior camera and speaker positions");
                Check(level.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<DrillSystem>(true))
                    .Any(drill => drill.GetComponentsInChildren<Transform>(true).Any(part => part.name == "drill")),
                    $"{name} has a physical drill body");
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(level, true);
            }
        }
        TerrainRockCollisionChecks.Run();
        File.WriteAllText("Logs/RedSandChecklistChecks.txt",
            "PASS: Coin outcomes and arithmetic, campaign clear flags, audio imports, authored cameras and drills, and terrain rock regression." + Environment.NewLine);
        Debug.Log("RedSand checklist edit-mode checks passed.");
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
