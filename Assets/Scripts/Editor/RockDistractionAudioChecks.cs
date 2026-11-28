using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class RockDistractionAudioChecks
{
    public static void Run()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        BlindLungeSetup.Check();
        if(!File.ReadAllText("Logs/BlindLungeChecksResult.txt").StartsWith("PASS"))
            throw new Exception("Existing monster distraction checks failed");
        var create=typeof(BlindLungeMonster).GetMethod("CreateRockImpactAudio",BindingFlags.NonPublic|BindingFlags.Static);
        var clip=AudioClip.Create("Impact check",2205,1,22050,false);
        AudioSource source=null;
        try
        {
            var point=new Vector3(17,3,-25);
            source=(AudioSource)create.Invoke(null,new object[]{clip,point});
            if(source.transform.position!=point||source.clip!=clip||source.spatialBlend!=1||
               source.rolloffMode!=AudioRolloffMode.Linear||source.minDistance!=3||source.maxDistance!=40||
               source.dopplerLevel!=0||source.loop||source.playOnAwake||source.volume!=.5f)
                throw new Exception("Incorrect positional impact sound configuration");
            if(create.Invoke(null,new object[]{null,point})!=null)throw new Exception("Missing clip must not create an emitter");
            File.WriteAllText("Logs/RockDistractionAudioChecks.txt","PASS: positional impact source, 3m near/40m far linear falloff, no Doppler or looping, missing clip handling; existing monster hearing, rock priority and wall muffling checks passed. Live audio balance and multiplayer playback require playtesting.");
        }
        finally{if(source!=null)UnityEngine.Object.DestroyImmediate(source.gameObject);UnityEngine.Object.DestroyImmediate(clip);}
    }
}
