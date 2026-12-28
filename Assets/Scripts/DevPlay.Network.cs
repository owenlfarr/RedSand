using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class DevPlay
{
    const string RequestMessage = "RedSand.Dev.Request.v1", StateMessage = "RedSand.Dev.State.v1";
    const byte DefaultFlags = 1 | (1 << 3); // Oxygen and 3x speed, individually editable.
    readonly Dictionary<ulong, byte> devPlayers = new Dictionary<ulong, byte>();
    NetworkManager registeredManager;
    bool networkTest;
    bool receivedState;
    float nextSync;
    byte sentFlags = byte.MaxValue;
    public static string NetworkStartingScene { get; private set; }
    static bool Online => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    static Component LocalPlayer => Online ? NetworkManager.Singleton.LocalClient?.PlayerObject : instance?.player;
    static byte FlagsFor(Component target)
    {
        if (instance == null || target == null || !instance.networkTest || !Online) return 0;
        var obj = target.GetComponentInParent<NetworkObject>();
        return obj != null && obj.IsSpawned && instance.devPlayers.TryGetValue(obj.OwnerClientId, out byte flags) ? flags : (byte)0;
    }
    public static bool HiddenFromMonsters(Component target) => Online ? (FlagsFor(target) & 2) != 0 : SoloDev && instance.ignoreMonsters;
    public static bool IsInvincible(Component target) => Online ? (FlagsFor(target) & 6) != 0 : SoloDev && (instance.invincible || instance.ignoreMonsters);
    public static bool HasInfiniteOxygen(Component target) => Online ? (FlagsFor(target) & 1) != 0 : InfiniteOxygen;
    public static bool WorldToolsAllowed => Active && (!Online || NetworkManager.Singleton.IsServer);

    void UpdateNetworkTest()
    {
        var manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening)
        {
            if (registeredManager != null) { UnregisterNetworkTest(); Active = false; networkTest = false; devPlayers.Clear(); NetworkStartingScene = null; }
            return;
        }
        if (!manager.IsServer && !manager.IsConnectedClient) return;
        if (registeredManager != manager)
        {
            UnregisterNetworkTest(); registeredManager = manager;
            receivedState = false; nextSync = 0;
            manager.CustomMessagingManager.RegisterNamedMessageHandler(RequestMessage, ReceiveRequest);
            manager.CustomMessagingManager.RegisterNamedMessageHandler(StateMessage, ReceiveState);
            manager.OnClientDisconnectCallback += DevDisconnected;
            // Request a snapshot after our handlers exist (also covers late joiners).
            SendRequest(0, 0);
        }
        if (!manager.IsServer && !receivedState && Time.unscaledTime >= nextSync)
        {
            nextSync = Time.unscaledTime + 1f; SendRequest(0, 0);
        }
        Active = networkTest;
        if (!Active || !NightTransition.IsNightScene(SceneManager.GetActiveScene().name)) return;
        var owner = manager.LocalClient?.PlayerObject;
        var controller = owner != null && owner.IsSpawned ? owner.GetComponent<PlayerController>() : null;
        if (controller == null || controller == player) return;
        player = controller; walk = player.walkSpeed; sprint = player.sprintSpeed;
        spawn = player.transform.position; facing = player.transform.rotation;
        byte flags = devPlayers.TryGetValue(manager.LocalClientId, out var value) ? value : DefaultFlags;
        infiniteOxygen = (flags & 1) != 0; ignoreMonsters = (flags & 2) != 0; invincible = (flags & 4) != 0;
        speedIndex = (flags >> 3) & 3; sentFlags = byte.MaxValue;
        ApplySpeed(); if (ui != null) Destroy(ui); BuildTools();
    }
    void UnregisterNetworkTest()
    {
        if (registeredManager == null) return;
        registeredManager.OnClientDisconnectCallback -= DevDisconnected;
        registeredManager.CustomMessagingManager?.UnregisterNamedMessageHandler(RequestMessage);
        registeredManager.CustomMessagingManager?.UnregisterNamedMessageHandler(StateMessage);
        registeredManager = null;
    }
    void DevDisconnected(ulong id)
    {
        if (registeredManager != null && registeredManager.IsServer) { devPlayers.Remove(id); BroadcastState(); }
    }
    void SendRequest(byte command, byte flags)
    {
        if (registeredManager == null) return;
        if (registeredManager.IsServer) { HandleRequest(registeredManager.LocalClientId, command, flags); return; }
        using (var writer = new FastBufferWriter(2, Allocator.Temp))
        {
            writer.WriteValueSafe(command); writer.WriteValueSafe(flags);
            registeredManager.CustomMessagingManager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }
    }
    void ReceiveRequest(ulong sender, FastBufferReader reader)
    {
        if (registeredManager == null || !registeredManager.IsServer || !reader.TryBeginRead(2)) return;
        reader.ReadValueSafe(out byte command); reader.ReadValueSafe(out byte flags); HandleRequest(sender, command, flags);
    }
    void HandleRequest(ulong sender, byte command, byte flags)
    {
        if (!registeredManager.ConnectedClients.ContainsKey(sender)) return;
        if (command == 0)
        {
            if (networkTest && !devPlayers.ContainsKey(sender)) devPlayers[sender] = DefaultFlags;
            BroadcastState(); return;
        }
        // Never accept a target client ID: settings can only change the sender's player.
        if (command != 1 || !networkTest || flags > 31) return;
        devPlayers[sender] = flags; BroadcastState();
    }
    void BroadcastState()
    {
        if (registeredManager == null || !registeredManager.IsServer || !registeredManager.IsListening) return;
        using (var writer = new FastBufferWriter(8 + devPlayers.Count * 9, Allocator.Temp))
        {
            writer.WriteValueSafe(networkTest); writer.WriteValueSafe(devPlayers.Count);
            foreach (var pair in devPlayers) { writer.WriteValueSafe(pair.Key); writer.WriteValueSafe(pair.Value); }
            registeredManager.CustomMessagingManager?.SendNamedMessageToAll(StateMessage, writer, NetworkDelivery.ReliableSequenced);
        }
    }
    void ReceiveState(ulong sender, FastBufferReader reader)
    {
        if (registeredManager == null || registeredManager.IsServer || sender != NetworkManager.ServerClientId || !reader.TryBeginRead(5)) return;
        reader.ReadValueSafe(out bool enabled); reader.ReadValueSafe(out int count);
        if (count < 0 || count > 64 || !reader.TryBeginRead(count * 9)) return;
        receivedState = true; devPlayers.Clear(); networkTest = enabled; Active = enabled;
        for (int i = 0; i < count; i++) { reader.ReadValueSafe(out ulong id); reader.ReadValueSafe(out byte flags); devPlayers[id] = flags; }
    }
    void PublishPersonalSettings()
    {
        if (!Online || !networkTest) return;
        byte flags = (byte)((infiniteOxygen ? 1 : 0) | (ignoreMonsters ? 2 : 0) | (invincible ? 4 : 0) | (speedIndex << 3));
        if (flags == sentFlags) return; sentFlags = flags; SendRequest(1, flags);
    }
    void LaunchNetworkTest(string scene)
    {
        var manager = NetworkManager.Singleton;
        if (!manager.IsHost) { status.text = "The lobby host chooses and starts the dev night."; return; }
        var party = manager.GetComponent<Networking.RelayPartyManager>();
        if (party == null) { status.text = "Create a lobby first to start a party test."; return; }
        UpdateNetworkTest(); networkTest = Active = true; NetworkStartingScene = scene;
        devPlayers.Clear(); foreach (var client in manager.ConnectedClientsList) devPlayers[client.ClientId] = DefaultFlags;
        BroadcastState(); party.StartMatch();
        status.text = "Starting party dev test. Everyone gets ESC tools.";
    }
    void EndNetworkTest()
    {
        networkTest = false; NetworkStartingScene = null; devPlayers.Clear(); sentFlags = byte.MaxValue;
        if (Online && NetworkManager.Singleton.IsServer) BroadcastState();
    }
    bool CanControlWorld()
    {
        if (WorldToolsAllowed) return true;
        if (status != null) status.text = "Only the host can change shared world events.";
        return false;
    }
    void HostAction(System.Action action) { if (CanControlWorld()) action(); }
    void RestartNight()
    {
        if (Online)
        {
            var progression = Networking.NetworkLevelProgression.Instance;
            if (progression == null || progression.IsTransferring) return;
            foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
                if (client.PlayerObject != null && client.PlayerObject.TryGetComponent<NetworkOxygenState>(out var life)) life.IsDead.Value = false;
            progression.TransferToLevel(SceneManager.GetActiveScene().name, false);
        }
        else SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
    void LeaveTest()
    {
        if (Online) NetworkManager.Singleton.GetComponent<Networking.RelayPartyManager>()?.ReturnToMainMenuAfterMatch();
        else SceneManager.LoadScene("MainMenu");
    }
}
