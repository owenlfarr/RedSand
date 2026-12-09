using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public partial class NightTimeManager : NetworkBehaviour
{
    public static NightTimeManager Instance { get; private set; }

    [Header("Time Settings")]
    [Tooltip("Real-time seconds per in-game hour")]
    public float secondsPerHour = 90f;
    
    [Tooltip("Starting hour (24-hour format)")]
    public int startHour = 22;
    
    [Tooltip("Ending hour (24-hour format)")]
    public int endHour = 8;

    [Header("Level Completion")]
    [Tooltip("When enabled, the level completes after this many real-time seconds instead of waiting for the end hour")]
    public bool useCustomEndingTime = false;

    [Tooltip("Real-time seconds before level completion (only used when Use Custom Ending Time is enabled)")]
    [Min(0f)]
    public float endingSequenceTriggerTime = 900f;

    [Header("Scene Settings")]
    [Tooltip("Name of the scene to load when night ends")]
    public string nextSceneName = "Night 2";

    [Header("Difficulty Progression")]
    [Tooltip("How much to reduce zombie wander amount each hour (0-1)")]
    [Range(0f, 0.1f)]
    public float difficultyIncreasePerHour = 0.08f;

    public int CurrentHour { get; private set; }
    public int CurrentMinute { get; private set; }
    public float NightProgress { get; private set; }

    public NetworkVariable<int> CurrentHourNetwork = new NetworkVariable<int>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public NetworkVariable<int> CurrentMinuteNetwork = new NetworkVariable<int>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public NetworkVariable<float> TotalElapsedTimeNetwork = new NetworkVariable<float>(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public NetworkVariable<float> NightProgressNetwork = new NetworkVariable<float>(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public NetworkVariable<bool> EndingTriggeredNetwork = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private float hourTimer;
    private float totalElapsedTime;
    private bool endingTriggered;
    private int totalNightHours;
    private int hoursElapsed;
    private float networkSyncTimer;
    private const float NetworkSyncInterval = 0.1f; // 10Hz is enough for UI timers

    void Awake()
    {
        networkShowerImpacts = new NetworkList<ShowerImpact>();
        if (Instance == null)
        {
            Instance = this;
            InitializeLocalState();
        }
        else
        {
            Destroy(gameObject);
            return;
        }
    }

    public NetworkVariable<double> PAScreechEndsAt = new NetworkVariable<double>();
    internal readonly NetworkVariable<byte> ReceiverPhase = new NetworkVariable<byte>();
    internal readonly NetworkVariable<Vector3> ReceiverPosition = new NetworkVariable<Vector3>();
    internal readonly NetworkVariable<float> ReceiverYaw = new NetworkVariable<float>();

    internal ReceiverMonster Receiver { get; private set; }
    internal bool NightEnded => endingTriggered;

    [ServerRpc(RequireOwnership = false)]
    internal void ReportReceiverBroadcastServerRpc(bool held, ServerRpcParams rpc = default)
    {
        if (Receiver == null || !NetworkManager.ConnectedClients.TryGetValue(rpc.Receive.SenderClientId, out var peer))
            return;
        Receiver.ReportBroadcast(peer.PlayerObject != null ? peer.PlayerObject.GetComponent<PlayerController>() : null, held);
    }

    [ClientRpc]
    internal void ReceiverKillClientRpc(ClientRpcParams rpc = default)
    {
        NetworkManager.LocalClient?.PlayerObject?.GetComponent<OxygenSystem>()?.MarkDeadFromMonster();
        Receiver?.ShowScare();
    }

    void Start()
    {
        if (gameObject.scene.name == "Night 4") gameObject.AddComponent<HorizonWalker>();
        if (PAScreecher.SupportsNight(gameObject.scene.name))
            CustomNight.ApplyScreecher(gameObject.AddComponent<PAScreecher>());
        if (ReceiverMonster.SpawnChance(RadarWearRules.NightNumber(gameObject.scene.name)) > 0f)
            Receiver = gameObject.AddComponent<ReceiverMonster>();
        CrewStressMonitor.Install();
        if (!IsNetworkSessionActive())
        {
            InitializeLocalState();
            NotifyZombiesOfDifficultyChange();
            return;
        }

        SyncLocalStateFromNetwork();
    }

    public override void OnNetworkDespawn()
    {
        CloseWeather();
        CloseCoinVote();
        if (Receiver != null) Receiver.enabled = false;
        if (Instance == this) Instance = null;
    }

    public override void OnDestroy()
    {
        CloseWeather();
        CloseCoinVote();
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            InitializeNetworkState();
            if (NetworkGameState.Instance != null && NetworkGameState.Instance.IsSpawned)
            {
                if (NetworkGameState.Instance.SessionSeedNetwork.Value == 0)
                {
                    NetworkGameState.Instance.InitializeSessionSeed(Random.Range(1, int.MaxValue));
                }
                NetworkGameState.Instance.SetRestartInProgress(false);
            }
            NotifyZombiesOfDifficultyChange();
        }

        SyncLocalStateFromNetwork();
    }

    void Update()
    {
        UpdateWeather();
#if UNITY_EDITOR
        if (WeatherRangeController.Active) return;
#endif
        PresentCoinVote();
        if (NightTransition.BlocksGameplay) return;
        if (!IsNetworkSessionActive())
        {
            UpdateLocalNightProgress();
            return;
        }

        // Scene-loaded objects exist before NGO has finished spawning them.
        // Don't read zero/default clock data or advance an unspawned scene clock.
        if (!IsSpawned) return;
        if (IsServer && Networking.NetworkLevelProgression.Instance != null &&
            Networking.NetworkLevelProgression.Instance.IsTransferring) return;

        if (!IsServer)
        {
            // Pull authoritative values from server.
            SyncLocalStateFromNetwork();

            // Derive CurrentMinute locally for smooth UI updates between network pushes.
            float elapsedInCurrentHour = totalElapsedTime % secondsPerHour;
            CurrentMinute = Mathf.FloorToInt((elapsedInCurrentHour / secondsPerHour) * 60f);
            return;
        }

        UpdateNetworkNightProgress();

        networkSyncTimer += Time.deltaTime;
        if (networkSyncTimer >= NetworkSyncInterval)
        {
            networkSyncTimer = 0f;
            PushLocalStateToNetwork();
        }
    }

    void AdvanceHour()
    {
        hourTimer -= secondsPerHour;
        CurrentMinute = Mathf.Clamp(Mathf.FloorToInt(hourTimer / secondsPerHour * 60f), 0, 59);
        hoursElapsed++;

        CurrentHour++;
        if (CurrentHour >= 24)
        {
            CurrentHour = 0;
        }

        NotifyZombiesOfDifficultyChange();

        if (IsNetworkSessionActive())
        {
            HourAdvancedClientRpc(CurrentHour, CurrentMinute, NightProgress);
        }

        if (!useCustomEndingTime && CurrentHour == endHour)
        {
            EndNight();
        }
        else
        {
            RollCameraFailures();
            RollHourlyWeather();
        }
    }

    void NotifyZombiesOfDifficultyChange()
    {
        float newDifficulty = difficultyIncreasePerHour * hoursElapsed;

        ZombieAI[] zombies = FindObjectsOfType<ZombieAI>();
        
        Debug.Log($"<color=yellow>[Night Manager]</color> Hour {CurrentHour}:00 - Difficulty: {newDifficulty:F2} - Zombies found: {zombies.Length}");
        
        foreach (ZombieAI zombie in zombies)
        {
            zombie.AdjustDifficulty(newDifficulty);
        }
    }

    void EndNight()
    {
        if (IsNetworkSessionActive() && !IsServer) return;
        if (IsNetworkSessionActive() && EndingTriggeredNetwork.Value) return;
        endingTriggered = true;
        if (IsNetworkSessionActive()) EndingTriggeredNetwork.Value = true;

        if (NightTransition.IsNightScene(gameObject.scene.name) && CanOfferCoinVote())
        {
            StartCoroutine(RunCoinVote());
            return;
        }

        ContinueAfterNight(true);
    }

    private void ContinueAfterNight(bool showDawnCard)
    {
        // The final authored level can leave its destination empty.
        if (string.IsNullOrWhiteSpace(nextSceneName))
        {
            StartCoroutine(CompleteCampaign(showDawnCard));
            return;
        }
        if (!Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            Debug.LogError($"[Night Manager] Next level '{nextSceneName}' is missing from Build Settings.");
            return;
        }
        if (IsNetworkSessionActive())
        {
            var progression = NetworkManager.Singleton.GetComponent<Networking.NetworkLevelProgression>();
            if (progression == null)
                progression = NetworkManager.Singleton.gameObject.AddComponent<Networking.NetworkLevelProgression>();
            progression.TransferToLevel(nextSceneName, showDawnCard, completedNight: true);
        }
        else
        {
            var player = FindObjectOfType<OxygenSystem>();
            if (player != null && !player.IsDead())
            {
                CustomNight.RecordClear(gameObject.scene.name);
                if (Networking.NightStartUnlock.UnlocksOnClear(gameObject.scene.name))
                    Networking.NightStartUnlock.Grant();
                StartCoroutine(NightTransition.Instance.CompleteOffline(nextSceneName, showDawnCard, nightCard: showDawnCard));
            }
        }
    }

    internal void GrantNightStartsTo(ulong[] survivors)
    {
        if (!IsSpawned || !IsServer || survivors.Length == 0) return;
        UnlockNightStartsClientRpc(new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = survivors }
        });
    }

    [ClientRpc]
    private void UnlockNightStartsClientRpc(ClientRpcParams rpc = default)
    {
        CustomNight.RecordClear(gameObject.scene.name);
        if (Networking.NightStartUnlock.UnlocksOnClear(gameObject.scene.name))
            Networking.NightStartUnlock.Grant();
    }

    [ClientRpc]
    private void HourAdvancedClientRpc(int hour, int minute, float progress)
    {
        CurrentHour = hour;
        CurrentMinute = minute;
        NightProgress = progress;
        Debug.Log($"<color=yellow>[Night Manager]</color> Hour advanced to {hour}:{minute:00} on client.");
    }

    private System.Collections.IEnumerator CompleteCampaign(bool showDawnCard)
    {
        if (IsNetworkSessionActive())
        {
            var survivors = new System.Collections.Generic.List<ulong>();
            foreach (var entry in NetworkManager.ConnectedClients)
            {
                var player = entry.Value.PlayerObject;
                if (player != null && player.TryGetComponent<OxygenSystem>(out var oxygen) && !oxygen.IsDead())
                    survivors.Add(entry.Key);
            }
            GrantNightStartsTo(survivors.ToArray());
        }
        else
        {
            var oxygen = FindFirstObjectByType<OxygenSystem>();
            if (oxygen != null && !oxygen.IsDead()) CustomNight.RecordClear(gameObject.scene.name);
        }
        yield return NightTransition.Instance.CoverForLoad("MainMenu", showDawnCard);
        if (IsNetworkSessionActive()) NightTransition.Instance.ReturnPartyToMenu();
        else SceneManager.LoadScene("MainMenu");
    }

    int CalculateTotalHours()
    {
        if (endHour > startHour)
        {
            return endHour - startHour;
        }
        else
        {
            return (24 - startHour) + endHour;
        }
    }

    public string GetFormattedTime()
    {
        int displayHour = CurrentHour;
        string period = "AM";

        if (displayHour == 0)
        {
            displayHour = 12;
        }
        else if (displayHour == 12)
        {
            period = "PM";
        }
        else if (displayHour > 12)
        {
            displayHour -= 12;
            period = "PM";
        }

        return string.Format("{0}:{1:00} {2}", displayHour, CurrentMinute, period);
    }

    private void InitializeLocalState()
    {
        secondsPerHour = Mathf.Max(0.01f, secondsPerHour);
        CurrentHour = startHour;
        CurrentMinute = 0;
        hourTimer = 0f;
        totalElapsedTime = 0f;
        endingTriggered = false;
        totalNightHours = CalculateTotalHours();
        hoursElapsed = 0;
        NightProgress = 0f;
    }

    private void InitializeNetworkState()
    {
        secondsPerHour = Mathf.Max(0.01f, secondsPerHour);
        CurrentHour = startHour;
        CurrentMinute = 0;
        hourTimer = 0f;
        totalElapsedTime = 0f;
        endingTriggered = false;
        totalNightHours = CalculateTotalHours();
        hoursElapsed = 0;
        networkSyncTimer = 0f;

        PushLocalStateToNetwork();
    }

    private void UpdateLocalNightProgress()
    {
        if (endingTriggered) return;
        hourTimer += Time.deltaTime;
        totalElapsedTime += Time.deltaTime;

        float minuteProgress = (hourTimer / secondsPerHour) * 60f;
        CurrentMinute = Mathf.FloorToInt(minuteProgress);

        while (hourTimer >= secondsPerHour && !endingTriggered)
        {
            AdvanceHour();
        }

        if (useCustomEndingTime && !endingTriggered && totalElapsedTime >= endingSequenceTriggerTime)
        {
            endingTriggered = true;
            EndNight();
        }

        NightProgress = (float)hoursElapsed / totalNightHours;
    }

    private void UpdateNetworkNightProgress()
    {
        if (endingTriggered) return;
        hourTimer += Time.deltaTime;
        totalElapsedTime += Time.deltaTime;

        float minuteProgress = (hourTimer / secondsPerHour) * 60f;
        CurrentMinute = Mathf.FloorToInt(minuteProgress);

        while (hourTimer >= secondsPerHour && !endingTriggered)
        {
            AdvanceHour();
        }

        if (useCustomEndingTime && !endingTriggered && totalElapsedTime >= endingSequenceTriggerTime)
        {
            endingTriggered = true;
            EndNight();
        }

        NightProgress = (float)hoursElapsed / totalNightHours;
        if (NightProgressNetwork.Value != NightProgress)
        {
            NightProgressNetwork.Value = NightProgress;
        }
    }

    private void PushLocalStateToNetwork()
    {
        if (!IsServer)
        {
            return;
        }

        if (CurrentHourNetwork.Value != CurrentHour)
        {
            CurrentHourNetwork.Value = CurrentHour;
        }

        if (CurrentMinuteNetwork.Value != CurrentMinute)
        {
            CurrentMinuteNetwork.Value = CurrentMinute;
        }

        if (Mathf.Abs(TotalElapsedTimeNetwork.Value - totalElapsedTime) > 0.05f)
        {
            TotalElapsedTimeNetwork.Value = totalElapsedTime;
        }

        if (Mathf.Abs(NightProgressNetwork.Value - NightProgress) > 0.001f)
        {
            NightProgressNetwork.Value = NightProgress;
        }

        if (EndingTriggeredNetwork.Value != endingTriggered)
        {
            EndingTriggeredNetwork.Value = endingTriggered;
        }
    }

    private void SyncLocalStateFromNetwork()
    {
        if (!IsNetworkSessionActive() || !IsSpawned)
        {
            return;
        }

        CurrentHour = CurrentHourNetwork.Value;
        CurrentMinute = CurrentMinuteNetwork.Value;
        totalElapsedTime = TotalElapsedTimeNetwork.Value;
        NightProgress = NightProgressNetwork.Value;
        endingTriggered = EndingTriggeredNetwork.Value;
    }

    private bool IsNetworkSessionActive()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    }
}
