using Unity.Netcode;
using UnityEngine;

public partial class NightTimeManager
{
    const float SpeakerRange = 40f;
    const float SpeakerCooldown = 8f;
    float nextSpeakerUse;

    internal void RequestSpeaker(int channel, PlayerController player)
    {
        if (!IsNetworkSessionActive()) ActivateSpeaker(channel, player);
        else if (IsSpawned) ActivateSpeakerServerRpc(channel);
    }

    [ServerRpc(RequireOwnership = false)]
    void ActivateSpeakerServerRpc(int channel, ServerRpcParams rpc = default)
    {
        if (NetworkManager.ConnectedClients.TryGetValue(rpc.Receive.SenderClientId, out var client) &&
            client.PlayerObject != null)
            ActivateSpeaker(channel, client.PlayerObject.GetComponent<PlayerController>());
    }

    void ActivateSpeaker(int channel, PlayerController crew)
    {
        if (securityConsole == null || crew == null || crew.GetComponent<OxygenSystem>()?.IsDead() == true ||
            NightEnded || NightTransition.BlocksGameplay || Time.unscaledTime < nextSpeakerUse ||
            channel < 0 || channel >= securityConsole.stations.Length ||
            !securityConsole.AtAudioTerminal(crew.transform)) return;

        var position = securityConsole.SpeakerPosition(channel);
        if (!StorySpeaker(channel) && (securityConsole.Drill == null || !securityConsole.Drill.TryPaySpeaker())) return;
        nextSpeakerUse = Time.unscaledTime + SpeakerCooldown;
        var listener = BlindLungeMonster.Instance;
        if (listener != null && listener.gameObject.scene == gameObject.scene)
            listener.HearNoise(position, SpeakerRange, true);
        foreach (var monster in FindObjectsByType<ZombieAI>(FindObjectsSortMode.None))
            if (monster.gameObject.scene == gameObject.scene)
                monster.HearSpeaker(position, SpeakerRange);
        if (IsNetworkSessionActive()) SpeakerPlayedClientRpc(channel);
        else securityConsole.PlaySpeaker(channel);
    }

    [ClientRpc]
    void SpeakerPlayedClientRpc(int channel) => securityConsole?.PlaySpeaker(channel);
}
