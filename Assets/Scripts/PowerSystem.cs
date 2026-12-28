using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using Unity.Netcode;

public class PowerSystem : NetworkBehaviour
{
    public static PowerSystem Instance { get; private set; }

    [Header("Power Outage Settings")]
    [Tooltip("Check interval for power outage (60 seconds = 1 minute)")]
    public float outageCheckInterval = 60f;
    
    [Tooltip("Chance of power outage (0.2 = 1 in 5 chance)")]
    [Range(0f, 1f)]
    public float outageChance = 0.2f;

    [Tooltip("Maximum number of outage checks that can pass without an outage")]
    [Min(1)]
    public int maxConsecutiveSafeChecks = 4;

    [Header("Light Groups")]
    [Tooltip("White lights that turn off during power outage")]
    public Light[] whiteLights;
    
    [Tooltip("Red emergency lights that turn on during power outage")]
    public Light[] redLights;

    [Header("Power Box Interaction")]
    [Tooltip("The power box GameObject")]
    public Transform powerBoxTransform;
    
    [Tooltip("Distance to interact with power box")]
    public float interactionDistance = 3f;

    [Header("UI References")]
    public TextMeshProUGUI powerStatusText;
    public TextMeshProUGUI interactionPromptText;

    [Header("Audio (Optional)")]
    public AudioClip powerOutSound;
    public AudioClip powerRestoreSound;

    private bool isPowerOut = false;
    private float nextOutageCheckTime;
    private Transform playerTransform;
    private bool isPlayerNearPowerBox = false;
    private AudioSource audioSource;
    static AudioClip tripTone;

    void PlayBreakerTrip()
    {
        if (!audioSource) return;
        if (tripTone) audioSource.PlayOneShot(tripTone);
        if (powerOutSound) audioSource.PlayOneShot(powerOutSound);
    }
    private int consecutiveSafeChecks;
    private bool skipNextOutageCheck;
    private bool openingOutageApplied;
    private float openingGameplaySeconds;
    public const float OpeningOutageDelay = 30f;
    public bool OpeningOutageApplied => openingOutageApplied;

    public NetworkVariable<bool> IsPowerOutNetwork = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public NetworkVariable<float> NextOutageCheckTimeNetwork = new NetworkVariable<float>(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private const KeyCode INTERACTION_KEY = KeyCode.E;

    public bool IsPowerOut => IsNetworkSessionActive() ? IsPowerOutNetwork.Value : isPowerOut;

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
            return;
        }
    }

    void Start()
    {
        RefreshLocalPlayerTransform();

        if (playerTransform == null && !IsNetworkSessionActive())
        {
            Debug.LogError("PowerSystem: Player with tag 'Player' not found!");
        }

        // This object hosts several systems. Never borrow a channel another
        // effect can mute, spatialize or stop while the power is going down.
        var cues = new GameObject("Power status audio");
        cues.transform.SetParent(transform, false);
        audioSource = cues.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.priority = 0;
        // A short falling electrical tone stays distinct under wind and machinery.
        if (!tripTone)
        {
            const int rate = 24000;
            var samples = new float[rate / 2];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / rate;
                float envelope = Mathf.Min(1f, t * 180f) * (1f - t * 2f);
                float phase = 2f * Mathf.PI * (640f * t - 500f * t * t);
                samples[i] = envelope * (.46f * Mathf.Sin(phase) + .12f * Mathf.Sin(phase * 2f));
            }
            tripTone = AudioClip.Create("Breaker trip", samples.Length, 1, rate, false);
            tripTone.SetData(samples, 0);
        }
        if (powerOutSound) powerOutSound.LoadAudioData();
        if (powerRestoreSound) powerRestoreSound.LoadAudioData();

        nextOutageCheckTime = Time.time + outageCheckInterval;
        
        ApplyCurrentPowerState();

        if (interactionPromptText != null)
        {
            interactionPromptText.gameObject.SetActive(false);
        }

        UpdatePowerStatusUI();
        ApplyOpeningOutage();
    }

    public override void OnNetworkSpawn()
    {
        IsPowerOutNetwork.OnValueChanged += OnPowerOutNetworkChanged;
        if (IsServer)
        {
            openingOutageApplied = false;
            openingGameplaySeconds = 0;
            isPowerOut = false;
            nextOutageCheckTime = Time.time + outageCheckInterval;
            IsPowerOutNetwork.Value = false;
            NextOutageCheckTimeNetwork.Value = nextOutageCheckTime;
            SetPowerState(true);
            UpdatePowerStatusUI();
        }
        else
        {
            SyncLocalStateFromNetwork();
        }
        ApplyCurrentPowerState();
    }

    public override void OnNetworkDespawn()
    {
        IsPowerOutNetwork.OnValueChanged -= OnPowerOutNetworkChanged;
    }

    private void OnPowerOutNetworkChanged(bool previousValue, bool currentValue)
    {
        isPowerOut = currentValue;
        ApplyCurrentPowerState();
        if (!currentValue) HidePowerBoxPrompt();
        UpdatePowerStatusUI();
    }

    void Update()
    {
        if (IsNetworkSessionActive() && !IsSpawned) return;
        ApplyOpeningOutage();
        if (IsNetworkSessionActive())
        {
            RefreshLocalPlayerTransform();

            if (IsServer)
            {
                if (Time.time >= NextOutageCheckTimeNetwork.Value)
                {
                    CheckForPowerOutage();
                    nextOutageCheckTime = Time.time + outageCheckInterval;
                    NextOutageCheckTimeNetwork.Value = nextOutageCheckTime;
                }

                if (isPowerOut && playerTransform != null && powerBoxTransform != null)
                {
                    CheckPowerBoxInteraction();
                }

                IsPowerOutNetwork.Value = isPowerOut;
            }
            else
            {
                SyncLocalStateFromNetwork();
                if (playerTransform != null && powerBoxTransform != null && IsPowerOut)
                {
                    CheckPowerBoxInteraction();
                }
            }

            UpdatePowerStatusUI();
            return;
        }

        if (Time.time >= nextOutageCheckTime)
        {
            CheckForPowerOutage();
            nextOutageCheckTime = Time.time + outageCheckInterval;
        }

        if (isPowerOut && playerTransform != null && powerBoxTransform != null)
        {
            CheckPowerBoxInteraction();
        }
    }

    void LateUpdate()
    {
        if (IsPowerOut)
        {
            SetPowerState(false);
        }
    }

    void ApplyOpeningOutage()
    {
        if (openingOutageApplied || !MeteorStrike.SupportsScene(gameObject.scene.name)) return;
        if (IsNetworkSessionActive() && (!IsSpawned || !IsServer ||
            (NetworkGameState.Instance != null && !NetworkGameState.Instance.IsSpawned))) return;
        if (NightTransition.BlocksGameplay) return;
        openingGameplaySeconds += Time.deltaTime;
        if (openingGameplaySeconds < OpeningOutageDelay) return;
        TriggerPowerOutage();
        openingOutageApplied = isPowerOut;
    }

    void CheckForPowerOutage()
    {
        if (NightTimeManager.Instance?.Story == true) return;
        if (MeteorStrike.SupportsScene(gameObject.scene.name) && !openingOutageApplied) return;
        if (IsNetworkSessionActive() && !IsServer)
        {
            return;
        }

        if (isPowerOut || IsSolarFlareActive()) return;

        if (skipNextOutageCheck)
        {
            skipNextOutageCheck = false;
            return;
        }

        float randomValue = Random.value;
        consecutiveSafeChecks++;
        int safeCheckLimit = maxConsecutiveSafeChecks > 0 ? maxConsecutiveSafeChecks : 4;
        if (randomValue <= outageChance || consecutiveSafeChecks >= safeCheckLimit)
        {
            TriggerPowerOutage();
        }
    }

    internal void TriggerWeatherOutage() => TriggerPowerOutage();

    void TriggerPowerOutage()
    {
        if (IsNetworkSessionActive() && !IsServer)
        {
            return;
        }

        if (isPowerOut || IsSolarFlareActive())
        {
            return;
        }

        isPowerOut = true;
        DrillSystem.CancelForScene(gameObject.scene);
        consecutiveSafeChecks = 0;
        if (IsNetworkSessionActive())
        {
            IsPowerOutNetwork.Value = true;
            if (NetworkGameState.Instance != null)
            {
                NetworkGameState.Instance.SetPowerOut(true);
                NetworkGameState.Instance.SetRadarAvailable(false);
                NetworkGameState.Instance.SetDefenseAvailable(false);
            }
            PowerOutageClientRpc();
            return;
        }

        RadarSystem radar = FindObjectOfType<RadarSystem>();
        if (radar != null) radar.ForceHidePrompt();

        DefenseSystem defense = FindObjectOfType<DefenseSystem>();
        if (defense != null) defense.ForceHidePrompt();

        SetPowerState(false);

        PlayBreakerTrip();

        UpdatePowerStatusUI();

        Debug.Log("Power outage! Systems affected. Go to the power box to restore power.");
    }

    void CheckPowerBoxInteraction()
    {
        float distance = Vector3.Distance(playerTransform.position, powerBoxTransform.position);
        bool wasNearPowerBox = isPlayerNearPowerBox;
        isPlayerNearPowerBox = distance <= interactionDistance;

        if (isPlayerNearPowerBox && !wasNearPowerBox)
        {
            ShowPowerBoxPrompt();
        }
        else if (!isPlayerNearPowerBox && wasNearPowerBox)
        {
            HidePowerBoxPrompt();
        }

        if (isPlayerNearPowerBox && !PlayerSettingsUI.IsGameMenuOpen && Input.GetKeyDown(INTERACTION_KEY))
        {
            RestorePower();
        }
    }

    void ShowPowerBoxPrompt()
    {
        if (interactionPromptText != null)
        {
            interactionPromptText.text = $"Press {INTERACTION_KEY} to restore power";
            interactionPromptText.gameObject.SetActive(true);
        }
    }

    void HidePowerBoxPrompt()
    {
        if (interactionPromptText != null)
        {
            interactionPromptText.gameObject.SetActive(false);
        }
    }

    public void RestorePower()
    {
        if (IsNetworkSessionActive() && !IsServer)
        {
            RequestRestorePowerServerRpc();
            return;
        }

        if (!isPowerOut) return;

        isPowerOut = false;
        skipNextOutageCheck = true;
        nextOutageCheckTime = Time.time + Mathf.Max(1f, outageCheckInterval);
        if (IsNetworkSessionActive())
        {
            IsPowerOutNetwork.Value = false;
            NextOutageCheckTimeNetwork.Value = nextOutageCheckTime;
            if (NetworkGameState.Instance != null)
            {
                NetworkGameState.Instance.SetPowerOut(false);
                NetworkGameState.Instance.SetRadarAvailable(true);
                NetworkGameState.Instance.SetDefenseAvailable(true);
            }
            ResetAllSystemCooldowns();
            PowerRestoreClientRpc();
            return;
        }

        ResetAllSystemCooldowns();
        SetPowerState(true);

        if (audioSource != null && powerRestoreSound != null)
        {
            audioSource.PlayOneShot(powerRestoreSound);
        }

        HidePowerBoxPrompt();
        UpdatePowerStatusUI();

        Debug.Log("Power restored! All systems online. Cooldowns reset.");
    }

    void SetPowerState(bool powerOn)
    {
        foreach (Light light in whiteLights)
        {
            if (light != null)
            {
                light.enabled = powerOn;
            }
        }

        foreach (Light light in redLights)
        {
            if (light != null)
            {
                light.enabled = false;
            }
        }
    }

    public void ApplyCurrentPowerState()
    {
        SetPowerState(!IsPowerOut && !IsSolarFlareActive());
    }

    void ResetAllSystemCooldowns()
    {
        RadarSystem radar = FindObjectOfType<RadarSystem>();
        if (radar != null)
        {
            radar.ResetCooldown();
        }

        DefenseSystem defense = FindObjectOfType<DefenseSystem>();
        if (defense != null)
        {
            defense.ResetCooldown();
        }
    }

    void UpdatePowerStatusUI()
    {
        if (powerStatusText != null)
        {
            if (IsPowerOut)
            {
                powerStatusText.text = "<color=red>POWER: OFFLINE</color>";
                powerStatusText.color = Color.red;
            }
            else
            {
                powerStatusText.text = "<color=green>POWER: ONLINE</color>";
                powerStatusText.color = Color.green;
            }
        }
    }

    public float GetCooldownMultiplier()
    {
        return IsPowerOut ? 2f : 1f;
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestRestorePowerServerRpc(ServerRpcParams serverRpcParams = default)
    {
        if (!IsServer)
        {
            return;
        }

        if (!IsPlayerNearPowerBox(serverRpcParams.Receive.SenderClientId))
        {
            Debug.LogWarning($"PowerSystem: Ignored restore request from client {serverRpcParams.Receive.SenderClientId} because they are not near the power box.");
            return;
        }

        RestorePower();
    }

    [ClientRpc]
    private void PowerOutageClientRpc()
    {
        isPowerOut = true;
        SetPowerState(false);

        RadarSystem radar = FindObjectOfType<RadarSystem>();
        if (radar != null) radar.ForceHidePrompt();

        DefenseSystem defense = FindObjectOfType<DefenseSystem>();
        if (defense != null) defense.ForceHidePrompt();

        PlayBreakerTrip();

        UpdatePowerStatusUI();
    }

    [ClientRpc]
    private void PowerRestoreClientRpc()
    {
        isPowerOut = false;
        SetPowerState(true);

        RadarSystem radar = FindObjectOfType<RadarSystem>();
        if (radar != null) radar.ResetCooldown();

        DefenseSystem defense = FindObjectOfType<DefenseSystem>();
        if (defense != null) defense.ResetCooldown();

        if (audioSource != null && powerRestoreSound != null)
        {
            audioSource.PlayOneShot(powerRestoreSound);
        }

        HidePowerBoxPrompt();
        UpdatePowerStatusUI();
    }

    private void SyncLocalStateFromNetwork()
    {
        if (!IsNetworkSessionActive())
        {
            return;
        }

        bool stateChanged = isPowerOut != IsPowerOutNetwork.Value;
        isPowerOut = IsPowerOutNetwork.Value;
        if (stateChanged)
        {
            ApplyCurrentPowerState();
            if (!isPowerOut) HidePowerBoxPrompt();
        }
        nextOutageCheckTime = NextOutageCheckTimeNetwork.Value;
    }

    private bool IsNetworkSessionActive()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    }

    private bool IsSolarFlareActive()
    {
        return SolarFlareSystem.Instance != null && SolarFlareSystem.Instance.IsFlareActive;
    }

    private void RefreshLocalPlayerTransform()
    {
        if (!IsNetworkSessionActive())
        {
            if (playerTransform == null)
            {
                playerTransform = GameObject.FindGameObjectWithTag("Player")?.transform;
            }

            return;
        }

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null && NetworkManager.Singleton.LocalClient.PlayerObject != null)
        {
            playerTransform = NetworkManager.Singleton.LocalClient.PlayerObject.transform;
        }
    }

    private bool IsPlayerNearPowerBox(ulong clientId)
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.ConnectedClients == null)
        {
            return false;
        }

        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject == null || powerBoxTransform == null)
        {
            return false;
        }

        float distance = Vector3.Distance(client.PlayerObject.transform.position, powerBoxTransform.position);
        return distance <= interactionDistance &&
            (!client.PlayerObject.TryGetComponent<NetworkOxygenState>(out var oxygen) || !oxygen.IsDead.Value);
    }

    void OnDrawGizmosSelected()
    {
        if (powerBoxTransform != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(powerBoxTransform.position, interactionDistance);
        }
    }
}
