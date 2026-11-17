#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
[InitializeOnLoad]
public static class MonsterFootstepAudioChecks
{
    const string Armed="MonsterFootstepAudioChecks.Armed";
    static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static int checks;
    static MonsterFootstepAudioChecks(){EditorApplication.playModeStateChanged+=Changed;}
    static void Set(object obj,string field,object value)=>obj.GetType().GetField(field,Flags).SetValue(obj,value);
    static T Get<T>(object obj,string field)=>(T)obj.GetType().GetField(field,Flags).GetValue(obj);
    static void Call(object obj,string method)=>obj.GetType().GetMethod(method,Flags).Invoke(obj,null);
    static void Check(bool okay,string message){if(!okay)throw new Exception(message);checks++;}
    public static void Run()
    {
        if(!Application.isBatchMode)throw new Exception("Run this isolated fixture in a batch verification project.");
        var night=EditorSceneManager.OpenScene("Assets/Scenes/Night 2.unity");
        var skins=night.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<ZombieAI>(true)).ToArray();
        var attached=skins.SelectMany(s=>s.GetComponentsInChildren<Light>(true)).ToArray();
        if(attached.Length==0)throw new Exception("Night 2 skinwalker flashlight is not a child light; inspect its actual owner before shipping.");
        File.WriteAllText("Logs/SkinwalkerFlashlightWiring.txt","PASS: Night 2 skinwalker hierarchy contains "+attached.Length+" attached lights covered by defense visibility.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),"Assets/_Project/Tests/MonsterFootstepAudio.unity");
        SessionState.SetBool(Armed,true);EditorApplication.isPlaying=true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Armed,false))EditorApplication.delayCall+=Verify;
    }
    static void Verify()
    {
        try {
            SessionState.SetBool(Armed,false);
            var net=new GameObject("Audio fixture host");var transport=net.AddComponent<UnityTransport>();transport.SetConnectionData("127.0.0.1",6179);
            var manager=net.AddComponent<NetworkManager>();manager.NetworkConfig=new NetworkConfig();manager.NetworkConfig.NetworkTransport=transport;manager.NetworkConfig.EnableSceneManagement=false;
            Check(manager.StartHost(),"host starts");
            var owner=new GameObject("Local owner");var identity=owner.AddComponent<NetworkObject>();var life=owner.AddComponent<NetworkOxygenState>();identity.SpawnAsPlayerObject(manager.LocalClientId);
            var camera=new GameObject("Listener",typeof(Camera),typeof(AudioListener));camera.tag="MainCamera";camera.transform.position=new Vector3(0,1,-2);
            var eye=new GameObject("Look to pause monster",typeof(NetworkObject),typeof(CharacterController)).AddComponent<EyeMonster>();eye.enabled=false;
            Check(!eye.FootstepSource.loop && eye.FootstepSource.spatialBlend==1,"eye footsteps are discrete spatial events");
            Call(eye,"PlayStep");Check(eye.FootstepSource.isPlaying,"living player hears fresh footsteps");
            var surveyor=new GameObject("Surveyor",typeof(NetworkObject)).AddComponent<SurveyorMonster>();surveyor.enabled=false;
            surveyor.movementSound=AudioClip.Create("Loop fixture",44100,1,44100,false);Set(surveyor,"isCurrentlyMoving",true);Set(surveyor,"movedSinceLastAudioUpdate",true);
            var source=Get<AudioSource>(surveyor,"movementAudioSource");Call(surveyor,"UpdateMovementSound");
            Check(source.isPlaying && source.spatialBlend==1 && source.maxDistance==35,"surveyor movement audio is spatial and bounded");
            life.IsDead.Value=true;Call(eye,"Present");Call(surveyor,"UpdateMovementSound");
            Check(!eye.FootstepSource.isPlaying&&!source.isPlaying,"death stops both active sources");
            Call(eye,"PlayStep");Check(!eye.FootstepSource.isPlaying,"new step events stay silent while dead");
            var spectator=owner.AddComponent<PlayerDeathSpectator>();spectator.enabled=false;
            var watched=new GameObject("Living watched teammate").AddComponent<NetworkObject>();
            Set(spectator,"activeSpectatorCamera",camera.GetComponent<Camera>());Set(spectator,"activeSpectateTarget",watched);
            life.IsDead.Value=false;Call(eye,"PlayStep");Call(surveyor,"UpdateMovementSound");
            Check(PlayerDeathSpectator.SuppressLocalMonsterFootsteps&&!eye.FootstepSource.isPlaying&&!source.isPlaying,"spectator camera never substitutes living teammate for local owner");
            Set(spectator,"activeSpectateTarget",null);Set(surveyor,"isCurrentlyMoving",false);Set(surveyor,"movedSinceLastAudioUpdate",false);
            Call(eye,"Present");Call(surveyor,"UpdateMovementSound");
            Check(!eye.FootstepSource.isPlaying&&!source.isPlaying,"respawn does not resume stale footsteps");
            Call(eye,"PlayStep");Check(eye.FootstepSource.isPlaying,"new nearby footstep works after respawn");
            Set(surveyor,"isCurrentlyMoving",true);Set(surveyor,"movedSinceLastAudioUpdate",true);Call(surveyor,"UpdateMovementSound");
            Set(surveyor,"movedSinceLastAudioUpdate",false);Call(surveyor,"UpdateMovementSound");Check(!source.isPlaying,"blocked or frozen monster cannot loop footsteps");
            Call(eye,"OnDisable");Check(!eye.FootstepSource.isPlaying,"disable clears eye playback");
            Set(surveyor,"movedSinceLastAudioUpdate",true);Call(surveyor,"UpdateMovementSound");surveyor.OnNetworkDespawn();Check(!source.isPlaying,"despawn clears movement loop");
            var skin=new GameObject("Skinwalker",typeof(NetworkObject),typeof(CharacterController)).AddComponent<ZombieAI>();skin.enabled=false;
            var lamp=new GameObject("Attached flashlight").AddComponent<Light>();lamp.transform.SetParent(skin.transform);lamp.enabled=true;
            var offLamp=new GameObject("Originally off light").AddComponent<Light>();offLamp.transform.SetParent(skin.transform);offLamp.enabled=false;
            typeof(ZombieAI).GetMethod("ApplyNeutralizedVisuals",Flags).Invoke(skin,new object[]{true});
            Check(!lamp.enabled&&!offLamp.enabled,"defense capture hides attached flashlight");
            typeof(ZombieAI).GetMethod("ApplyNeutralizedVisuals",Flags).Invoke(skin,new object[]{true});
            typeof(ZombieAI).GetMethod("ApplyNeutralizedVisuals",Flags).Invoke(skin,new object[]{false});
            Check(lamp.enabled&&!offLamp.enabled,"respawn restores original light states after repeated replica updates");
            Directory.CreateDirectory("Logs");File.WriteAllText("Logs/MonsterFootstepAudioChecks.txt","PASS "+checks+" live Play Mode assertions: alive, death, spectating, respawn, stationary, disable and despawn audio lifecycle.");
            manager.Shutdown();EditorApplication.Exit(0);
        } catch(Exception error){File.WriteAllText("Logs/MonsterFootstepAudioChecks.txt","FAIL "+error);Debug.LogException(error);EditorApplication.Exit(1);}
    }
}
#endif
