using Unity.Netcode;
using UnityEngine;

public partial class NightTimeManager
{
    readonly NetworkVariable<uint> failedCameras = new NetworkVariable<uint>();
    uint offlineFailures;
    SCameraNightVisionInteraction securityConsole;
    uint FailureMask => IsNetworkSessionActive() ? failedCameras.Value : offlineFailures;
    public bool CameraFailed(int channel) => channel >= 0 && channel < 32 && (FailureMask & (1u << channel)) != 0;
    void SetFailures(uint value)
    {
        if (IsNetworkSessionActive()) failedCameras.Value = value;
        else offlineFailures = value;
    }
    internal void RegisterSecurity(SCameraNightVisionInteraction console) => securityConsole = console;
    void RollCameraFailures()
    {
        if (securityConsole == null || (IsNetworkSessionActive() && (!IsSpawned || !IsServer))) return;
        uint mask = FailureMask;
        for (int i = 0; i < securityConsole.stations.Length && i < 32; i++)
            if ((mask & (1u << i)) == 0 && Random.Range(0,10) == 0) mask |= 1u << i;
        SetFailures(mask);
    }
    internal void RepairCamera(int channel, Transform localPlayer)
    {
        if (!IsNetworkSessionActive()) TryRepairCamera(channel, localPlayer);
        else if (IsSpawned) RepairCameraServerRpc(channel);
    }
    [ServerRpc(RequireOwnership = false)]
    void RepairCameraServerRpc(int channel, ServerRpcParams rpc = default)
    {
        if (NetworkManager.ConnectedClients.TryGetValue(rpc.Receive.SenderClientId, out var client) && client.PlayerObject != null)
            TryRepairCamera(channel, client.PlayerObject.transform);
    }
    void TryRepairCamera(int channel, Transform player)
    {
        if (securityConsole == null || !CameraFailed(channel) || channel >= securityConsole.stations.Length ||
            !securityConsole.stations[channel].InReach(player) || !player.TryGetComponent<PlayerController>(out var crew) ||
            !WeatherExposed(crew) || NightEnded || NightTransition.BlocksGameplay) return;
        if (securityConsole.Drill != null && securityConsole.Drill.TryPayCameraRepair())
            SetFailures(FailureMask & ~(1u << channel));
    }
}
