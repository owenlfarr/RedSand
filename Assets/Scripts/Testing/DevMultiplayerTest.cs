#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Networking;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

// Run three copies of the development build: -devPartyTest host/client1/client2.
public sealed class DevMultiplayerTest : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    bool StoryTest => Array.IndexOf(Environment.GetCommandLineArgs(),"-storySweep")>=0;
    string role; NetworkManager manager; RelayPartyManager party; DevPlay dev;
    bool configured, finished, finishedFilm; float nextReport; int checks;
    readonly Dictionary<ulong, string> reports = new Dictionary<ulong, string>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-devPartyTest");
        if (i < 0 || i + 1 >= args.Length) return;
        var go = new GameObject("Dev multiplayer regression"); DontDestroyOnLoad(go);
        go.AddComponent<DevMultiplayerTest>().role = args[i + 1];
    }
    object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Private).Invoke(target, args);
    void Field(string name, object value) => typeof(DevPlay).GetField(name, Private).SetValue(dev, value);
    IEnumerator Start()
    {
        Directory.CreateDirectory("Logs/DevMultiplayer");
        Application.runInBackground = true; Application.targetFrameRate = 25; QualitySettings.vSyncCount = 0;
        yield return null; yield return null;
        manager = NetworkManager.Singleton; party = FindFirstObjectByType<RelayPartyManager>(); dev = FindFirstObjectByType<DevPlay>();
        manager.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 17879, "127.0.0.1");
        Call(party, "ConfigureLobbyConnectionApproval", manager);
        Check(role == "host" ? manager.StartHost() : manager.StartClient(), "transport starts");
        manager.CustomMessagingManager.RegisterNamedMessageHandler("DevTestReport", Report);
        manager.CustomMessagingManager.RegisterNamedMessageHandler("DevTestDone", Done);
        if (role == "host") StartCoroutine(StoryTest?StorySweep():RunHost());
        yield return new WaitForSecondsRealtime(StoryTest?900:300); if (!finished) Fail("watchdog expired");
    }
    void Update()
    {
        // A normal ending shuts down NGO before loading the local menu.
        if (finishedFilm && !finished && SceneManager.GetActiveScene().name=="MainMenu")
        {
            Debug.Log("[DevTest] PASS remote return");finished=true;Application.Quit();return;
        }
        if (manager == null || !manager.IsConnectedClient || finished) return;
        var obj = manager.LocalClient?.PlayerObject;
        if (!configured && role == "client1" && obj != null && DevPlay.Active && !NightTransition.BlocksGameplay)
        {
            configured = true;
            Field("infiniteOxygen", false); Field("ignoreMonsters", true); Field("invincible", false); Field("speedIndex", 2);
            Call(dev, "ApplySpeed"); Call(dev, "Refresh");
            Check(!DevPlay.WorldToolsAllowed, "client cannot change world");
            var weather = NightTimeManager.Instance.Weather;
            Call(dev, "Weather", NightWeather.StaticStorm);
            Check(weather.Equals(NightTimeManager.Instance.Weather), "client weather action denied");
        }
        if (role!="host" && NightTimeManager.Instance is { InEpilogue:true } clock && clock.Record.phase==NightTimeManager.Broadcast) finishedFilm=true;
        if (role == "host" || Time.realtimeSinceStartup < nextReport) return;
        nextReport = Time.realtimeSinceStartup + .25f;
        bool ready = obj != null && obj.GetComponent<PlayerController>()?.PresentationReady == true && !NightTransition.BlocksGameplay;
        string report = (ready ? SceneManager.GetActiveScene().name : SceneManager.GetActiveScene().name == "MainMenu" ? "MainMenu" : "loading") + "|" + DevPlay.Active;
        if (StoryTest && ready) report+="|"+obj.IsOwner+"|"+NightTimeManager.Instance.Record.seed+"|"+NightTimeManager.Instance.Record.phase;
        else if (ready) report += "|" + DevPlay.HiddenFromMonsters(obj) + "|" + DevPlay.IsInvincible(obj) + "|" + (int)NightTimeManager.Instance.Weather.Kind;
        using (var w = new FastBufferWriter(256, Allocator.Temp)) { w.WriteValueSafe(report); manager.CustomMessagingManager.SendNamedMessage("DevTestReport", NetworkManager.ServerClientId, w); }
    }
    void Report(ulong sender, FastBufferReader reader) { reader.ReadValueSafe(out string report); reports[sender] = report; }
    bool Ready(string scene) => SceneManager.GetActiveScene().name == scene && !NightTransition.BlocksGameplay && manager.ConnectedClientsList.Count == 3 &&
        manager.ConnectedClientsList.All(c => c.PlayerObject != null) && reports.Count == 2 && reports.Values.All(r => r.StartsWith(scene + "|True"));
    IEnumerator StorySweep()
    {
        yield return Wait(()=>manager.ConnectedClientsList.Count==3 && reports.Count==2,"story crew",60);
        var args=Environment.GetCommandLineArgs();
        int first=int.Parse(args[Array.IndexOf(args,"-storySweep")+1]);
        string Scene(int n)=>n==1?"Night1_MultiplayerTest":"Night "+n;
        Call(dev,"LaunchNetworkTest",Scene(first));
        int seed=0;
        for(int n=first;n<=9;n++)
        {
            yield return Wait(()=>Ready(Scene(n)) && NightTimeManager.Instance!=null && NightTimeManager.Instance.Record.seed!=0,"arrival "+n,125);
            var c=NightTimeManager.Instance;
            if(seed==0)seed=c.Record.seed;
            Check(c.secondsPerHour==60 && c.Story && c.Record.seed==seed && c.Chapter==n,"chapter and seed "+n);
            yield return Wait(()=>reports.Values.All(r=>r.EndsWith("|True|"+seed+"|0")),"remote owner and seed "+n,15);
            Check(manager.ConnectedClientsList.All(p=>p.PlayerObject.IsSpawned && p.ClientId==p.PlayerObject.OwnerClientId),"ownership "+n);
            yield return new WaitForSecondsRealtime(1);
            if(n==3 || n==7)Check(FindFirstObjectByType<DrillSystem>()!=null,"drill present "+n);
            if(n==6)c.Choose(false);
            if(n==7)
            {
                Check(c.HasLight,"roof light carried");
                c.Choose(true);
                yield return Wait(()=>c.HasTrench && FindFirstObjectByType<DrillSystem>().RelocationBlocksDrilling,"survey relocation",6);
            }
            if(n==8)Check(c.HasLight && c.HasTrench,"survey choices carried");
            if(n==3)manager.ConnectedClientsList.Last().PlayerObject.GetComponent<NetworkOxygenState>().IsDead.Value=true;
            if(n==4)Check(manager.ConnectedClientsList.All(v=>!v.PlayerObject.GetComponent<NetworkOxygenState>().IsDead.Value),"spectators return after dawn");
            if(n<9)
            {
                Check(c.nextSceneName==Scene(n+1),"next destination "+n);
                c.useCustomEndingTime=true;c.endingSequenceTriggerTime=c.ShiftSeconds+.5f;
            }
        }
        var clock=NightTimeManager.Instance;
        // Exercise the real 08:00 boundary including AdvanceHour and EndNight.
        typeof(NightTimeManager).GetField("hourTimer", Private).SetValue(clock,600f);
        typeof(NightTimeManager).GetField("totalElapsedTime", Private).SetValue(clock,600f);
        yield return Wait(()=>reports.Values.All(r=>r.EndsWith("|"+seed+"|1")),"walk synchronized",25);
        Check(!FindFirstObjectByType<ZombieAI>() && !FindFirstObjectByType<SandStalker>(),"silent surface");
        var player=clock.CurrentPlayer;
        var presentation=clock.GetComponent<StoryPresentation>();
        clock.WalkAction(4);
        Check(clock.Record.phase==1,"early remote radio blocked");
        presentation.Cross(clock.Record.lid+Vector3.up*1.6f);
        yield return new WaitForSecondsRealtime(.5f);clock.WalkAction(1);
        yield return Wait(()=>player.transform.position.y< -90,"lid enters lower shell",8);
        yield return new WaitForSecondsRealtime(1);
        Check(player.transform.position.y> -114 && player.transform.position.y< -90,"floor before corner");
        presentation.Cross(StoryWorld.Wall+new Vector3(1,-1,7));
        yield return Wait(()=>reports.Values.All(r=>r.EndsWith("|"+seed+"|2")),"discovery synchronized",20);
        presentation.Cross(StoryWorld.Exit);
        clock.WalkAction(2);
        yield return Wait(()=>player.transform.position.y> -90,"hatch returns to surface",8);
        presentation.Cross(clock.radio.position+Vector3.right*3);
        clock.WalkAction(4);
        yield return Wait(()=>reports.Values.All(r=>r.EndsWith("|"+seed+"|3")),"film synchronized",15);
        yield return Wait(()=>SceneManager.GetActiveScene().name=="MainMenu","film returns to menu",140);
        finished=true;
        File.WriteAllText("Logs/DevMultiplayer/Story-PASS.txt","PASS "+checks+" host + two clients, chapter "+first+" to broadcast.");
        yield return new WaitForSecondsRealtime(2);Application.Quit();
    }
    IEnumerator RunHost()
    {
        yield return Wait(() => manager.ConnectedClientsList.Count == 3 && reports.Count == 2, "three peers join lobby", 60);
        Check(!DevPlay.Active, "ordinary lobby has no dev permissions");
        Call(dev, "HandleRequest", manager.LocalClientId, (byte)1, (byte)31);
        Check(!DevPlay.Active, "personal settings cannot enable dev session");
        Call(dev, "LaunchNetworkTest", "Night1_MultiplayerTest");
        yield return Wait(() => Ready("Night1_MultiplayerTest"), "three owned players reach dev Night 1", 120);
        yield return Wait(() => manager.ConnectedClientsList.Count(c => DevPlay.HiddenFromMonsters(c.PlayerObject)) == 1, "one client's invisible flag reaches host", 10);
        var hidden = manager.ConnectedClientsList.Single(c => DevPlay.HiddenFromMonsters(c.PlayerObject)).PlayerObject;
        var ordinary = manager.ConnectedClientsList.First(c => c.PlayerObject != hidden).PlayerObject;
        Check(manager.ConnectedClientsList.Select(c => c.PlayerObject.NetworkObjectId).Distinct().Count() == 3, "three distinct owners");
        Check(DevPlay.IsInvincible(hidden) && !DevPlay.IsInvincible(ordinary), "invulnerability isolated to invisible player");
        Check(!DevPlay.HasInfiniteOxygen(hidden) && DevPlay.HasInfiniteOxygen(ordinary), "oxygen toggles isolated");
        hidden.GetComponent<OxygenSystem>().ApplyDeathWithoutOxygenIntro();
        Check(!hidden.GetComponent<NetworkOxygenState>().IsDead.Value, "host rejects hidden player's death");
        var eye = FindFirstObjectByType<EyeMonster>();
        if (eye != null) Check(!(bool)Call(eye, "Alive", hidden), "eye ignores hidden client");
        var watcher = FindFirstObjectByType<PowerStationWatcher>();
        if (watcher != null) Check(!watcher.IsEligible(hidden), "watcher ignores hidden client");
        Call(dev, "Weather", NightWeather.StaticStorm);
        yield return Wait(() => reports.Values.All(r => r.EndsWith("|" + (int)NightWeather.StaticStorm)), "host weather replicated to both clients", 10);
        Call(dev, "Weather", NightWeather.None);
        NetworkLevelProgression.Instance.TransferToLevel("Night 2", false);
        yield return Wait(() => Ready("Night 2"), "dev party transfers to Night 2", 90);
        Check(manager.ConnectedClientsList.Count(c => DevPlay.HiddenFromMonsters(c.PlayerObject)) == 1, "personal flags survive new player objects");
        Call(dev, "RestartNight");
        yield return new WaitForSecondsRealtime(2);
        yield return Wait(() => Ready("Night 2") && !NetworkLevelProgression.Instance.IsTransferring, "host reset reloads night for crew", 90);
        party.ReturnPartyToLobbyAfterWipe();
        yield return Wait(() => SceneManager.GetActiveScene().name == "MainMenu" && reports.Values.All(r => r == "MainMenu|False"), "return to lobby clears dev state on both clients", 45);
        Check(!DevPlay.Active && DevPlay.NetworkStartingScene == null, "host dev state reset");
        finished = true;
        using (var w = new FastBufferWriter(1, Allocator.Temp)) manager.CustomMessagingManager.SendNamedMessageToAll("DevTestDone", w);
        File.WriteAllText("Logs/DevMultiplayer/host-PASS.txt", "PASS " + checks + " ownership, authority, flags, weather, transitions and reset checks.");
        yield return new WaitForSecondsRealtime(1); Application.Quit();
    }
    void Done(ulong sender, FastBufferReader reader) { if (role == "host") return; finished = true; File.WriteAllText("Logs/DevMultiplayer/" + role + "-PASS.txt", "PASS owned player, host state, night transfers and clean lobby reset."); Application.Quit(); }
    IEnumerator Wait(Func<bool> test, string label, float seconds) { float until = Time.realtimeSinceStartup + seconds; while (!test() && Time.realtimeSinceStartup < until) yield return null; Check(test(), label); }
    void Check(bool pass, string label) { if (!pass) { Fail(label); throw new Exception(label); } checks++; Debug.Log("[DevTest] PASS " + label); }
    void Fail(string label) { finished = true; File.WriteAllText("Logs/DevMultiplayer/" + role + "-FAIL.txt", label); Debug.LogError(label); Application.Quit(1); }
}
#endif
