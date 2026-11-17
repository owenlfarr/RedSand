#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using Networking;

public sealed class FourPlayerTransferNetworkTest : MonoBehaviour
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    string role; NetworkManager manager; RelayPartyManager party; int checks;
    bool delayedCover,delayedLoad,delayHandlerInstalled,finished;
    float nextReport;
    readonly Dictionary<ulong,string> readyScenes=new Dictionary<ulong,string>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-fourPlayerTransferTest");
        if(at<0)return;
        var go=new GameObject("Four player transfer regression");DontDestroyOnLoad(go);
        go.AddComponent<FourPlayerTransferNetworkTest>().role=args[at+1];
    }
    IEnumerator Start()
    {
        Application.runInBackground=true;Application.targetFrameRate=25;QualitySettings.vSyncCount=0;
        SceneManager.sceneLoaded+=Loaded;
        yield return null;yield return null;
        manager=NetworkManager.Singleton;party=FindFirstObjectByType<RelayPartyManager>();
        Check(manager!=null&&party!=null,"production MainMenu networking exists");
        var transport=manager.GetComponent<UnityTransport>();transport.SetConnectionData("127.0.0.1",17874,"127.0.0.1");
        typeof(RelayPartyManager).GetMethod("ConfigureLobbyConnectionApproval",Private).Invoke(party,new object[]{manager});
        Check(manager.NetworkConfig.LoadSceneTimeOut>=300&&transport.DisconnectTimeoutMS>=120000,"loading tolerances applied before startup");
        Check(role=="host"?manager.StartHost():manager.StartClient(),"transport starts");
        manager.CustomMessagingManager.RegisterNamedMessageHandler("FourTransferReport",Report);
        manager.CustomMessagingManager.RegisterNamedMessageHandler("FourTransferDone",Done);
        if(role=="host")StartCoroutine(RunHost());
        yield return new WaitForSecondsRealtime(300);if(!finished)Fail("four player transfer watchdog expired");
    }
    void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(role=="client3"&&scene.name=="Night1_MultiplayerTest"&&!delayedLoad)
        {
            delayedLoad=true;Debug.Log("[FourTransfer] Deliberately stalling fourth client scene activation for 35 seconds.");
            Thread.Sleep(35000);
        }
    }
    void DelayedBegin(ulong sender,FastBufferReader reader)
    {
        if(!delayedCover){delayedCover=true;Debug.Log("[FourTransfer] Deliberately delaying fourth client curtain acknowledgement for 22 seconds.");Thread.Sleep(22000);}
        typeof(NightTransition).GetMethod("OnBegin",Private).Invoke(NightTransition.Instance,new object[]{sender,reader});
    }
    void Update()
    {
        if(manager==null||!manager.IsListening)return;
        if(role=="client3"&&manager.IsConnectedClient&&!delayHandlerInstalled)
        {
            var transition=NightTransition.Instance;typeof(NightTransition).GetMethod("Bind",Private).Invoke(transition,null);
            manager.CustomMessagingManager.UnregisterNamedMessageHandler("NightCurtain.Begin");
            manager.CustomMessagingManager.RegisterNamedMessageHandler("NightCurtain.Begin",DelayedBegin);delayHandlerInstalled=true;
        }
        if(role=="host"||!manager.IsConnectedClient||Time.realtimeSinceStartup<nextReport)return;
        nextReport=Time.realtimeSinceStartup+.2f;
        var local=manager.LocalClient?.PlayerObject;
        bool ready=local!=null&&local.GetComponent<PlayerController>()?.PresentationReady==true&&!NightTransition.BlocksGameplay;
        using(var writer=new FastBufferWriter(512,Allocator.Temp))
        {
            writer.WriteValueSafe(ready?SceneManager.GetActiveScene().name:"");
            writer.WriteValueSafe(delayedCover);writer.WriteValueSafe(delayedLoad);
            manager.CustomMessagingManager.SendNamedMessage("FourTransferReport",NetworkManager.ServerClientId,writer);
        }
    }
    void Report(ulong sender,FastBufferReader reader)
    {
        reader.ReadValueSafe(out string scene);reader.ReadValueSafe(out bool cover);reader.ReadValueSafe(out bool load);
        readyScenes[sender]=scene;
        if(cover&&load)slowClientVerified=true;
    }
    bool slowClientVerified;
    bool AllReady(string scene)=>manager.ConnectedClientsList.Count==4&&
        SceneManager.GetActiveScene().name==scene&&!NightTransition.BlocksGameplay&&NightTransition.Instance.AllPeersLoaded&&
        manager.ConnectedClientsList.All(c=>c.PlayerObject!=null)&&
        manager.ConnectedClientsIds.Where(id=>id!=manager.LocalClientId).All(id=>readyScenes.TryGetValue(id,out var name)&&name==scene);
    IEnumerator RunHost()
    {
        yield return Wait(()=>manager.ConnectedClientsList.Count==4,"all four lobby peers connected",45);
        Check(manager.ConnectedClientsList.All(c=>c.PlayerObject==null),"no premature lobby players");
        yield return new WaitForSecondsRealtime(1f);
        typeof(RelayPartyManager).GetField("sequentialPlaytest",Private).SetValue(party,true);
        typeof(RelayPartyManager).GetField("matchStarted",Private).SetValue(party,true);
        Check((bool)typeof(RelayPartyManager).GetMethod("LoadMultiplayerSceneAsHost",Private).Invoke(party,new object[]{manager}),"production Start Match path begins");
        yield return Wait(()=>AllReady("Night1_MultiplayerTest"),"four owning players finish Night 1 despite fourth-client loading stalls",180);
        Check(slowClientVerified,"fourth peer survived 22s pre-load and 35s scene-activation stalls");
        Check(manager.ConnectedClientsList.Select(c=>c.PlayerObject.NetworkObjectId).Distinct().Count()==4,"four distinct spawned player objects");
        manager.GetComponent<NetworkLevelProgression>().TransferToLevel("Night 2");
        yield return Wait(()=>AllReady("Night 2"),"all four peers finish the next-night transfer",90);
        Check(manager.ConnectedClientsList.All(c=>!c.PlayerObject.GetComponent<NetworkOxygenState>().IsDead.Value),"all four players remain alive and playable");
        using(var writer=new FastBufferWriter(1,Allocator.Temp))manager.CustomMessagingManager.SendNamedMessageToAll("FourTransferDone",writer);
        finished=true;File.WriteAllText("Logs/FourTransfer-host-PASS.txt","PASS "+checks+" actual MainMenu -> multiplayer Night 1 -> Night 2 checks with four peers and 22s/35s deliberate fourth-client stalls.");
        yield return new WaitForSecondsRealtime(1);Application.Quit();
    }
    void Done(ulong sender,FastBufferReader reader)
    {
        if(role=="host")return;
        finished=true;File.WriteAllText("Logs/FourTransfer-"+role+"-PASS.txt","PASS: owned player and scene readiness after both transfers; delayed cover="+delayedCover+", delayed load="+delayedLoad);Application.Quit();
    }
    IEnumerator Wait(Func<bool> condition,string label,float seconds)
    {
        float until=Time.realtimeSinceStartup+seconds;
        while(!condition()&&Time.realtimeSinceStartup<until)yield return null;
        Check(condition(),label);
    }
    void Check(bool okay,string label){if(!okay){Fail(label);throw new Exception(label);}checks++;Debug.Log("[FourTransfer] PASS "+label);}
    void Fail(string label){File.WriteAllText("Logs/FourTransfer-"+role+"-FAIL.txt",label);Debug.LogError(label);Application.Quit(2);}
    void OnDestroy(){SceneManager.sceneLoaded-=Loaded;}
}
#endif
