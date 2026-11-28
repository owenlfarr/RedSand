using System;
using System.IO;
using UnityEngine;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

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
                Check(PlayerSurfaceAudio.ClassifySurface(ground,true)==FootstepSurfaceKind.Stone,"Indoor floors use stone bank");
            }
            root.name="Floor";
            Check(PlayerSurfaceAudio.ClassifySurface(ground,true)==FootstepSurfaceKind.Stone,"Bunker default");
            Check(PlayerSurfaceAudio.ClassifySurface(null,false)==FootstepSurfaceKind.Sand,"No hit outside fallback");
            var tag=root.AddComponent<FootstepSurface>();tag.surface=FootstepSurfaceKind.Sand;
            root.name="Metal floor";
            Check(PlayerSurfaceAudio.ClassifySurface(ground,true)==FootstepSurfaceKind.Sand,"Authored override wins");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
        Check(10/PlayerSurfaceAudio.RunStepDistance>5/PlayerSurfaceAudio.WalkStepDistance,"Running cadence faster at player movement speeds");
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        scene.name="Night 99";
        var actor=new GameObject("Footstep movement test");actor.SetActive(false);
        try
        {
            var player=actor.AddComponent<PlayerController>();
            actor.AddComponent<OxygenSystem>();
            var audio=actor.AddComponent<PlayerSurfaceAudio>();
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(PlayerSurfaceAudio).GetMethod("Awake",flags).Invoke(audio,null);
            var tick=typeof(PlayerSurfaceAudio).GetMethod("LateUpdate",flags);
            var snapshot=typeof(PlayerController).GetField("localAnimation",flags);
            var cooldown=typeof(PlayerSurfaceAudio).GetField("nextStep",flags);
            void Step(float travel,PlayerAnimationSnapshot state)
            {
                snapshot.SetValue(player,state);actor.transform.position+=Vector3.right*travel;
                cooldown.SetValue(audio,0f);tick.Invoke(audio,null);
            }
            var walking=new PlayerAnimationSnapshot{Move=Vector2.up};
            Step(0,walking);Step(0,walking);
            Check(audio.StepCount==0,"Stationary input must stay silent");
            Step(1.4f,walking);Step(1.4f,walking);
            Check(audio.StepCount==1,"Actual walking displacement emits a step");
            Step(20,walking);
            Check(audio.StepCount==1,"Teleport must not emit a step burst");
            Step(2,new PlayerAnimationSnapshot{Move=Vector2.up,Airborne=true});
            Check(audio.StepCount==1,"Airborne movement stays silent");
            Step(2,new PlayerAnimationSnapshot());
            Check(audio.StepCount==1,"Idle displacement stays silent");
            Step(2,new PlayerAnimationSnapshot{Move=Vector2.up,Suppressed=true});
            Check(audio.StepCount==1,"Suppressed movement stays silent");
            Step(0,walking);Step(2.8f,walking);
            Check(audio.StepCount==2,"Footsteps resume after suppression");
            Check(audio.SurfaceSource.spatialBlend==1&&audio.BunkerSource.spatialBlend==1,"Both banks are positional");
        }
        finally{UnityEngine.Object.DestroyImmediate(actor);EditorSceneManager.CloseScene(scene,true);}
        Directory.CreateDirectory("Logs");File.WriteAllText("Logs/PlayerFootstepChecks.txt",checks+" checks passed: clip banks, surface detection, explicit overrides and cadence. Actual sound balance and observer playback need live playtesting.");
    }
}
