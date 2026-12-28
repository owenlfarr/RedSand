using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : NetworkBehaviour
{
    [Header("Movement Settings")]
    public float walkSpeed = 5f;
    public float sprintSpeed = 10f;
    public float gravity = -9.81f;
    public float jumpHeight = 2f;

    [Header("Sprint Settings")]
    public float maxSprintDuration = 10f;
    public float sprintRechargeDelay = 2f;
    public float sprintRechargeRate = 5f;

    [Header("Camera Settings")]
    public Transform playerCamera;
    public float mouseSensitivity = 2f;
    public float verticalLookLimit = 80f;
    public float normalFOV = 60f;
    public float sprintFOV = 70f;
    public float fovTransitionSpeed = 5f;

    [Header("Head Bob Settings")]
    public bool enableHeadBob = true;
    public float walkBobSpeed = 14f;
    public float walkBobAmount = 0.2f;
    public float sprintBobSpeed = 18f;
    public float sprintBobAmount = 0.3f;
    public float tiltAmount = 2f;

    [Header("Landing Impact Settings")]
    public bool enableLandingImpact = true;
    public float landingImpactAmount = 0.15f;
    public float landingRecoverySpeed = 8f;

    private CharacterController controller;
    private NetworkPlayerMovementState movementState;
    private OxygenSystem oxygenSystem;
    private Vector3 velocity;
    private Vector3 fallRecoveryPosition;
    private Quaternion fallRecoveryRotation;
    private float fallRecoveryHeight;

    private void RecoverFromMapFall()
    {
        if (controller == null || (IsSpawned && !IsOwner)) return;
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !IsSpawned) return;
        if (oxygenSystem != null && oxygenSystem.IsDead()) return;
        if (NightTimeManager.Instance?.InEpilogue == true && transform.position.y < -90 && transform.position.y > -117) return;
        if (transform.position.y >= fallRecoveryHeight) return;

        bool controllerEnabled = controller.enabled;
        controller.enabled = false;
        transform.SetPositionAndRotation(fallRecoveryPosition, fallRecoveryRotation);
        var networkTransform = GetComponent<Networking.OwnerNetworkTransform>();
        if (IsSpawned && networkTransform != null)
            networkTransform.Teleport(fallRecoveryPosition, fallRecoveryRotation, transform.localScale);
        velocity = Vector3.zero;
        landingImpactOffset = 0f;
        controller.enabled = controllerEnabled;
        Physics.SyncTransforms();
    }

    private void InitializeFallRecovery()
    {
        fallRecoveryPosition = transform.position;
        fallRecoveryRotation = transform.rotation;
        var points = FindObjectsOfType<Networking.NetworkStartPosition>();
        System.Array.Sort(points, (a, b) => string.CompareOrdinal(a.name, b.name));
        if (points.Length > 0)
        {
            var point = points[(int)(OwnerClientId % (ulong)points.Length)].transform;
            fallRecoveryPosition = point.position;
            fallRecoveryRotation = point.rotation;
        }
        float lowestGround = fallRecoveryPosition.y;
        foreach (var terrain in Terrain.activeTerrains)
            lowestGround = Mathf.Min(lowestGround, terrain.transform.position.y);
        fallRecoveryHeight = lowestGround - 50f;
    }
    private bool isGrounded;
    private bool wasGrounded;
    private float sprintEnergy;
    private float sprintRechargeTimer;
    private bool canSprint;
    private float verticalRotation = 0f;
    private Camera cam;
    private AudioListener cameraAudioListener;
    private float bobTimer = 0f;
    public Vector3 cameraStartPos;
    private float landingImpactOffset = 0f;
    [HideInInspector] public Vector3 externalCameraOffset = Vector3.zero;
    readonly MeteorLookAssist meteorLook = new MeteorLookAssist();
    MeteorStrike meteorLookTarget;

    public bool BeginMeteorLook(MeteorStrike target)
    {
        if (target == null || playerCamera == null || !CanProcessLocalInput()) return false;
        meteorLookTarget = target;
        meteorLook.Begin();
        return true;
    }

    public bool PresentationReady {get;private set;}

    private void Start()
    {
        if (GetComponent<PlayerSurfaceAudio>() == null) gameObject.AddComponent<PlayerSurfaceAudio>();
        if (GetComponent<SurvivalTutorial>() == null) gameObject.AddComponent<SurvivalTutorial>();
        if (GetComponent<MonsterGuideDiscovery>() == null) gameObject.AddComponent<MonsterGuideDiscovery>();
        if (GetComponent<RockThrower>() == null) gameObject.AddComponent<RockThrower>();
        if (GetComponent<BunkerTablet>() == null) gameObject.AddComponent<BunkerTablet>();
        if (GetComponent<FirstPersonHeadVisibility>() == null) gameObject.AddComponent<FirstPersonHeadVisibility>();
        controller = GetComponent<CharacterController>();
        movementState = GetComponent<NetworkPlayerMovementState>();
        oxygenSystem = GetComponent<OxygenSystem>();
        InitializeFallRecovery();
        mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("MouseSensitivity", mouseSensitivity), 0.25f, 8f);
        sprintEnergy = maxSprintDuration;
        canSprint = true;
        wasGrounded = true;

        if (playerCamera == null)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                playerCamera = mainCam.transform;
            }
        }

        if (playerCamera != null)
        {
            cam = playerCamera.GetComponent<Camera>();
            cameraAudioListener = playerCamera.GetComponent<AudioListener>();
            if (cam != null)
            {
                cam.fieldOfView = normalFOV;
                // Keep the near-plane corners inside the player's wall clearance,
                // including the forward camera offset, sprint bob and wider FOV.
                cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, 0.03f);
            }
            cameraStartPos = playerCamera.localPosition;
            Debug.Log($"Camera start position captured: {cameraStartPos}");
        }

        // Cover the normal view and the separate spectator view on every player.
        // The effect is local rendering only; AI and replicated state are untouched.
        foreach (Camera playerView in GetComponentsInChildren<Camera>(true))
        {
            if (playerView.targetTexture == null && playerView.GetComponent<OpaqueDistanceFog>() == null)
                playerView.gameObject.AddComponent<OpaqueDistanceFog>();
        }

        ApplyLocalOwnershipPresentation();
        PresentationReady = true;
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        StopNightAmbience();
    }

    public override void OnNetworkSpawn()
    {
        Debug.Log($"[PlayerController] OnNetworkSpawn OwnerClientId={OwnerClientId} IsOwner={IsOwner} IsServer={IsServer} IsClient={IsClient}");
        ApplyLocalOwnershipPresentation();
    }

    private void Update()
    {
        EnforceCursorState();
        UpdateNightAmbience();
        if (NightTransition.BlocksGameplay) return;
        RecoverFromMapFall();
        if (PlayerSettingsUI.IsGameMenuOpen && movementState != null && IsSpawned && IsOwner)
        {
            movementState.MoveInput.Value = Vector2.zero;
            movementState.IsSprinting.Value = false;
        }
        if (!CanProcessLocalInput())
        {
            return;
        }

        HandleGroundCheck();
        HandleMovement();
        HandleJump();
        HandleSprint();
    }

    private AudioSource woodAmbience, bunkerVentilation;
    private float nextWoodCreak;

    private void UpdateNightAmbience()
    {
        var network = NetworkManager.Singleton;
        bool online = network != null && network.IsListening;
        if ((online && (!IsSpawned || !IsOwner || network.LocalClient?.PlayerObject != NetworkObject)) ||
            !NightTransition.IsNightScene(SceneManager.GetActiveScene().name) ||
            NightTransition.BlocksGameplay || PlayerDeathSpectator.SuppressLocalMonsterFootsteps)
        {
            StopNightAmbience();
            return;
        }

        UpdateBunkerVentilation();
        if (nextWoodCreak == 0f)
            nextWoodCreak = Time.time + Random.Range(60f, 120f);
        if (Time.time < nextWoodCreak)
            return;

        if (woodAmbience == null)
        {
            woodAmbience = gameObject.AddComponent<AudioSource>();
            woodAmbience.playOnAwake = false;
            woodAmbience.loop = false;
            woodAmbience.spatialBlend = 0f;
            woodAmbience.volume = 0.16f;
            woodAmbience.clip = Resources.Load<AudioClip>("OccasionalWoodCreak");
        }

        float duration = 0f;
        if (woodAmbience.clip != null)
        {
            duration = Mathf.Min(woodAmbience.clip.length, Random.Range(1.5f, 3f));
            woodAmbience.time = Random.Range(0f, Mathf.Max(0f, woodAmbience.clip.length - duration));
            double start = AudioSettings.dspTime + .05;
            woodAmbience.PlayScheduled(start);
            woodAmbience.SetScheduledEndTime(start + duration);
        }
        nextWoodCreak = Time.time + duration + Random.Range(90f, 180f);
    }

    private AudioSource bunkerStructure;
    private bool bunkerWasPowered;
    private bool wasInsideBunker;

    private void UpdateBunkerVentilation()
    {
        bool inside = oxygenSystem != null && oxygenSystem.IsInBunker();
        bool poweredBunker = inside && (PowerSystem.Instance == null || !PowerSystem.Instance.IsPowerOut);
        if (inside && wasInsideBunker && poweredBunker != bunkerWasPowered)
        {
            if (bunkerStructure == null)
            {
                bunkerStructure = gameObject.AddComponent<AudioSource>();
                bunkerStructure.playOnAwake = false;
                bunkerStructure.spatialBlend = 0f;
                bunkerStructure.volume = .28f;
            }
            var clip = Resources.Load<AudioClip>(poweredBunker ? "BunkerPowerRestore" : "BunkerPowerDrop");
            if (clip != null) bunkerStructure.PlayOneShot(clip);
        }
        bunkerWasPowered = poweredBunker;
        wasInsideBunker = inside;
        if (!poweredBunker)
        {
            if (bunkerVentilation != null && bunkerVentilation.isPlaying) bunkerVentilation.Stop();
            return;
        }

        if (bunkerVentilation == null)
        {
            bunkerVentilation = gameObject.AddComponent<AudioSource>();
            bunkerVentilation.playOnAwake = false;
            bunkerVentilation.spatialBlend = 0f;
            bunkerVentilation.loop = true;
            bunkerVentilation.volume = 0.19f;
            bunkerVentilation.clip = Resources.Load<AudioClip>("BunkerVentilation");
        }
        if (bunkerVentilation.clip != null && !bunkerVentilation.isPlaying) bunkerVentilation.Play();
    }

    private void StopNightAmbience()
    {
        if (bunkerVentilation != null && bunkerVentilation.isPlaying) bunkerVentilation.Stop();
        if (woodAmbience != null && nextWoodCreak != 0f)
            woodAmbience.Stop();
        nextWoodCreak = 0f;
        wasInsideBunker = false;
        if (bunkerStructure != null) bunkerStructure.Stop();
    }

    PlayerAnimationSnapshot localAnimation;
    bool animationTakeoff;
    private const float FallAnimationDelay = 0.15f;
    private float lastAnimationGroundContact = float.NegativeInfinity;
    public PlayerAnimationSnapshot LocalAnimation=>localAnimation;
    void PublishAnimation()
    {
        bool online=NetworkManager.Singleton!=null&&NetworkManager.Singleton.IsListening;
        if(online&&(!IsSpawned||!IsOwner))return;
        if(controller==null)return;
        bool dead=oxygenSystem!=null&&oxygenSystem.IsDead();
        bool suppressed=dead||LockerInteractionNew.LocalPlayerHidden||NightTransition.BlocksGameplay||(movementState!=null&&movementState.IsSpawned&&!movementState.MovementEnabled.Value);
        double now=online?NetworkManager.Singleton.ServerTime.Time:Time.realtimeSinceStartupAsDouble;
        bool grounded = controller.isGrounded && velocity.y <= 0f;
        if (suppressed)
            lastAnimationGroundContact = float.NegativeInfinity;
        else if (grounded)
            lastAnimationGroundContact = Time.time;

        // Downhill movement can briefly lose contact between steps.
        bool airborne = !suppressed && !grounded &&
            (animationTakeoff || localAnimation.Airborne ||
             Time.time - lastAnimationGroundContact >= FallAnimationDelay);
        if(airborne&&!localAnimation.Airborne){localAnimation.JumpSequence++;localAnimation.JumpedAt=now;localAnimation.LandedAt=0;localAnimation.Takeoff=animationTakeoff;}
        if(!airborne&&localAnimation.Airborne)localAnimation.LandedAt=now;
        localAnimation.Airborne=airborne;localAnimation.Suppressed=suppressed;
        localAnimation.Move=suppressed?Vector2.zero:Vector2.ClampMagnitude(GetMoveInput(),1);
        localAnimation.Sprint=!suppressed&&IsSprinting();
        animationTakeoff=false;
        if(online&&movementState!=null&&movementState.IsSpawned){movementState.Animation.Value=localAnimation;movementState.IsGrounded.Value=suppressed||grounded;}
    }

    private void EnforceCursorState()
    {
        bool isLocal = !IsSpawned || IsOwner;
        if (!isLocal)
        {
            return;
        }

        string activeSceneName = SceneManager.GetActiveScene().name;
        bool isMenuScene = activeSceneName == "Menu" || activeSceneName == "MainMenu";
        bool shouldShowCursor = isMenuScene || PlayerSettingsUI.IsGameMenuOpen;
#if UNITY_EDITOR
        shouldShowCursor |= WeatherRangeController.MenuOpen;
#endif

        if (shouldShowCursor)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void LateUpdate()
    {
        PublishAnimation();
        if (!CanProcessLocalInput())
        {
            return;
        }

        HandleCameraLook();
        HandleFOV();
        HandleLandingImpact();
        HandleHeadBob();
    }

    private bool CanProcessLocalInput()
    {
        if (NightTimeManager.Instance is {InEpilogue:true} story && story.Record.phase>=NightTimeManager.Broadcast) return false;
#if UNITY_EDITOR
        if (WeatherRangeController.MenuOpen) return false;
#endif
        if (LockerInteractionNew.LocalPlayerHidden || PlayerSettingsUI.IsGameMenuOpen || SCameraNightVisionInteraction.Viewing) return false;
        if (oxygenSystem != null && oxygenSystem.IsDead())
        {
            return false;
        }

        return (!IsSpawned || IsOwner) && (movementState == null || movementState.MovementEnabled.Value);
    }

    private void ApplyLocalOwnershipPresentation()
    {
        if (playerCamera == null)
        {
            return;
        }

        bool isLocal = !IsSpawned || IsOwner;

        if (cam == null)
        {
            cam = playerCamera.GetComponent<Camera>();
        }

        if (cameraAudioListener == null)
        {
            cameraAudioListener = playerCamera.GetComponent<AudioListener>();
        }

        bool isDead = GetComponent<OxygenSystem>()?.IsDead() ?? false;
        bool spectating = GetComponent<PlayerDeathSpectator>()?.IsSpectating ?? false;
        if (cam != null)
        {
            cam.enabled = isLocal && !isDead;
        }

        if (cameraAudioListener != null)
        {
            cameraAudioListener.enabled = isLocal && (!isDead || !spectating);
        }

        string activeSceneName = SceneManager.GetActiveScene().name;
        bool isMenuScene = activeSceneName == "Menu" || activeSceneName == "MainMenu";

        if (isLocal && IsSpawned && !isMenuScene)
        {
            // The level's fallback camera is for scene previews/loading only.
            // Leaving its listener active doubles audio after the owner spawns.
            foreach (Camera sceneCamera in FindObjectsOfType<Camera>())
            {
                if (sceneCamera == cam || !sceneCamera.CompareTag("MainCamera") ||
                    sceneCamera.GetComponentInParent<PlayerController>() != null) continue;
                sceneCamera.enabled = false;
                if (sceneCamera.TryGetComponent<AudioListener>(out var listener)) listener.enabled = false;
            }
        }

        if (isLocal && !isMenuScene && !PlayerSettingsUI.IsGameMenuOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else if (isLocal && isMenuScene)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyLocalOwnershipPresentation();
        StopNightAmbience();
    }

    void HandleGroundCheck()
    {
        wasGrounded = isGrounded;
        isGrounded = controller.isGrounded;

        if (isGrounded && velocity.y < 0)
        {
            velocity.y = -2f;
        }

        if (!wasGrounded && isGrounded && enableLandingImpact)
        {
            landingImpactOffset = -landingImpactAmount;
        }

        if (movementState != null && movementState.IsSpawned)
        {
            movementState.IsGrounded.Value = isGrounded;
        }
    }

    private Vector3 weatherLaunch;

    internal void ApplyWeatherLaunch(Vector3 impulse)
    {
        if (IsSpawned && !IsOwner || controller == null || !controller.enabled ||
            !NightTimeManager.WeatherExposed(this)) return;
        weatherLaunch = Vector3.ProjectOnPlane(impulse, Vector3.up);
        velocity.y = Mathf.Max(velocity.y, impulse.y);
        controller.Move(Vector3.up * .35f);
        animationTakeoff = true;
    }

    void HandleMovement()
    {
        float horizontal = Input.GetAxis("Horizontal");
        float vertical = Input.GetAxis("Vertical");

        Vector3 move = transform.right * horizontal + transform.forward * vertical;

        float currentSpeed = (Input.GetKey(KeyCode.LeftShift) && canSprint && sprintEnergy > 0) ? sprintSpeed : walkSpeed;

        var wind = NightTimeManager.Instance != null ? NightTimeManager.Instance.WeatherWind(this) : Vector3.zero;
        controller.Move((move * currentSpeed + wind + weatherLaunch) * Time.deltaTime);
        weatherLaunch = Vector3.MoveTowards(weatherLaunch, Vector3.zero, Time.deltaTime * 7f);

        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);

        if (movementState != null && movementState.IsSpawned && IsOwner)
        {
            movementState.MoveInput.Value = new Vector2(horizontal, vertical);
        }
    }

    void HandleJump()
    {
        if (Input.GetKeyDown(KeyCode.Space) && isGrounded)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            animationTakeoff=true;
        }
    }

    void HandleSprint()
    {
        bool isSprinting = Input.GetKey(KeyCode.LeftShift) && canSprint && sprintEnergy > 0;

        if (isSprinting)
        {
            float moveInput = Mathf.Abs(Input.GetAxis("Horizontal")) + Mathf.Abs(Input.GetAxis("Vertical"));
            
            if (moveInput > 0.1f)
            {
                sprintEnergy -= Time.deltaTime;

                if (sprintEnergy <= 0)
                {
                    sprintEnergy = 0;
                    canSprint = false;
                    sprintRechargeTimer = 0f;
                }
            }
        }
        else
        {
            if (!canSprint)
            {
                sprintRechargeTimer += Time.deltaTime;

                if (sprintRechargeTimer >= sprintRechargeDelay)
                {
                    sprintEnergy += sprintRechargeRate * Time.deltaTime;

                    if (sprintEnergy >= maxSprintDuration)
                    {
                        sprintEnergy = maxSprintDuration;
                        canSprint = true;
                    }
                }
            }
            else
            {
                sprintEnergy += sprintRechargeRate * Time.deltaTime;
                sprintEnergy = Mathf.Min(sprintEnergy, maxSprintDuration);
            }
        }

        if (movementState != null && movementState.IsSpawned)
        {
            movementState.CanSprint.Value = canSprint;
            movementState.SprintEnergy.Value = sprintEnergy;
            movementState.IsSprinting.Value = isSprinting;
        }
    }

    void HandleCameraLook()
    {
        if (playerCamera == null) return;

        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        transform.Rotate(Vector3.up * mouseX);

        verticalRotation -= mouseY;
        if (meteorLookTarget != null)
        {
            if (!meteorLookTarget.IsAirborne) meteorLookTarget = null;
            else
            {
                float yaw = transform.eulerAngles.y;
                var oxygen = oxygenSystem != null ? oxygenSystem : GetComponent<OxygenSystem>();
                var mouse = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
                if (meteorLook.TryGuide(mouse, oxygen != null && !oxygen.IsInsideBunkerZone(),
                    meteorLookTarget.transform.position - playerCamera.position, ref yaw, ref verticalRotation,
                    verticalLookLimit, Time.deltaTime)) transform.rotation = Quaternion.Euler(0, yaw, 0);
                if (meteorLook.Cancelled) meteorLookTarget = null;
            }
        }
        verticalRotation = Mathf.Clamp(verticalRotation, -verticalLookLimit, verticalLookLimit);

        if (!enableHeadBob)
        {
            playerCamera.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
        }

        if (movementState != null && movementState.IsSpawned)
        {
            movementState.CameraPitch.Value = verticalRotation;
        }
    }

    void HandleFOV()
    {
        if (cam == null) return;

        bool isSprinting = Input.GetKey(KeyCode.LeftShift) && canSprint && sprintEnergy > 0;
        float moveInput = Mathf.Abs(Input.GetAxis("Horizontal")) + Mathf.Abs(Input.GetAxis("Vertical"));

        float targetFOV = (isSprinting && moveInput > 0.1f) ? sprintFOV : normalFOV;
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFOV, fovTransitionSpeed * Time.deltaTime);
    }

    void HandleLandingImpact()
    {
        if (playerCamera == null || !enableLandingImpact) return;

        if (Mathf.Abs(landingImpactOffset) > 0.001f)
        {
            landingImpactOffset = Mathf.Lerp(landingImpactOffset, 0f, landingRecoverySpeed * Time.deltaTime);
        }
        else
        {
            landingImpactOffset = 0f;
        }
    }

    private float thunderStart = -10f, thunderStrength;
    internal void ShakeFromThunder(float strength)
    {
        thunderStart = Time.unscaledTime;
        thunderStrength = strength;
    }

    void HandleHeadBob()
    {
        float age = Time.unscaledTime - thunderStart;
        Vector3 cameraOffset = externalCameraOffset;
        if (age < .8f)
        {
            float amplitude = .23f * thunderStrength * Mathf.Exp(-age * 5f) * (1f - age / .8f);
            cameraOffset += new Vector3(Mathf.Sin(age * 94f), Mathf.Cos(age * 73f), Mathf.Sin(age * 51f) * .5f) * amplitude;
        }
        if (playerCamera == null) return;

        if (!enableHeadBob)
        {
            playerCamera.localPosition = cameraStartPos + new Vector3(0f, landingImpactOffset, 0f) + cameraOffset;
            return;
        }

        float horizontal = Input.GetAxis("Horizontal");
        float vertical = Input.GetAxis("Vertical");
        float moveInput = Mathf.Abs(horizontal) + Mathf.Abs(vertical);

        if (isGrounded && moveInput > 0.1f)
        {
            bool isSprinting = Input.GetKey(KeyCode.LeftShift) && canSprint && sprintEnergy > 0;
            float currentBobSpeed = isSprinting ? sprintBobSpeed : walkBobSpeed;
            float currentBobAmount = isSprinting ? sprintBobAmount : walkBobAmount;

            bobTimer += Time.deltaTime * currentBobSpeed;

            float bobOffsetY = Mathf.Sin(bobTimer) * currentBobAmount;
            float bobOffsetX = Mathf.Cos(bobTimer / 2f) * currentBobAmount * 0.5f;

            float tiltZ = -horizontal * tiltAmount;

            Vector3 newPosition = cameraStartPos + new Vector3(bobOffsetX, bobOffsetY + landingImpactOffset, 0f) + cameraOffset;
            playerCamera.localPosition = newPosition;

            Quaternion targetRotation = Quaternion.Euler(verticalRotation, 0f, tiltZ);
            playerCamera.localRotation = targetRotation;
        }
        else
        {
            bobTimer = 0f;

            Vector3 targetPos = cameraStartPos + new Vector3(0f, landingImpactOffset, 0f) + cameraOffset;
            
            if (cameraOffset.magnitude > 0.001f)
            {
                playerCamera.localPosition = targetPos;
            }
            else
            {
                playerCamera.localPosition = Vector3.Lerp(playerCamera.localPosition, targetPos, Time.deltaTime * 10f);
            }
            
            playerCamera.localRotation = Quaternion.Slerp(playerCamera.localRotation, Quaternion.Euler(verticalRotation, 0f, 0f), Time.deltaTime * 10f);
        }
    }

    public float GetSprintEnergyPercentage()
    {
        return sprintEnergy / maxSprintDuration;
    }

    public bool IsMovementEnabled()
    {
        if (movementState != null && IsSpawned && !IsOwner)
        {
            return movementState.MovementEnabled.Value;
        }

        return true;
    }

    public Vector2 GetMoveInput()
    {
        if ((!IsSpawned || IsOwner) && PlayerSettingsUI.IsGameMenuOpen) return Vector2.zero;
        if (movementState != null && IsSpawned && !IsOwner)
        {
            return movementState.MoveInput.Value;
        }

        return new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical"));
    }

    public bool GetNetworkGrounded()
    {
        if (movementState != null && IsSpawned && !IsOwner)
        {
            return movementState.IsGrounded.Value;
        }

        return controller != null && controller.isGrounded;
    }

    public float GetCameraPitch()
    {
        if (movementState != null && IsSpawned && !IsOwner)
        {
            return movementState.CameraPitch.Value;
        }

        return verticalRotation;
    }

    public bool IsSprinting()
    {
        if ((!IsSpawned || IsOwner) && PlayerSettingsUI.IsGameMenuOpen) return false;
        if (movementState != null && IsSpawned && !IsOwner)
        {
            return movementState.IsSprinting.Value;
        }

        return Input.GetKey(KeyCode.LeftShift) && canSprint && sprintEnergy > 0;
    }

    [ServerRpc]
    public void RequestDanceServerRpc(ServerRpcParams rpcParams = default)
    {
        if (!IsSpawned || rpcParams.Receive.SenderClientId != OwnerClientId) return;
        PlayDanceClientRpc();
    }

    [ClientRpc]
    private void PlayDanceClientRpc()
    {
        GetComponent<PlayerBodyAnimator>()?.PlayDanceFromNetwork();
    }
}
