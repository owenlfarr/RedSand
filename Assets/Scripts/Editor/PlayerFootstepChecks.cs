using System;
using System.IO;
using UnityEngine;

public static class PlayerFootstepChecks
{
    public static void Run()
    {
        int checks=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
        foreach(string bank in new[]{"Bunker","Surface"})
            foreach(string name in new[]{"Step1","Step2","Step3","Step4","Jump","Land"})
            {
                var clip=Resources.Load<AudioClip>("PlayerMovement/"+bank+"/"+name);
                Check(clip!=null&&clip.samples>0,"Missing "+bank+"/"+name);
            }
        Check(Resources.Load<AudioClip>("PlayerMovement/eaglaxle-generic-footstep-2-530779")!=null,"Stone clip present");
        var root=new GameObject("Footstep checks");
        try
        {
            var ground=root.AddComponent<BoxCollider>();
            foreach(var pair in new[]{("Steel grate",FootstepSurfaceKind.Metal),("MarsTerrainRock",FootstepSurfaceKind.Stone),("Concrete floor",FootstepSurfaceKind.Stone),("Sand",FootstepSurfaceKind.Sand),("Meteorite",FootstepSurfaceKind.Stone)})
            {
                root.name=pair.Item1;
                Check(PlayerSurfaceAudio.ClassifySurface(ground,false)==pair.Item2,"Outside "+pair.Item1);
                Check(PlayerSurfaceAudio.ClassifySurface(ground,true)==pair.Item2,"Explicit ground overrides bunker fallback");
            }
            root.name="Floor";
            Check(PlayerSurfaceAudio.ClassifySurface(ground,true)==FootstepSurfaceKind.Metal,"Bunker default");
            Check(PlayerSurfaceAudio.ClassifySurface(null,false)==FootstepSurfaceKind.Sand,"No hit outside fallback");
            var tag=root.AddComponent<FootstepSurface>();tag.surface=FootstepSurfaceKind.Sand;
            root.name="Metal floor";
            Check(PlayerSurfaceAudio.ClassifySurface(ground,true)==FootstepSurfaceKind.Sand,"Authored override wins");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
        Check(10/PlayerSurfaceAudio.RunStepDistance>5/PlayerSurfaceAudio.WalkStepDistance,"Running cadence faster at player movement speeds");
        Directory.CreateDirectory("Logs");File.WriteAllText("Logs/PlayerFootstepChecks.txt",checks+" checks passed: clip banks, surface detection, explicit overrides and cadence. Actual sound balance and observer playback need live playtesting.");
    }
}
