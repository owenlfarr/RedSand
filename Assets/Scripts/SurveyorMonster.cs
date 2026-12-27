using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;
using TMPro;
using Unity.Netcode;
using System.Collections.Generic;

[RequireComponent(typeof(NetworkObject))]
public class SurveyorMonster : NetworkBehaviour
{
    public static SurveyorMonster Instance { get; private set; }

    [Header("Behavior Settings")]
    [Tooltip("The objective it's approaching (usually the bunker/cube)")]
    public Transform objectiveTransform;

    [Tooltip("Starting distance from objective")]
    public float startingDistance = 150f;

    [Tooltip("Distance at which Surveyor kills the player")]
    public float killDistance = 10f;

    [Tooltip("Safe distance - Surveyor won't get closer when radar is checked")]
    public float safeDistance = 40f;

    [Header("Movement Speed")]
    [Tooltip("Speed when player is NOT checking radar (fast advance)")]
    public float aggressiveSpeed = 15f;

    [Tooltip("Speed when player IS checking radar (slow retreat)")]
    public float retreatSpeed = 3f;

    [Tooltip("How long after radar scan before Surveyor advances again")]
    public float radarGracePeriod = 30f;

    [Tooltip("Time before Surveyor starts advancing (starts dormant)")]
    public float activationDelay = 60f;

    [Tooltip("How long player has been NOT checking radar before aggressive mode")]
    public float neglectThreshold = 60f;

    [Header("Audio")]
    public AudioClip movementSound;
    public AudioClip proximitySound;
    public AudioClip killSound;

    [Header("Jumpscare")]
    [Tooltip("Image to show on death (can be static/watching eyes)")]
    public Texture2D surveyorJumpscareImage;

    [Tooltip("Death message")]
    public string deathMessage = "IT WAS WATCHING";

    public NetworkVariable<float> CurrentDistanceNetwork = new NetworkVariable<float>(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public NetworkVariable<bool> IsRetreatingNetwork = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public NetworkVariable<float> TimeSinceLastRadarCheckNetwork = new NetworkVariable<float>(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    public NetworkVariable<bool> YellerMoving=new NetworkVariable<bool>();
    public NetworkVariable<Vector3> YellerPosition=new NetworkVariable<Vector3>();
    public NetworkVariable<float> YellerYaw=new NetworkVariable<float>();
    private float currentDistance;
    private float timeSinceLastRadarCheck = 0f;
    private bool isRetreating = false;
    private float retreatTimer = 0f;
    private AudioSource audioSource;
    private AudioSource movementAudioSource;
    private bool hasKilled = false;
    private bool isCurrentlyMoving = false;
    private bool wasPowerOut = false;
    private Transform playerTransform;
    CharacterController rockMotor;
    readonly TerrainRockRoute rockRoute = new TerrainRockRoute();
    float rockGravity;

    CharacterController CollisionMotor()
    {
        if (rockMotor == null)
        {
            rockMotor = GetComponent<CharacterController>();
            if (rockMotor == null)
            {
                rockMotor = gameObject.AddComponent<CharacterController>();
                rockMotor.height = 2f;
                rockMotor.radius = .6f;
                rockMotor.center = Vector3.up;
                rockMotor.stepOffset = .25f;
            }
            rockMotor.minMoveDistance = 0f;
        }
        rockMotor.enabled = true;
        return rockMotor;
    }

    void MoveWithRockCollision(Vector3 goal)
    {
        var motor = CollisionMotor();
        Vector3 step = Vector3.ProjectOnPlane(goal - transform.position, Vector3.up);
        Vector3 direction = rockRoute.Direction(motor, goal, step.normalized);
        rockGravity = motor.isGrounded ? -2f : Mathf.Max(-40f, rockGravity - 25f * Time.deltaTime);
        motor.Move(direction * step.magnitude + Vector3.up * rockGravity * Time.deltaTime);
        currentDistance = Vector3.Distance(transform.position, objectiveTransform.position);
    }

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

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 0f;
        audioSource.playOnAwake = false;

        movementAudioSource = gameObject.AddComponent<AudioSource>();
        movementAudioSource.spatialBlend = 1f;
        movementAudioSource.minDistance = 2f;
        movementAudioSource.maxDistance = 35f;
        movementAudioSource.rolloffMode = AudioRolloffMode.Linear;
        movementAudioSource.dopplerLevel = 0f;
        movementAudioSource.playOnAwake = false;
        movementAudioSource.loop = true;
        currentDistance = startingDistance;
    }

    void Start()
    {
        if (objectiveTransform == null)
        {
            GameObject cube = GameObject.Find("Cube");
            if (cube != null)
            {
                objectiveTransform = cube.transform;
            }
        }

        if (objectiveTransform != null)
        {
            Vector3 directionAway = (transform.position - objectiveTransform.position).normalized;
            if (directionAway == Vector3.zero)
            {
                directionAway = Random.onUnitSphere;
                directionAway.y = 0;
            }

            transform.position = objectiveTransform.position + directionAway * currentDistance;
            Debug.Log($"<color=purple>[Surveyor]</color> Initialized at {currentDistance}m from objective. It is watching...");
        }
        else
        {
            Debug.LogError("<color=red>[Surveyor]</color> No objective found!");
        }

        gameObject.tag = "Enemy";
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsServer)
        {
            YellerPosition.Value = transform.position;
            YellerYaw.Value = transform.eulerAngles.y;
            CurrentDistanceNetwork.Value = currentDistance;
            IsRetreatingNetwork.Value = isRetreating;
            TimeSinceLastRadarCheckNetwork.Value = timeSinceLastRadarCheck;
        }
        else
        {
            ApplyNetworkStateToClient();
        }
    }

    void Update()
    {
        if (NightTransition.BlocksGameplay) return;
        if (NightTimeManager.Instance?.PauseSurveyor == true)
        {
            timeSinceLastRadarCheck=0;
            return;
        }
        if (playerTransform == null)
        {
            RefreshLocalPlayerReference();
        }

        if (objectiveTransform == null || hasKilled)
        {
            return;
        }

        if (IsNetworkSessionActive())
        {
            if (!IsSpawned) return;
            if (IsServer)
            {
                UpdateServerState();
                PushNetworkStateFromServer();
            }
            else
            {
                ApplyNetworkStateToClient();

                CheckProximitySound();
            }

            return;
        }

        UpdateOfflineState();
    }

    readonly YellerPursuit yeller=new YellerPursuit();
    bool FollowYeller(){
        if(yeller.Tick(this,CollisionMotor(),aggressiveSpeed,out var called)){playerTransform=called.transform;isCurrentlyMoving=true;currentDistance=Vector3.Distance(transform.position,objectiveTransform.position);return true;}
        if(yeller.Released){currentDistance=Vector3.Distance(transform.position,objectiveTransform.position);isCurrentlyMoving=false;}
        return false;
    }
    void UpdateServerState()
    {
        if(FollowYeller())return;
        bool isPowerOut = PowerSystem.Instance != null && PowerSystem.Instance.IsPowerOut;

        if (isPowerOut)
        {
            if (!wasPowerOut)
            {
                Debug.Log("<color=yellow>[Surveyor]</color> Power is out - it cannot advance without power...");
                wasPowerOut = true;
            }
        }
        else
        {
            if (wasPowerOut)
            {
                timeSinceLastRadarCheck = 0f;
                Debug.Log("<color=green>[Surveyor]</color> Power restored - activation timer reset!");
                wasPowerOut = false;
            }

            timeSinceLastRadarCheck += Time.deltaTime;
        }

        if (isRetreating)
        {
            retreatTimer -= Time.deltaTime;
            if (retreatTimer <= 0f)
            {
                isRetreating = false;
                Debug.Log("<color=yellow>[Surveyor]</color> Grace period over. Resuming watch...");
            }
        }

        UpdatePosition();
        CheckProximitySound();

        if (currentDistance <= killDistance)
        {
            KillPlayerServer();
        }
    }

    void UpdateOfflineState()
    {
        if(FollowYeller())return;
        bool isPowerOut = PowerSystem.Instance != null && PowerSystem.Instance.IsPowerOut;

        if (isPowerOut)
        {
            if (!wasPowerOut)
            {
                Debug.Log("<color=yellow>[Surveyor]</color> Power is out - it cannot advance without power...");
                wasPowerOut = true;
            }
        }
        else
        {
            if (wasPowerOut)
            {
                timeSinceLastRadarCheck = 0f;
                Debug.Log("<color=green>[Surveyor]</color> Power restored - activation timer reset!");
                wasPowerOut = false;
            }

            timeSinceLastRadarCheck += Time.deltaTime;
        }

        if (isRetreating)
        {
            retreatTimer -= Time.deltaTime;
            if (retreatTimer <= 0f)
            {
                isRetreating = false;
                Debug.Log("<color=yellow>[Surveyor]</color> Grace period over. Resuming watch...");
            }
        }

        UpdatePosition();
        CheckProximitySound();

        if (currentDistance <= killDistance)
        {
            KillPlayerOffline();
        }
    }

    void UpdatePosition()
    {
        float previousDistance = currentDistance;
        bool wasMoving = isCurrentlyMoving;

        bool isPowerOut = PowerSystem.Instance != null && PowerSystem.Instance.IsPowerOut;

        if (isPowerOut)
        {
            isCurrentlyMoving = false;
            return;
        }

        if (!isRetreating && timeSinceLastRadarCheck < activationDelay)
        {
            isCurrentlyMoving = false;
            return;
        }

        if (isRetreating)
        {
            currentDistance += retreatSpeed * Time.deltaTime;
            currentDistance = Mathf.Min(currentDistance, safeDistance);
            isCurrentlyMoving = false;
        }
        else
        {
            if (timeSinceLastRadarCheck >= activationDelay && !wasMoving)
            {
                Debug.Log("<color=red>[Surveyor]</color> You haven't checked in a full minute. It begins to advance...");
            }

            float speedMultiplier = 1f;
            if (timeSinceLastRadarCheck > neglectThreshold + activationDelay)
            {
                speedMultiplier = 2f;
                if (Random.value < 0.01f)
                {
                    Debug.Log("<color=red>[Surveyor]</color> It's been too long. It advances rapidly...");
                }
            }

            currentDistance -= aggressiveSpeed * speedMultiplier * Time.deltaTime;
            currentDistance = Mathf.Max(currentDistance, 0f);
            isCurrentlyMoving = true;
        }

        if (currentDistance != previousDistance)
        {
            Vector3 directionAway = (transform.position - objectiveTransform.position).normalized;
            if (directionAway == Vector3.zero)
            {
                directionAway = Random.onUnitSphere;
                directionAway.y = 0;
                directionAway.Normalize();
            }

            MoveWithRockCollision(objectiveTransform.position + directionAway * currentDistance);
        }
    }

    Vector3 previousAudioPosition;
    bool audioPositionReady;
    bool movedSinceLastAudioUpdate;
    float lastAudioMovementTime = float.NegativeInfinity;

    void LateUpdate()
    {
        if (audioPositionReady && Vector3.ProjectOnPlane(transform.position - previousAudioPosition, Vector3.up).sqrMagnitude > .000001f)
            lastAudioMovementTime = Time.unscaledTime;
        // Replicated positions arrive less often than rendered frames.
        movedSinceLastAudioUpdate = audioPositionReady && Time.unscaledTime - lastAudioMovementTime < .15f;
        previousAudioPosition = transform.position;
        audioPositionReady = true;
        UpdateMovementSound();
    }

    void OnDisable()
    {
        if (movementAudioSource != null) movementAudioSource.Stop();
        audioPositionReady = false;
        lastAudioMovementTime = float.NegativeInfinity;
    }

    void UpdateMovementSound()
    {
        if (movementSound == null || movementAudioSource == null)
        {
            return;
        }

        bool audible = isCurrentlyMoving && movedSinceLastAudioUpdate && !hasKilled &&
            !NightTransition.BlocksGameplay && !PlayerDeathSpectator.SuppressLocalMonsterFootsteps;
        if (audible && !movementAudioSource.isPlaying)
        {
            movementAudioSource.clip = movementSound;
            movementAudioSource.volume = 0.3f;
            movementAudioSource.Play();
            Debug.Log("<color=cyan>[Surveyor]</color> Movement sound started - it's advancing...");
        }
        else if (!audible && movementAudioSource.isPlaying)
        {
            movementAudioSource.Stop();
        }
    }

    public void OnRadarChecked()
    {
        if (IsNetworkSessionActive() && (!IsSpawned || !IsServer))
        {
            return;
        }

        timeSinceLastRadarCheck = 0f;

        if (currentDistance < safeDistance)
        {
            isRetreating = true;
            retreatTimer = radarGracePeriod;
            Debug.Log($"<color=cyan>[Surveyor]</color> Radar checked! Distance: {currentDistance:F1}m - It retreats for now...");
        }
        else
        {
            Debug.Log($"<color=green>[Surveyor]</color> Radar checked! Distance: {currentDistance:F1}m - It maintains position.");
        }

        if (IsNetworkSessionActive() && IsServer)
        {
            TimeSinceLastRadarCheckNetwork.Value = timeSinceLastRadarCheck;
            IsRetreatingNetwork.Value = isRetreating;
        }
    }

    void CheckProximitySound()
    {
        if (proximitySound == null || audioSource == null)
        {
            return;
        }

        if (currentDistance <= safeDistance && !audioSource.isPlaying)
        {
            audioSource.clip = proximitySound;
            audioSource.loop = true;
            audioSource.volume = Mathf.Clamp01(1f - (currentDistance / safeDistance));
            audioSource.Play();
        }
        else if (currentDistance > safeDistance && audioSource.isPlaying)
        {
            audioSource.Stop();
        }
        else if (audioSource.isPlaying)
        {
            audioSource.volume = Mathf.Clamp01(1f - (currentDistance / safeDistance));
        }
    }

    void KillPlayerServer()
    {
        if (hasKilled)
        {
            return;
        }

        hasKilled = true;
        Debug.Log("<color=red>[Surveyor]</color> It got too close. You never saw it coming...");

        List<ulong> targetClients = new List<ulong>();
        if (NetworkManager.Singleton != null)
        {
            foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
            {
                if (client.PlayerObject != null)
                {
                    targetClients.Add(client.ClientId);
                }
            }
        }

        if (targetClients.Count == 0 && playerTransform != null)
        {
            OxygenSystem oxygenSystem = playerTransform.GetComponent<OxygenSystem>();
            if (oxygenSystem != null)
            {
                oxygenSystem.MarkDeadFromMonster();
            }
        }
        else
        {
            foreach (ulong clientId in targetClients)
            {
                MarkClientDeadServer(clientId);
            }

            ShowSurveyorDeathClientRpc();
        }

    }

    void KillPlayerOffline()
    {
        hasKilled = true;
        Debug.Log("<color=red>[Surveyor]</color> It got too close. You never saw it coming...");

        if (movementAudioSource != null && movementAudioSource.isPlaying)
        {
            movementAudioSource.Stop();
        }

        if (killSound != null && audioSource != null)
        {
            audioSource.Stop();
            audioSource.loop = false;
            audioSource.PlayOneShot(killSound);
        }

        OxygenSystem oxygenSystem = playerTransform != null ? playerTransform.GetComponent<OxygenSystem>() : FindObjectOfType<OxygenSystem>();
        if (oxygenSystem != null)
        {
            StartCoroutine(ShowSurveyorDeath(true));
            oxygenSystem.MarkDeadFromMonster();
        }
    }

    [ClientRpc]
    private void ShowSurveyorDeathClientRpc()
    {
        hasKilled = true;
        isCurrentlyMoving = false;
        if (movementAudioSource != null) movementAudioSource.Stop();
        if (audioSource != null)
        {
            audioSource.Stop(); audioSource.loop = false;
            if (killSound != null) audioSource.PlayOneShot(killSound);
        }
        StartCoroutine(ShowSurveyorDeath(false));
    }

    private void MarkClientDeadServer(ulong clientId)
    {
        if (!IsServer || NetworkManager.Singleton == null || !NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject == null)
        {
            return;
        }

        OxygenSystem oxygenSystem = client.PlayerObject.GetComponent<OxygenSystem>();
        if (oxygenSystem != null)
        {
            oxygenSystem.MarkDeadFromMonster();
        }
    }

    IEnumerator ShowSurveyorDeath(bool restartScene)
    {
        LocalJumpscarePresentation.Show(surveyorJumpscareImage, null, 3f, deathMessage, model: transform);
        yield return new WaitForSecondsRealtime(3f);
        if (restartScene && !IsNetworkSessionActive())
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public float GetCurrentDistance()
    {
        return IsNetworkSessionActive() ? CurrentDistanceNetwork.Value : currentDistance;
    }

    public bool IsInDangerZone()
    {
        return GetCurrentDistance() < safeDistance;
    }

    void PushNetworkStateFromServer()
    {
        YellerMoving.Value=yeller.WasAttracted;YellerPosition.Value=transform.position;YellerYaw.Value=transform.eulerAngles.y;
        CurrentDistanceNetwork.Value = currentDistance;
        IsRetreatingNetwork.Value = isRetreating;
        TimeSinceLastRadarCheckNetwork.Value = timeSinceLastRadarCheck;
    }

    void ApplyNetworkStateToClient()
    {
        if(YellerMoving.Value){transform.position=YellerPosition.Value;transform.rotation=Quaternion.Euler(0,YellerYaw.Value,0);currentDistance=CurrentDistanceNetwork.Value;isCurrentlyMoving=true;return;}
        currentDistance = CurrentDistanceNetwork.Value;
        isRetreating = IsRetreatingNetwork.Value;
        timeSinceLastRadarCheck = TimeSinceLastRadarCheckNetwork.Value;
        isCurrentlyMoving = !isRetreating && timeSinceLastRadarCheck >= activationDelay &&
            !(PowerSystem.Instance != null && PowerSystem.Instance.IsPowerOut);

        if (rockMotor != null) rockMotor.enabled = false;
        transform.position = YellerPosition.Value;
        transform.rotation = Quaternion.Euler(0, YellerYaw.Value, 0);
    }

    public override void OnNetworkDespawn() { if (movementAudioSource != null) movementAudioSource.Stop(); audioPositionReady = false; if (Instance == this) Instance = null; }
    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    bool IsNetworkSessionActive()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    }

    void RefreshLocalPlayerReference()
    {
        if (IsNetworkSessionActive() && NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null && NetworkManager.Singleton.LocalClient.PlayerObject != null)
        {
            playerTransform = NetworkManager.Singleton.LocalClient.PlayerObject.transform;
            return;
        }

        if (playerTransform != null)
        {
            return;
        }

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            playerTransform = player.transform;
        }
    }

    void OnDrawGizmosSelected()
    {
        if (objectiveTransform == null) return;

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(objectiveTransform.position, killDistance);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(objectiveTransform.position, safeDistance);

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(objectiveTransform.position, startingDistance);

        if (Application.isPlaying)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(objectiveTransform.position, transform.position);
            Gizmos.DrawWireSphere(transform.position, 2f);
        }
    }
}
