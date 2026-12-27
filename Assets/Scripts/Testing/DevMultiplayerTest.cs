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
    string role; NetworkManager manager; RelayPartyManager party; DevPlay dev;
    bool configured, finished; float nextReport; int checks;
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
        if (role == "host") StartCoroutine(RunHost());
        yield return new WaitForSecondsRealtime(300); if (!finished) Fail("watchdog expired");
    }
    void Update()
    {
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
        if (role == "host" || Time.realtimeSinceStartup < nextReport) return;
        nextReport = Time.realtimeSinceStartup + .25f;
        bool ready = obj != null && obj.GetComponent<PlayerController>()?.PresentationReady == true && !NightTransition.BlocksGameplay;
        string report = (ready ? SceneManager.GetActiveScene().name : SceneManager.GetActiveScene().name == "MainMenu" ? "MainMenu" : "loading") + "|" + DevPlay.Active;
        if (ready) report += "|" + DevPlay.HiddenFromMonsters(obj) + "|" + DevPlay.IsInvincible(obj) + "|" + (int)NightTimeManager.Instance.Weather.Kind;
        using (var w = new FastBufferWriter(256, Allocator.Temp)) { w.WriteValueSafe(report); manager.CustomMessagingManager.SendNamedMessage("DevTestReport", NetworkManager.ServerClientId, w); }
    }
    void Report(ulong sender, FastBufferReader reader) { reader.ReadValueSafe(out string report); reports[sender] = report; }
    bool Ready(string scene) => SceneManager.GetActiveScene().name == scene && !NightTransition.BlocksGameplay && manager.ConnectedClientsList.Count == 3 &&
        manager.ConnectedClientsList.All(c => c.PlayerObject != null) && reports.Count == 2 && reports.Values.All(r => r.StartsWith(scene + "|True"));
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
