using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

// Scene-placed encounters: only the server chooses targets, moves, and resolves hits.
[RequireComponent(typeof(NetworkObject), typeof(CharacterController))]
public sealed class SandStalker : NetworkBehaviour
{
    public enum Phase { Roaming, Warning, Chasing, Retreating, Dormant }
    public bool burrow;
    public GameObject visual;
    public ParticleSystem smoke;
    public AudioClip warningClip, burrowingClip;
    public float speed = 10.5f, sightRange = 32f;
    public const float BurrowRespawnSeconds = 30f;
    const float HopDuration = .75f;
    const float LandingPause = .5f;
    // The authored clip returns to ground height about three quarters through its cycle.
    const float HopLandingPose = .75f;
    public NetworkVariable<Vector3> Position = new NetworkVariable<Vector3>();
    public NetworkVariable<float> Heading = new NetworkVariable<float>();
    public NetworkVariable<double> HopStarted = new NetworkVariable<double>(-1);
    public NetworkVariable<int> State = new NetworkVariable<int>();
    public NetworkVariable<int> Cue = new NetworkVariable<int>();
    public NetworkVariable<ulong> TargetId = new NetworkVariable<ulong>(ulong.MaxValue);
    public NetworkVariable<double> DormantUntil = new NetworkVariable<double>();
    public Phase CurrentPhase => Online && IsSpawned ? (Phase)State.Value : phase;
    public PlayerController CurrentTarget => target;
    public int LocalWarnings { get; private set; }
    public int LocalDeaths { get; private set; }
    public AudioSource WarningSource => warningSource;
    public AudioSource BurrowingSource => diggingSource;

    CharacterController motor;
    Animator visualAnimator;
    int hopAnimation;
    Vector3 visualRest;
    bool placedOnRoute;
    float stalledHops;
    double hopStarted = -1;
    float hopProgress;
    AudioSource warningSource, diggingSource;
    AudioClip generatedWarning, generatedDigging;
    PlayerController target;
    Vector3 home, destination, strikePoint;
    float until, gravity, nextScan, nextWander, nextHandoff, nextRetreatPoint, strikeAt;
    int seenCue;
    double dormantUntil;
    Phase phase;
    bool wasOnline, strikePending, dodged, ready, offlineReady, yellerCalled;
    readonly TerrainRockRoute route = new TerrainRockRoute();
    readonly List<PlayerController> players = new List<PlayerController>();
    bool Online => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    double Now => Online ? NetworkManager.Singleton.ServerTime.Time : Time.realtimeSinceStartupAsDouble;
    float ExtraBodyRadius => motor.radius * (Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z)) - 1f);
    Vector3 SightCenter => transform.TransformPoint(motor.center);

    public bool TryNeutralizeForDefense(float seconds)
    {
        if (!isActiveAndEnabled || !ready || phase == Phase.Dormant ||
            (Online && (!IsSpawned || !IsServer))) return false;
        Rest(seconds);
        if (Online) Publish();
        Present();
        return true;
    }

    void Awake()
    {
        motor = GetComponent<CharacterController>();
        motor.enabled = false;
        motor.minMoveDistance = 0f;
        if (visual != null)
        {
            visualRest = visual.transform.localPosition;
            visualAnimator = visual.GetComponentInChildren<Animator>(true);
            if (!burrow && visualAnimator != null)
            {
                hopAnimation = Animator.StringToHash("Base Layer.Hop");
                visualAnimator.applyRootMotion = false;
                visualAnimator.speed = 0;
            }
        }
        home = destination = transform.position;
        warningSource = gameObject.AddComponent<AudioSource>();
        diggingSource = gameObject.AddComponent<AudioSource>();
        foreach (var source in new[] { warningSource, diggingSource }) {
            source.playOnAwake = false; source.spatialBlend = 1; source.dopplerLevel = 0;
            source.minDistance = 3; source.maxDistance = 48; source.rolloffMode = AudioRolloffMode.Linear;
        }
        warningSource.volume = .36f; diggingSource.volume = .30f; diggingSource.loop = true;
        if (warningClip == null) warningClip = generatedWarning = MakeCue(false);
        if (burrowingClip == null) burrowingClip = generatedDigging = MakeCue(true);
        diggingSource.clip = burrowingClip;
        ready = true;
    }

    AudioClip MakeCue(bool rumble)
    {
        const int rate = 22050;
        var samples = new float[rate]; var random = new System.Random(rumble ? 128 : 433);
        for (int i = 0; i < rate; i++) {
            float t = (float)i / rate, noise = (float)random.NextDouble() * 2 - 1;
            float envelope = rumble ? 1 : Mathf.Sin(Mathf.PI * t);
            samples[i] = envelope * (rumble ? .22f * noise + .3f * Mathf.Sin(2 * Mathf.PI * 65 * t)
                : (.22f * noise + .2f * Mathf.Sin(2 * Mathf.PI * (240 * t + .4f * Mathf.Sin(t * 20)))) * (.3f + .7f * Mathf.Pow(Mathf.Sin(t * 18), 2)));
        }
        var clip = AudioClip.Create(rumble ? "Sand burrowing" : "Distant whisper laugh", rate, 1, rate, false);
        clip.SetData(samples, 0); return clip;
    }

    public override void OnNetworkSpawn()
    {
        wasOnline = true; seenCue = Cue.Value; motor.enabled = IsServer;
        if (IsServer) { Snap(Ground(transform.position)); Position.Value = transform.position; Publish(); }
        else { transform.SetPositionAndRotation(Position.Value, Quaternion.Euler(0, Heading.Value, 0)); phase = (Phase)State.Value; }
        Present();
    }

    public override void OnNetworkDespawn() { motor.enabled = false; StopPresentation(); target = null; }

    void Update()
    {
        if (!ready) return;
        if (Online) {
            if (!IsSpawned) return;
            if (!IsServer) {
                transform.position = Vector3.Lerp(transform.position, Position.Value, 1 - Mathf.Exp(-25 * Time.deltaTime));
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, Heading.Value, 0), 1 - Mathf.Exp(-18 * Time.deltaTime));
                phase = (Phase)State.Value; Present(); return;
            }
        } else {
            if (wasOnline) return;
            if (!offlineReady) { Snap(Ground(transform.position)); motor.enabled = true; offlineReady = true; }
        }
        if (!NightTransition.BlocksGameplay && Time.timeScale > 0 && Networking.NetworkLevelProgression.Instance?.IsTransferring != true) Tick();
        if (Online) Publish();
        Present();
    }

    void Publish()
    {
        Position.Value = transform.position; State.Value = (int)phase;
        Heading.Value = transform.eulerAngles.y;
        HopStarted.Value = hopStarted;
        TargetId.Value = target != null && target.IsSpawned ? target.OwnerClientId : ulong.MaxValue;
    }

    bool Living(PlayerController player)
    {
        if (player == null || DevPlay.HiddenFromMonsters(player)) return false;
        if (Online) {
            var life = player.GetComponent<NetworkOxygenState>();
            return player.IsSpawned && life != null && life.IsSpawned && !life.IsDead.Value && !life.IsInBunker.Value &&
                NetworkManager.ConnectedClients.TryGetValue(player.OwnerClientId, out var client) && client.PlayerObject == player.NetworkObject;
        }
        var oxygen = player.GetComponent<OxygenSystem>();
        return player.isActiveAndEnabled && (oxygen == null || !oxygen.IsDead() && !oxygen.IsInsideBunkerZone());
    }

    void GatherPlayers()
    {
        players.Clear();
        if (Online) {
            foreach (var client in NetworkManager.ConnectedClientsList) {
                var player = client.PlayerObject != null ? client.PlayerObject.GetComponent<PlayerController>() : null;
                if (Living(player)) players.Add(player);
            }
        } else foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            if (Living(player)) players.Add(player);
    }

    bool ClearLine(Vector3 from, Vector3 to, PlayerController player)
    {
        Vector3 delta = to - from;
        foreach (var hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore)) {
            if (hit.transform.IsChildOf(transform) || hit.transform.IsChildOf(player.transform)) continue;
            // Other players do not become a solid wall for perception or beam checks.
            if (hit.collider.GetComponentInParent<PlayerController>() != null) continue;
            return false;
        }
        return true;
    }

    bool Visible(PlayerController player, float range)
    {
        return Living(player) && Vector3.Distance(transform.position, player.transform.position) <= range &&
            ClearLine(SightCenter, player.transform.position + Vector3.up, player);
    }

    PlayerController FindTarget(PlayerController exclude = null)
    {
        PlayerController best = null; float nearest = sightRange;
        foreach (var player in players) {
            if (!Living(player)) continue;
            float distance = Vector3.Distance(transform.position, player.transform.position);
            if (player != exclude && distance < nearest && Visible(player, sightRange)) { best = player; nearest = distance; }
        }
        return best;
    }

    Vector3 Eye(PlayerController player) => player.playerCamera != null ? player.playerCamera.position : player.transform.position + Vector3.up * 1.6f;
    Vector3 ViewDirection(PlayerController player) => Quaternion.Euler(player.GetCameraPitch(), player.transform.eulerAngles.y, 0) * Vector3.forward;
    bool InPlayerView(PlayerController player) => Vector3.Angle(ViewDirection(player), SightCenter - Eye(player)) < 65 && Visible(player, 38);

    bool Lit()
    {
        foreach (var player in players) {
            if (!Living(player)) continue;
            var oxygen = player.GetComponent<OxygenSystem>();
            bool on = Online && oxygen != null && oxygen.IsSpawned && oxygen.IsFlashlightEnabledNetwork.Value;
            float range = 22, halfAngle = 22;
            foreach (var light in player.GetComponentsInChildren<Light>(true)) {
                if (light.type != LightType.Spot) continue;
                if (!Online) on = light.enabled && light.gameObject.activeInHierarchy;
                range = Mathf.Min(22, light.range); halfAngle = light.spotAngle * .5f;
                break;
            }
            if (!on || !Living(player)) continue;
            Vector3 eye = Eye(player);
            Vector3 direction = ViewDirection(player);
            if (InBeam(player, eye, direction, SightCenter, range, halfAngle)) return true;
            if (Mathf.Abs(transform.lossyScale.y) > 1.01f &&
                InBeam(player, eye, direction, transform.position + Vector3.up * motor.center.y, range, halfAngle)) return true;
        }
        return false;
    }

    bool InBeam(PlayerController player, Vector3 origin, Vector3 direction, Vector3 point, float range, float halfAngle)
    {
        Vector3 delta = point - origin;
        return delta.sqrMagnitude <= range * range && Vector3.Angle(direction, delta) <= halfAngle &&
            ClearLine(origin, point, player);
    }

    void Warn()
    {
        phase = Phase.Warning; until = Time.time + (burrow ? 1.2f : .75f); strikePending = dodged = false;
        if (Online) Cue.Value++; else PlayWarning();
    }

    void ChooseRetreat()
    {
        Vector3 away = Vector3.ProjectOnPlane(transform.position - target.transform.position, Vector3.up).normalized;
        if (away.sqrMagnitude < .1f) away = -ViewDirection(target);
        // A side route carries it around the victim, rather than back down the same line.
        destination = Ground(target.transform.position + Quaternion.Euler(0, Random.value < .5f ? 105 : -105, 0) * away * 25);
        nextRetreatPoint = Time.time + 5;
    }

    void Rest(float seconds)
    {
        target = null; phase = Phase.Dormant; until = Time.time + seconds; strikePending = dodged = false; motor.enabled = false;
        hopStarted = -1;
        dormantUntil = Now + seconds;
        if (Online) DormantUntil.Value = dormantUntil;
    }

    void Tick()
    {
        if (phase == Phase.Dormant) {
            if (Now < dormantUntil) return;
            Snap(Ground(home)); phase = Phase.Roaming; nextScan = 0; until = 0;
            if (Online) DormantUntil.Value = 0;
        }
        if (!burrow && !placedOnRoute)
        {
            var surface = TerrainRockNavigation.ForScene(gameObject.scene);
            if (surface != null && surface.Ready && UnityEngine.AI.NavMesh.SamplePosition(transform.position, out var hit, 24f, UnityEngine.AI.NavMesh.AllAreas))
            {
                if ((hit.position-transform.position).sqrMagnitude > .25f) Snap(Ground(hit.position));
                home = transform.position;
                nextWander = 0;
                placedOnRoute = true;
            }
        }
        bool attracted=Lamplighter.TryCall(this,transform.position,out var screaming) || Yeller.TryAttract(this,out screaming,out _);
        if(attracted){if(!yellerCalled||target!=screaming){strikePending=dodged=false;}target=screaming;phase=Phase.Chasing;yellerCalled=true;}
        else if(yellerCalled){yellerCalled=false;strikePending=dodged=false;if(Visible(target,sightRange)){Warn();}else{target=null;phase=Phase.Roaming;until=0;nextWander=0;}}
        if (phase != Phase.Roaming && !Living(target)) { Rest(burrow ? BurrowRespawnSeconds : 5); return; }
        if (!motor.enabled) motor.enabled = true;
        if (Time.time >= nextScan) { nextScan = Time.time + .1f; GatherPlayers(); }
        if (phase == Phase.Roaming && Time.time >= until) {
            target = FindTarget(); if (target != null) { nextHandoff = Time.time + 4; Warn(); }
        }
        if (!attracted && !burrow && (phase == Phase.Chasing || phase == Phase.Warning) && Lit()) {
            phase = Phase.Retreating; until = Time.time + 2; ChooseRetreat();
        }
        if (phase == Phase.Warning && Time.time >= until) phase = Phase.Chasing;
        if (!attracted && !burrow && phase == Phase.Chasing && Time.time >= nextHandoff) {
            PlayerController other = null; float nearest = 12;
            foreach (var candidate in players) {
                if (candidate == target || !Living(candidate) || Vector3.Distance(candidate.transform.position, target.transform.position) > 6) continue;
                float distance = Vector3.Distance(candidate.transform.position, transform.position);
                if (distance <= nearest && Visible(candidate, 12)) { nearest = distance; other = candidate; }
            }
            if (other != null) {
                target = other; nextHandoff = Time.time + 8; Warn();
            }
        }
        if (phase == Phase.Retreating && Time.time >= until && !InPlayerView(target)) Warn();

        Vector3 step = Vector3.zero;
        if (phase == Phase.Chasing) {
            Vector3 aim = target.transform.position;
            if (burrow && strikePending) {
                motor.enabled = false;
                float distance = Vector3.ProjectOnPlane(aim - strikePoint, Vector3.up).magnitude;
                float strikeRadius = Mathf.Max(.25f, 1.6f + ExtraBodyRadius);
                dodged |= distance <= strikeRadius && JumpSafe(target);
                if (Time.time < strikeAt) return;
                strikePending = false;
                if (dodged) { Rest(BurrowRespawnSeconds); return; }
                if (distance <= strikeRadius) { Kill(target); Rest(BurrowRespawnSeconds); return; }
                // Running on the ground does not consume an attack or open a free cooldown.
            }
            Vector3 delta = Vector3.ProjectOnPlane(aim - transform.position, Vector3.up);
            float travel = speed * Time.deltaTime;
            step = delta.normalized * Mathf.Min(delta.magnitude, travel);
            float contactRange = Mathf.Max(.25f, (burrow ? Mathf.Max(.25f, travel) : 1.1f) + ExtraBodyRadius);
            if (delta.magnitude <= contactRange) {
                if (burrow) {
                    strikePoint = transform.position; motor.enabled = false;
                    strikePending = true; dodged = JumpSafe(target);
                    // Brief host-side grace allows an owning client's jump update to arrive.
                    strikeAt = Time.time + .18f; return;
                }
                if (Visible(target, 2 + Mathf.Max(0, ExtraBodyRadius))) { Kill(target); Rest(5); return; }
            }
        } else if (phase == Phase.Retreating) {
            if (Time.time >= nextRetreatPoint || Vector3.Distance(transform.position, destination) < 2) ChooseRetreat();
            step = Vector3.ProjectOnPlane(destination - transform.position, Vector3.up).normalized * speed * 1.35f * Time.deltaTime;
        } else if (phase == Phase.Roaming) {
            if (Time.time >= nextWander || Vector3.Distance(transform.position, destination) < 2) {
                var offset = Random.insideUnitCircle * 25; destination = Ground(home + new Vector3(offset.x, 0, offset.y)); nextWander = Time.time + 5;
            }
            step = Vector3.ProjectOnPlane(destination - transform.position, Vector3.up).normalized * 2 * Time.deltaTime;
        }
        {
            if (!motor.enabled) motor.enabled = true;
            var surface = TerrainRockNavigation.ForScene(gameObject.scene);
            if (surface != null && surface.Ready && step.sqrMagnitude > 0) {
                Vector3 goal = phase == Phase.Chasing ? target.transform.position : destination;
                step = route.Direction(motor, goal, step.normalized) * step.magnitude;
            }
            if (!burrow) step = HopStep(step);
            if (step.sqrMagnitude > 0)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(step), 540 * Time.deltaTime);
            gravity = motor.isGrounded ? -2 : Mathf.Max(-40, gravity - 25 * Time.deltaTime);
            Vector3 previous = transform.position;
            motor.Move(step + Vector3.up * gravity * Time.deltaTime);
            if (!burrow && phase == Phase.Roaming)
            {
                if (Vector3.ProjectOnPlane(transform.position - previous, Vector3.up).sqrMagnitude > .00001f) stalledHops = 0;
                else stalledHops += Time.deltaTime;
                if (stalledHops > HopDuration + LandingPause + .5f)
                {
                    nextWander = 0;
                    stalledHops = 0;
                }
            }
        }
    }

    Vector3 HopStep(Vector3 step)
    {
        double now = Now;
        if (hopStarted < 0 || now >= hopStarted + HopDuration + LandingPause)
        {
            if (step.sqrMagnitude == 0) return step;
            hopStarted = now;
            hopProgress = 0;
        }

        float current = Mathf.Clamp01((float)(now - hopStarted) / HopDuration);
        float distanceFraction = Mathf.SmoothStep(0, 1, current) - Mathf.SmoothStep(0, 1, hopProgress);
        hopProgress = current;
        return step * (distanceFraction * HopDuration / Mathf.Max(Time.deltaTime, .0001f));
    }

    public static bool JumpSafe(PlayerController player)
    {
        var body = player.GetComponent<CharacterController>();
        Vector3 feet = body != null ? player.transform.TransformPoint(body.center - Vector3.up * body.height * .5f) : player.transform.position;
        bool grounded = player.GetNetworkGrounded();
        if (player.IsSpawned && !player.IsOwner) {
            var movement = player.GetComponent<NetworkPlayerMovementState>();
            if (movement != null && movement.IsSpawned) grounded = movement.IsGrounded.Value;
        }
        return !grounded && feet.y - Ground(feet).y > .35f;
    }

    static Vector3 Ground(Vector3 point)
    {
        foreach (var terrain in Terrain.activeTerrains) {
            var origin = terrain.transform.position; var size = terrain.terrainData.size;
            if (point.x >= origin.x && point.x <= origin.x + size.x && point.z >= origin.z && point.z <= origin.z + size.z) {
                point.y = terrain.SampleHeight(point) + origin.y + .05f; return point;
            }
        }
        float closest = float.PositiveInfinity; Vector3 grounded = point;
        foreach (var hit in Physics.RaycastAll(point + Vector3.up * 100, Vector3.down, 250, ~0, QueryTriggerInteraction.Ignore)) {
            if (hit.collider.GetComponentInParent<PlayerController>() != null || hit.collider.GetComponentInParent<SandStalker>() != null) continue;
            if (hit.distance < closest) { closest = hit.distance; grounded.y = hit.point.y + .05f; }
        }
        return grounded;
    }

    void Snap(Vector3 point) { bool active = motor.enabled; motor.enabled = false; transform.position = point; motor.enabled = active; }
    void Kill(PlayerController player)
    {
        if (!Living(player) || DevPlay.IsInvincible(player)) return;
        if (Online) {
            var life = player.GetComponent<NetworkOxygenState>(); life.UseBlackDeathIntro.Value = false; life.IsDead.Value = true;
            KillClientRpc(new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { player.OwnerClientId } } });
        } else { LocalDeaths++; player.GetComponent<OxygenSystem>()?.MarkDeadFromMonster(); }
    }
    [ClientRpc] void KillClientRpc(ClientRpcParams rpc = default) { LocalDeaths++; NetworkManager.LocalClient?.PlayerObject?.GetComponent<OxygenSystem>()?.MarkDeadFromMonster(); }
    void PlayWarning() { LocalWarnings++; warningSource.PlayOneShot(warningClip); }
    void Present()
    {
        if (visual != null) visual.SetActive(phase != Phase.Dormant && (!burrow || phase != Phase.Chasing));
        if (!burrow && visual != null && visual.activeInHierarchy)
        {
            double started = Online ? HopStarted.Value : hopStarted;
            float progress = started < 0 ? 0 : (float)(Now - started) * HopLandingPose / HopDuration;
            // The looping state is driven by the same hop clock as the authoritative movement.
            float flight = Mathf.Clamp01(progress / HopLandingPose);
            visual.transform.localPosition = visualRest + Vector3.up * (.55f * 4 * flight * (1-flight));
            if (visualAnimator != null && visualAnimator.runtimeAnimatorController != null)
                visualAnimator.Play(hopAnimation, 0, Mathf.Clamp(progress, 0, HopLandingPose));
        }
        if (Online && seenCue != Cue.Value) { seenCue = Cue.Value; PlayWarning(); }
        bool underground = burrow && phase == Phase.Chasing;
        if (smoke != null) { if (underground && !smoke.isPlaying) smoke.Play(); else if (!underground && smoke.isPlaying) smoke.Stop(); }
        bool audibleDigging = underground && !NightTransition.BlocksGameplay &&
            !PlayerDeathSpectator.SuppressLocalMonsterFootsteps;
        if (audibleDigging && !diggingSource.isPlaying) diggingSource.Play();
        else if (!audibleDigging && diggingSource.isPlaying) diggingSource.Stop();
    }
    void StopPresentation() { if (warningSource != null) warningSource.Stop(); if (diggingSource != null) diggingSource.Stop(); if (smoke != null) smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); }
    void OnDisable() => StopPresentation();
    public override void OnDestroy() { if (generatedWarning != null) Destroy(generatedWarning); if (generatedDigging != null) Destroy(generatedDigging); base.OnDestroy(); }
}
