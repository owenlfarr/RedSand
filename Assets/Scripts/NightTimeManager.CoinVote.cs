using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

internal enum CoinStage : byte { Inactive, Voting, Skipped, Astronaut, Planet, Skull, Dawn }

internal struct CoinVoteState : INetworkSerializable, IEquatable<CoinVoteState>
{
    public CoinStage Stage;
    public int Flip, Skip, Crew, Before, After;
    public double Deadline;
    public bool Tie;
    public ulong SkullVictim;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Stage);
        serializer.SerializeValue(ref Flip);
        serializer.SerializeValue(ref Skip);
        serializer.SerializeValue(ref Crew);
        serializer.SerializeValue(ref Before);
        serializer.SerializeValue(ref After);
        serializer.SerializeValue(ref Deadline);
        serializer.SerializeValue(ref Tie);
        serializer.SerializeValue(ref SkullVictim);
    }

    public bool Equals(CoinVoteState other) => Stage == other.Stage && Flip == other.Flip &&
        Skip == other.Skip && Crew == other.Crew && Before == other.Before && After == other.After &&
        Deadline == other.Deadline && Tie == other.Tie && SkullVictim == other.SkullVictim;
}

public partial class NightTimeManager
{
    internal const double VoteSeconds = 30.0;
    internal const double DawnSeconds = 2.65;
    internal const double CoinResultSeconds = 3.8;
    internal const double CoinSpinSeconds = 2.1;
    private readonly NetworkVariable<CoinVoteState> coinVoteNetwork = new NetworkVariable<CoinVoteState>();
    private readonly Dictionary<ulong, bool> coinVotes = new Dictionary<ulong, bool>();
    private CoinVoteState offlineCoinVote;
    private NightCoinPanel coinPanel;
    private bool localVoted;
    private CoinVoteState CoinVote => IsNetworkSessionActive() ? coinVoteNetwork.Value : offlineCoinVote;
    internal bool CoinIntermissionActive => CoinVote.Stage != CoinStage.Inactive;
    private double CoinTime => IsNetworkSessionActive() ? NetworkManager.ServerTime.Time : Time.unscaledTimeAsDouble;

    private bool CanOfferCoinVote()
    {
        if (!IsNetworkSessionActive())
            return FindFirstObjectByType<OxygenSystem>() is { } oxygen && !oxygen.IsDead();

        foreach (var client in NetworkManager.ConnectedClientsList)
            if (client.PlayerObject != null &&
                client.PlayerObject.GetComponent<NetworkOxygenState>() is { } life && !life.IsDead.Value)
                return true;
        return false;
    }

    private IEnumerator RunCoinVote()
    {
        DrillSystem.CancelForScene(gameObject.scene);
        var drill = FindFirstObjectByType<DrillSystem>();
        var stockpile = IsNetworkSessionActive() ? NetworkManager.GetComponent<DrillSessionStockpile>() : null;
        var inventory = stockpile != null ? stockpile.Materials : drill != null ? drill.Current : default;
        var state = new CoinVoteState { Stage = CoinStage.Dawn, Deadline = CoinTime + DawnSeconds, Before = inventory.Plasma };
        SetCoinVote(state);
        while (CoinTime < state.Deadline) yield return null;

        state.Stage = CoinStage.Voting;
        state.Deadline = CoinTime + VoteSeconds;
        CountCoinVotes(ref state);
        SetCoinVote(state);
        while (CoinTime < state.Deadline && state.Crew > 0 && state.Flip + state.Skip < state.Crew)
        {
            yield return null;
            CountCoinVotes(ref state);
            SetCoinVote(state);
        }

        state.Tie = state.Crew > 0 && state.Flip == state.Skip;
        bool flip = Story ? state.Flip > state.Crew / 2 : state.Flip > state.Skip || (state.Tie && UnityEngine.Random.Range(0, 2) == 0);
        state.Stage = flip ? RollCoinOutcome(UnityEngine.Random.Range(0, 100)) : CoinStage.Skipped;
        state.SkullVictim = ulong.MaxValue;
        inventory = stockpile != null ? stockpile.Materials : drill != null ? drill.Current : default;
        inventory.Enabled = false;
        state.Before = inventory.Plasma;
        inventory.Plasma = state.After = Story && state.Stage == CoinStage.Skull ? 0 : PlasmaAfterCoin(state.Before, state.Stage);
        if (stockpile != null) stockpile.Materials = inventory;
        if (!IsNetworkSessionActive() && NightTransition.IsNightScene(nextSceneName) &&
            Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            NightTransition.Instance.OfflineStockpileDestination = nextSceneName;
            NightTransition.Instance.OfflineStockpile = inventory;
        }

        state.Deadline = CoinTime + (flip ? CoinResultSeconds : 1.35);
        SetCoinVote(state);
        if (!Story && state.Stage == CoinStage.Skull)
        {
            double landing = state.Deadline - CoinResultSeconds + CoinSpinSeconds;
            while (CoinTime < landing) yield return null;
            state.SkullVictim = ClaimSkullVictim();
            SetCoinVote(state);
        }
        while (CoinTime < state.Deadline) yield return null;
        if (!Story && state.Stage == CoinStage.Skull && !CanOfferCoinVote())
        {
            if (!IsNetworkSessionActive())
            {
                NightTransition.Instance.OfflineStockpileDestination = null;
                yield return CompleteCampaign(false);
            }
            SetCoinVote(default);
            yield break;
        }
        if (Story && Chapter == 9)
        {
            SetCoinVote(default);
            BeginWalk();
            yield break;
        }
        ContinueAfterNight(false);
    }

    internal static CoinStage RollCoinOutcome(int roll) => roll == 0 ? CoinStage.Skull :
        UnityEngine.Random.Range(0, 2) == 0 ? CoinStage.Astronaut : CoinStage.Planet;

    private ulong ClaimSkullVictim()
    {
        if (!IsNetworkSessionActive())
        {
            var oxygen = FindFirstObjectByType<OxygenSystem>();
            if (oxygen == null || oxygen.IsDead()) return ulong.MaxValue;
            oxygen.ApplyDeathWithoutOxygenIntro();
            return 0;
        }

        var livingCrew = new List<NetworkOxygenState>();
        foreach (var client in NetworkManager.ConnectedClientsList)
            if (client.PlayerObject != null &&
                client.PlayerObject.TryGetComponent<NetworkOxygenState>(out var life) &&
                life.IsSpawned && !life.IsDead.Value && !DevPlay.IsInvincible(life))
                livingCrew.Add(life);

        if (livingCrew.Count == 0) return ulong.MaxValue;
        var victim = livingCrew[UnityEngine.Random.Range(0, livingCrew.Count)];
        victim.UseBlackDeathIntro.Value = false;
        victim.IsDead.Value = true;
        return victim.OwnerClientId;
    }

    internal static int PlasmaAfterCoin(int plasma, CoinStage stage) => stage switch
    {
        CoinStage.Astronaut => (int)Math.Min(int.MaxValue, plasma * 2L),
        CoinStage.Planet => plasma / 2,
        _ => plasma
    };

    private void SetCoinVote(CoinVoteState state)
    {
        if (IsNetworkSessionActive()) coinVoteNetwork.Value = state;
        else offlineCoinVote = state;
    }

    private void CountCoinVotes(ref CoinVoteState state)
    {
        state.Crew = state.Flip = state.Skip = 0;
        if (!IsNetworkSessionActive())
        {
            CountCoinVoter(0, ref state);
            return;
        }
        foreach (var client in NetworkManager.ConnectedClientsList)
            if (client.PlayerObject != null) CountCoinVoter(client.ClientId, ref state);
    }

    private void CountCoinVoter(ulong id, ref CoinVoteState state)
    {
        state.Crew++;
        if (!coinVotes.TryGetValue(id, out bool flip)) return;
        if (flip) state.Flip++;
        else state.Skip++;
    }

    private void ChooseCoin(bool flip)
    {
        if (localVoted || CoinVote.Stage != CoinStage.Voting || CoinTime >= CoinVote.Deadline) return;
        if (IsNetworkSessionActive() && NetworkManager.LocalClient?.PlayerObject == null) return;
        localVoted = true;
        if (IsNetworkSessionActive()) VoteOnCoinServerRpc(flip);
        else coinVotes.TryAdd(0, flip);
    }

    [ServerRpc(RequireOwnership = false)]
    private void VoteOnCoinServerRpc(bool flip, ServerRpcParams rpc = default)
    {
        ulong sender = rpc.Receive.SenderClientId;
        if (CoinVote.Stage == CoinStage.Voting && CoinTime < CoinVote.Deadline &&
            NetworkManager.ConnectedClients.TryGetValue(sender, out var client) && client.PlayerObject != null)
            coinVotes.TryAdd(sender, flip);
    }

    private void PresentCoinVote()
    {
        var state = CoinVote;
        if (state.Stage == CoinStage.Inactive)
        {
            CloseCoinVote();
            return;
        }
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
            (IsNetworkSessionActive() && !IsClient)) return;
        if (coinPanel == null) coinPanel = new NightCoinPanel(ChooseCoin);
        coinPanel.Draw(state, CoinTime, localVoted);
    }

    private void CloseCoinVote()
    {
        coinPanel?.Dispose();
        coinPanel = null;
    }
}
