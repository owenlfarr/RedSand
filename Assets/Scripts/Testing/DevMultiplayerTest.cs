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

// -devPartyTest host/client1/client2. Add client3 and -fullCrew on all four instances to fill the lobby.
public sealed class DevMultiplayerTest : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    int CrewSize => fullCrew ? RelayPartyManager.LobbyPlayerLimit : 3;
    bool fullCrew, northCheck, sentTrack;
    bool StoryTest => Array.IndexOf(Environment.GetCommandLineArgs(),"-storySweep")>=0;
    string role; NetworkManager manager; RelayPartyManager party; DevPlay dev;
    bool lockerCheck, lockerPass;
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
        northCheck=Array.IndexOf(Environment.GetCommandLineArgs(),"-northCheck")>=0;
        fullCrew=Array.IndexOf(Environment.GetCommandLineArgs(),"-fullCrew")>=0;
        Directory.CreateDirectory("Logs/DevMultiplayer");
        Application.runInBackground = true; Application.targetFrameRate = 25; QualitySettings.vSyncCount = 0;
        yield return null; yield return null;
        manager = NetworkManager.Singleton; party = FindFirstObjectByType<RelayPartyManager>(); dev = FindFirstObjectByType<DevPlay>();
        manager.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 17879, "127.0.0.1");
        Call(party, "ConfigureLobbyConnectionApproval", manager);
        Check(role == "host" ? manager.StartHost() : manager.StartClient(), "transport starts");
        manager.CustomMessagingManager.RegisterNamedMessageHandler("DevTestReport", Report);
        manager.CustomMessagingManager.RegisterNamedMessageHandler("DevTestDone", Done);
        lockerCheck=Array.IndexOf(Environment.GetCommandLineArgs(),"-lockerCheck")>=0;
        if (lockerCheck) StartCoroutine(LockerSweep());
        else if (role == "host") StartCoroutine(StoryTest?StorySweep():RunHost());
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
        if (StoryTest && obj && NightTimeManager.Instance is { Chapter:1 } && !NightTransition.BlocksGameplay && !lockerPass)
        {
            obj.GetComponent<OxygenSystem>().SetFlashlightEnabled(true);
            lockerPass=true;
        }
        if (StoryTest && NightTimeManager.Instance is { CoinIntermissionActive:true } voteClock)
            Call(voteClock,"ChooseCoin",voteClock.Chapter%2==1);
        if (role!="host" && NightTimeManager.Instance is { InEpilogue:true } ending && ending.Record.phase==NightTimeManager.Broadcast) finishedFilm=true;
        if (role == "host" || Time.realtimeSinceStartup < nextReport) return;
        nextReport = Time.realtimeSinceStartup + .25f;
        bool ready = obj != null && obj.GetComponent<PlayerController>()?.PresentationReady == true && !NightTransition.BlocksGameplay;
        string report = (ready ? SceneManager.GetActiveScene().name : SceneManager.GetActiveScene().name == "MainMenu" ? "MainMenu" : "loading") + "|" + DevPlay.Active;
        if (lockerCheck && ready)
        {
            report+="|"+lockerPass+"|"+PowerSystem.Instance.IsPowerOut;
            if(NightTimeManager.Instance.Chapter==2) report+="|"+FindObjectsByType<ZombieAI>(FindObjectsSortMode.None).Length;
        }
        else if (StoryTest && ready)
        {
            var clock=NightTimeManager.Instance;
            report+="|"+obj.IsOwner+"|"+clock.Record.seed+"|"+clock.Record.phase;
            if (northCheck && clock.NorthWatch && clock.TrackAvailable && role=="client3")
            {
                var console=FindFirstObjectByType<SCameraNightVisionInteraction>();
                if (!sentTrack)
                {
                    clock.GetComponent<StoryPresentation>().Cross(console.ConsolePoint.position+Vector3.up);
                    sentTrack=true;
                }
                else clock.SaveNorthTrack(3);
            }
            if (northCheck && clock.TrackSaved) report+="|saved="+clock.Sector;
            if(clock.WeatherReserved) report+="|weather="+clock.Weather.Kind+"|hunter="+(FindFirstObjectByType<ZombieAI>()!=null);
        }
        else if (ready) report += "|" + DevPlay.HiddenFromMonsters(obj) + "|" + DevPlay.IsInvincible(obj) + "|" + (int)NightTimeManager.Instance.Weather.Kind;
        using (var w = new FastBufferWriter(256, Allocator.Temp)) { w.WriteValueSafe(report); manager.CustomMessagingManager.SendNamedMessage("DevTestReport", NetworkManager.ServerClientId, w); }
    }
    void Report(ulong sender, FastBufferReader reader) { reader.ReadValueSafe(out string report); reports[sender] = report; }
    bool Ready(string scene) => SceneManager.GetActiveScene().name == scene && !NightTransition.BlocksGameplay && manager.ConnectedClientsList.Count == CrewSize &&
        manager.ConnectedClientsList.All(c => c.PlayerObject != null) && reports.Count == CrewSize-1 && reports.Values.All(r => r.StartsWith(scene + "|True"));
    IEnumerator LockerSweep()
    {
        if (role=="host")
        {
            yield return Wait(()=>manager.ConnectedClientsList.Count==CrewSize && reports.Count==CrewSize-1,"locker crew",60);
            Call(dev,"LaunchNetworkTest","Night1_MultiplayerTest");
        }
        yield return Wait(()=>NightTimeManager.Instance && NightTimeManager.Instance.Chapter==1 &&
            !NightTransition.BlocksGameplay && NightTimeManager.Instance.CurrentPlayer &&
            NightTimeManager.Instance.CurrentPlayer.PresentationReady,"owned player ready",120);
        var clock=NightTimeManager.Instance;
        var actor=clock.CurrentPlayer;
        var motor=actor.GetComponent<NetworkPlayerMovementState>();
        var view=actor.playerCamera;
        var parent=view.parent;
        var lockers=FindObjectsByType<LockerInteractionNew>(FindObjectsSortMode.None).OrderBy(l=>l.transform.position.x)
            .ThenBy(l=>l.transform.position.z).ToArray();
        Check(lockers.Length>=CrewSize && actor.IsOwner,"distinct lockers and owned player");
        var locker=lockers[role=="host"?0:role=="client1"?1:role=="client2"?2:3];
        var point=locker.transform.position;
        var toward=Vector3.ProjectOnPlane(new Vector3(2159,61,1228)-point,Vector3.up).normalized;
        clock.GetComponent<StoryPresentation>().Cross(point+toward*3+Vector3.up*2);
        yield return new WaitForSecondsRealtime(1);
        for(int i=0;i<3;i++)
        {
            var position=view.localPosition;
            locker.Interact();
            yield return Wait(()=>LockerInteractionNew.LocalPlayerHidden && locker.IsPlayerHidden() &&
                !motor.MovementEnabled.Value,"hidden with server movement lock",5);
            Call(locker,"EnterLockerLocal",0); // duplicate delivery cannot replace the saved view
            yield return new WaitForSecondsRealtime(.2f);
            locker.Interact();
            foreach(var other in lockers)other.Interact();
            yield return Wait(()=>!LockerInteractionNew.LocalPlayerHidden && !locker.IsPlayerHidden() &&
                motor.MovementEnabled.Value,"exit releases movement",5);
            yield return new WaitForSecondsRealtime(.25f);
            Check(view.parent==parent && Vector3.Distance(view.localPosition,position)<.3f &&
                actor.enabled && (bool)Call(actor,"CanProcessLocalInput"),"view and input restored "+i);
        }
        // Hold a real owner pitch until the server observes the animated remote rig.
        typeof(PlayerController).GetField("verticalRotation",Private).SetValue(actor,62f);
        actor.GetComponent<OxygenSystem>().SetFlashlightEnabled(true);
        lockerPass=true;
        if(role!="host")yield break;
        yield return Wait(()=>reports.Values.All(v=>v.EndsWith("|True|False")) && reports.Count==CrewSize-1,"remote lockers pass",15);
        yield return Wait(()=>manager.ConnectedClientsList.All(p=>{
            var body=p.PlayerObject.GetComponent<PlayerBodyAnimator>();
            var mount=(Transform)typeof(PlayerBodyAnimator).GetField("lampMount",Private).GetValue(body);
            var spot=p.PlayerObject.GetComponent<OxygenSystem>().WeatherFlashlight;
            return mount && spot && body.LampAligned;
        }),"all helmet lamps and beams aligned",8);
        var bend=typeof(PlayerBodyAnimator).GetField("bend",Private);
        yield return Wait(()=>manager.ConnectedClientsList.All(c=>
            c.PlayerObject.GetComponent<PlayerController>().GetCameraPitch()>50f &&
            (float)bend.GetValue(c.PlayerObject.GetComponent<PlayerBodyAnimator>())>10f),"owner pitch drives all rigs",8);
        var elapsed=typeof(NightTimeManager).GetField("totalElapsedTime",Private);
        elapsed.SetValue(clock,418f);
        yield return new WaitForSecondsRealtime(.7f);
        Check(!PowerSystem.Instance.IsPowerOut,"no early outage");
        yield return Wait(()=>PowerSystem.Instance.IsPowerOut && reports.Values.All(v=>v.EndsWith("|True|True")),"05:00 outage all peers",6);
        PowerSystem.Instance.RestorePower();
        elapsed.SetValue(clock,537f);
        yield return new WaitForSecondsRealtime(2);
        Check(!PowerSystem.Instance.IsPowerOut && reports.Values.All(v=>v.EndsWith("|True|False")),"repair persists on all peers");
        NetworkLevelProgression.Instance.TransferToLevel("Night 2",false);
        yield return Wait(()=>Ready("Night 2"),"locker crew reaches Night 2",110);
        clock=NightTimeManager.Instance;
        float outage=clock.Variant%2==0 ? 180 : 60;
        elapsed.SetValue(clock,outage);
        yield return Wait(()=>PowerSystem.Instance.IsPowerOut && reports.Values.All(r=>r.EndsWith("|True|0")),"Night 2 outage without Skinwalker",6);
        PowerSystem.Instance.RestorePower();
        elapsed.SetValue(clock,outage+56);
        yield return new WaitForSecondsRealtime(1);
        Check(!FindFirstObjectByType<ZombieAI>() && reports.Values.All(r=>r.EndsWith("|False|0")),"no early hunt");
        yield return Wait(()=>FindObjectsByType<ZombieAI>(FindObjectsSortMode.None).Length==1 &&
            reports.Values.All(r=>r.EndsWith("|False|1")),"one Skinwalker after an hour on all peers",7);
        using(var w=new FastBufferWriter(1,Allocator.Temp)) manager.CustomMessagingManager.SendNamedMessageToAll("DevTestDone",w);
        finished=true;
        Debug.Log("[DevTest] PASS locker and outage sweep");
        yield return new WaitForSecondsRealtime(1);Application.Quit();
    }
    IEnumerator VerifyVotes(NightTimeManager clock)
    {
        var state=typeof(NightTimeManager).GetProperty("CoinVote",Private);
        yield return Wait(()=>{
            var vote=(CoinVoteState)state.GetValue(clock);
            return vote.Crew==CrewSize && vote.Flip+vote.Skip==CrewSize;
        },"votes from "+CrewSize+" players on "+clock.Chapter,20);
    }
    IEnumerator StorySweep()
    {
        yield return Wait(()=>manager.ConnectedClientsList.Count==CrewSize && reports.Count==CrewSize-1,"story crew",60);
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
            yield return Wait(()=>reports.Values.All(r=>r.EndsWith("|True|"+seed+"|0"+(northCheck && n==5 ? "|saved="+c.Sector : ""))),"remote owner and seed "+n,15);
            Check(manager.ConnectedClientsList.All(p=>p.PlayerObject.IsSpawned && p.ClientId==p.PlayerObject.OwnerClientId),"ownership "+n);
            yield return new WaitForSecondsRealtime(1);
            if(n==1)
            {
                yield return new WaitForSecondsRealtime(2);
                foreach(var peer in manager.ConnectedClientsList)
                {
                    var p=peer.PlayerObject;
                    var body=p.GetComponent<PlayerBodyAnimator>();
                    var life=p.GetComponent<OxygenSystem>();
                    Debug.Log($"[Lamp] {p.OwnerClientId} network={life.IsFlashlightEnabledNetwork.Value} light={life.WeatherFlashlight!=null} aligned={body.LampAligned}");
                }
            }
            if(n>=2) Check(FindFirstObjectByType<ZombieAI>() || FindFirstObjectByType<EyeMonster>() ||
                FindFirstObjectByType<BlindLungeMonster>(), "opening threat "+n);
            if(n==3 || n==7)Check(FindFirstObjectByType<DrillSystem>()!=null,"drill present "+n);
            if(northCheck && n==4)
            {
                Check(c.WorkOrder=="" && c.Choice=="","no HUD assignment");
                c.SaveNorthTrack(3);
                Check(!c.TrackSaved,"no track before crossing");
                typeof(NightTimeManager).GetField("totalElapsedTime",Private).SetValue(c,180f);
                yield return Wait(()=>c.TrackAvailable,"north motion acquired",20);
                c.SaveNorthTrack(0);
                Check(!c.TrackSaved,"other feed rejected");
                yield return Wait(()=>c.TrackSaved && reports.Values.All(r=>r.EndsWith("|saved="+c.Sector)),
                    "remote operator routed shared track",18);
            }
            if(northCheck && n==5)
            {
                yield return Wait(()=>c.TrackReserve && reports.Values.All(r=>r.EndsWith("|saved="+c.Sector)),
                    "crew carried direction and reserve",10);
                var console=FindFirstObjectByType<SCameraNightVisionInteraction>();
                Check((int)typeof(SCameraNightVisionInteraction).GetField("speakerChannel",Private).GetValue(console)==c.Sector,
                    "matching approach selected");
                typeof(NightTimeManager).GetField("totalElapsedTime",Private).SetValue(c,125f);
                for(int i=0;i<3;i++) Check((bool)Call(c,"StorySpeaker",c.Sector),"free pulse "+i);
                Check(!c.FreePulse(c.Sector),"reserve spent once");
                using(var done=new FastBufferWriter(1,Allocator.Temp)) manager.CustomMessagingManager.SendNamedMessageToAll("DevTestDone",done);
                finished=true;
                Debug.Log("[DevTest] PASS north handoff");
                yield return new WaitForSecondsRealtime(1);Application.Quit();yield break;
            }
            if(!northCheck && (n==3 || n==4))
            {
                var timer=typeof(NightTimeManager).GetField("totalElapsedTime",Private);
                timer.SetValue(c,n==3 ? 93f : 32f);
                yield return Wait(()=>FindFirstObjectByType<ZombieAI>()!=null,"active hunter "+n,5);
                var hunter=FindFirstObjectByType<ZombieAI>();
                yield return Wait(()=>Vector3.Distance(hunter.transform.position,hunter.roamDestinationTarget.position)<=20,
                    "hunter in defense range "+n,40);
                var window=NightTimeManager.PlanHazards(n,seed)[0];
                timer.SetValue(c,(float)window.start);
                yield return Wait(()=>c.WeatherReserved && reports.Values.All(r=>r.EndsWith("|weather="+window.weather+"|hunter=True")),
                    "shared patrol and weather "+n,8);
                c.SetDevWeather(default);
            }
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
                yield return Wait(()=>c.CoinIntermissionActive,"dawn vote "+n,8);
                yield return VerifyVotes(c);
            }
        }
        var clock=NightTimeManager.Instance;
        // Exercise the real 08:00 boundary including AdvanceHour and EndNight.
        typeof(NightTimeManager).GetField("hourTimer", Private).SetValue(clock,600f);
        typeof(NightTimeManager).GetField("totalElapsedTime", Private).SetValue(clock,600f);
        yield return Wait(()=>clock.CoinIntermissionActive,"final vote before walk",8);
        yield return VerifyVotes(clock);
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
        File.WriteAllText("Logs/DevMultiplayer/Story-PASS.txt","PASS "+checks+" players="+CrewSize+", chapter "+first+" to broadcast.");
        yield return new WaitForSecondsRealtime(2);Application.Quit();
    }
    IEnumerator RunHost()
    {
        yield return Wait(() => manager.ConnectedClientsList.Count == CrewSize && reports.Count == CrewSize-1, "all peers join lobby", 60);
        Check(!DevPlay.Active, "ordinary lobby has no dev permissions");
        Call(dev, "HandleRequest", manager.LocalClientId, (byte)1, (byte)31);
        Check(!DevPlay.Active, "personal settings cannot enable dev session");
        Call(dev, "LaunchNetworkTest", "Night1_MultiplayerTest");
        yield return Wait(() => Ready("Night1_MultiplayerTest"), "all owned players reach dev Night 1", 120);
        yield return Wait(() => manager.ConnectedClientsList.Count(c => DevPlay.HiddenFromMonsters(c.PlayerObject)) == 1, "one client's invisible flag reaches host", 10);
        var hidden = manager.ConnectedClientsList.Single(c => DevPlay.HiddenFromMonsters(c.PlayerObject)).PlayerObject;
        var ordinary = manager.ConnectedClientsList.First(c => c.PlayerObject != hidden).PlayerObject;
        Check(manager.ConnectedClientsList.Select(c => c.PlayerObject.NetworkObjectId).Distinct().Count() == CrewSize, "distinct owners");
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
