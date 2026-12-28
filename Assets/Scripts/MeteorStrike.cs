using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>One scene meteor, driven locally offline and by the host online.</summary>
public sealed class MeteorStrike : MonoBehaviour
{
    public Vector3 spawnPosition = new Vector3(600, 525, 1800);
    public Vector3 targetPosition = new Vector3(2475, 102, 775);
    [Min(0)] public float targetSpread = 30;
    [Min(1)] public float speed = 650;
    [Min(0)] public float burialDepth = 3;
    [Min(0)] public float outsideDelay = 4;
    public GameObject meteorite;
    const string State = "RedSand.Meteor.State", Sync = "RedSand.Meteor.Sync";
    public static bool SupportsScene(string scene) => string.Equals(scene, "Night 3", System.StringComparison.OrdinalIgnoreCase);
    internal static bool IsFlyingIn(UnityEngine.SceneManagement.Scene scene)
    {
        foreach (var meteor in FindObjectsByType<MeteorStrike>(FindObjectsSortMode.None))
            if (meteor.gameObject.scene == scene && meteor.flying) return true;
        return false;
    }
    NetworkManager manager;
    CustomMessagingManager messages;
    AudioSource audioSource;
    AudioSource flightAudio;
    AudioClip impactClip, flightClip;
    // All seven rocks use identical deterministic waveforms. Cache one pair
    // for the session, keeping independent AudioSources for 3D positioning.
    static AudioClip sharedImpact, sharedFlight;
    internal static void PrepareAudio()
    {
        if (!sharedImpact) sharedImpact = CreateImpactClip();
        if (!sharedFlight) sharedFlight = CreateFlightClip();
    }
    PlayerController localViewer;
    MeteorStrikeEffects effects;
    Vector3 start, finish, impact;
    double began;
    float duration;
    int sequence;
    bool flying, hasState;
    bool impacted;
    bool lookOfferMade;
    public bool IsAirborne => hasState && flying && !impacted;
    Vector3 buriedFinish;
    float burialSeconds;
    Renderer[] flightMeshes;
    bool[] meshVisibility;
    Collider[] flightColliders;
    bool[] colliderEnabled;
    double nextStrike;
    bool awaitingSync;
    float nextSyncRequest;
    string stateMessage, syncMessage;
    PlayerController outsidePlayer;
    double outsideSince = -1;
    readonly System.Collections.Generic.HashSet<PlayerController> returningPlayers = new System.Collections.Generic.HashSet<PlayerController>();
    bool drillObjectiveIssued;
    private bool showerStrike;
    double Now => showerStrike && NightTimeManager.Instance != null ? NightTimeManager.Instance.WeatherTime :
        manager != null && manager.IsListening ? manager.ServerTime.Time : Time.unscaledTimeAsDouble;

    internal static MeteorStrike CreateShowerStrike(GameObject prefab, Transform parent,
        Vector3 contact, double landsAt, int seed)
    {
        var rock = Instantiate(prefab, parent);
        rock.name = "Meteor shower strike";
        rock.SetActive(false);
        rock.transform.localScale *= .34f;
        var strike = rock.AddComponent<MeteorStrike>();
        strike.showerStrike = true;
        strike.sequence = seed;
        rock.SetActive(true);
        Vector3 from = contact + new Vector3(105, 160, -72);
        var bounds = strike.MeteorBounds();
        Vector3 finish = contact + Vector3.up * Mathf.Max(1f, bounds.extents.y * .55f);
        strike.ApplyFlightState(from, finish, contact, landsAt - 4.5, 4.5f, null, 0);
        return strike;
    }

    void Awake()
    {
        var shape = GetComponent<MeteorRockShape>();
        if (shape == null) shape = gameObject.AddComponent<MeteorRockShape>();
        shape.Initialize();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = .7f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = 30;
        audioSource.maxDistance = 3000;
        audioSource.volume = 1;
        if (Application.isPlaying)
        {
            PrepareAudio();
            impactClip = sharedImpact;
            flightClip = sharedFlight;
        }
        else
        {
            impactClip = CreateImpactClip();
            flightClip = CreateFlightClip();
        }
        flightAudio = gameObject.AddComponent<AudioSource>();
        flightAudio.playOnAwake = false;
        flightAudio.loop = true;
        flightAudio.clip = flightClip;
        flightAudio.volume = .2f;
        flightAudio.spatialBlend = .7f;
        flightAudio.rolloffMode = AudioRolloffMode.Linear;
        flightAudio.minDistance = 50;
        flightAudio.maxDistance = 3000;
        effects = gameObject.AddComponent<MeteorStrikeEffects>();
        var size = MeteorBounds().extents;
        effects.Initialize(Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
        flightMeshes = System.Array.FindAll(GetComponentsInChildren<Renderer>(), mesh => !(mesh is ParticleSystemRenderer));
        meshVisibility = System.Array.ConvertAll(flightMeshes, mesh => mesh.enabled);
        flightColliders = GetComponentsInChildren<Collider>();
        colliderEnabled = System.Array.ConvertAll(flightColliders, collider => collider.enabled);
        FindMeteorite();
        if (meteorite != null) meteorite.SetActive(false);
        SetFlightVisible(false);
        foreach (var collider in flightColliders) if (collider != null) collider.enabled = false;
    }

    void Update()
    {
        if (showerStrike) { TickFlight(); return; }
        Bind();
        if (awaitingSync && messages != null && Time.unscaledTime >= nextSyncRequest) RequestState();
        TickNightEvent();
        TickFlight();
        TickDrillObjective();
    }

    void TickNightEvent()
    {
        var online = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (!SupportsScene(gameObject.scene.name) || hasState || NightTimeManager.Instance?.WeatherReserved == true ||
            (online && (manager == null || !manager.IsServer))) return;
        var power = PowerSystem.Instance;
        if (NightTransition.BlocksGameplay || power == null || power.gameObject.scene != gameObject.scene || !power.OpeningOutageApplied)
        {
            outsidePlayer = null; outsideSince = -1; return;
        }
        var candidate = FindOutsidePlayer(online);
        if (candidate == null) { outsidePlayer = null; outsideSince = -1; return; }
        if (outsidePlayer != candidate) { outsidePlayer = candidate; outsideSince = Time.timeAsDouble; }
        if (Time.timeAsDouble - outsideSince >= outsideDelay) Launch(candidate);
    }

    PlayerController FindOutsidePlayer(bool online)
    {
        PlayerController first = null;
        if (online)
        {
            foreach (var client in manager.ConnectedClientsList)
            {
                var player = client.PlayerObject != null ? client.PlayerObject.GetComponent<PlayerController>() : null;
                if (!IsOutside(player)) continue;
                if (player == outsidePlayer) return player;
                if (first == null) first = player;
            }
        }
        else foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (!IsOutside(player)) continue;
            if (player == outsidePlayer) return player;
            if (first == null) first = player;
        }
        return first;
    }

    bool IsOutside(PlayerController player)
    {
        if (!CanTrigger(player) || !player.PresentationReady) return false;
        var oxygen = player.GetComponent<OxygenSystem>();
        return oxygen != null && !oxygen.IsInsideBunkerZone();
    }

    bool CanTrigger(PlayerController player)
    {
        if (player == null || player.gameObject.scene != gameObject.scene) return false;
        var oxygen = player.GetComponent<OxygenSystem>();
        return oxygen == null || !oxygen.IsDead();
    }

    void Launch(PlayerController player)
    {
        if (manager != null && manager.IsListening && !manager.IsServer) return;
        if (!SupportsScene(gameObject.scene.name) || hasState || flying || Now < nextStrike || !IsOutside(player) || NightTransition.BlocksGameplay) return;
        var bounds = MeteorBounds();
        var offset = bounds.center - transform.position;
        var sky = spawnPosition + offset;
        var spread = Random.insideUnitCircle * targetSpread;
        var aim = targetPosition + new Vector3(spread.x, 0, spread.y) + offset;
        if (NightTimeManager.Instance is { Story:true } clock)
        {
            aim=clock.Record.site;
            sky=aim + new Vector3(-230,570,125);
        }
        // The coordinates define a direction, not a forced landing point. Continue
        // beyond the aim point until the swept meteor actually reaches the ground.
        var beyond = aim + (aim - sky).normalized * 2000;
        if (!TryContact(sky, beyond, bounds.extents, out var center, out var hit))
        {
            Debug.LogWarning("[Meteor] No ground found along the configured flight path.");
            return;
        }
        sequence++;
        returningPlayers.Add(player);
        ApplyFlight(sky - offset, center - offset,
            hit, Now + .15, Vector3.Distance(sky, center) / Mathf.Max(1, speed));
        if (messages != null && manager.IsServer)
            foreach (var id in manager.ConnectedClientsIds) if (id != manager.LocalClientId) SendState(id);
    }

    Bounds MeteorBounds()
    {
        var bounds = new Bounds(transform.position, Vector3.zero);
        bool first = true;
        foreach (var mesh in GetComponentsInChildren<Renderer>())
        {
            if (mesh is ParticleSystemRenderer) continue;
            if (first) { bounds = mesh.bounds; first = false; } else bounds.Encapsulate(mesh.bounds);
        }
        return bounds;
    }

    void TickDrillObjective()
    {
        bool online = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (!SupportsScene(gameObject.scene.name) || drillObjectiveIssued || !hasState || !impacted || flying ||
            (online && (manager == null || !manager.IsServer)) || NightTransition.BlocksGameplay) return;
        if (online)
        {
            foreach (var client in manager.ConnectedClientsList)
                if (client.PlayerObject != null && CheckReturned(client.PlayerObject.GetComponent<PlayerController>())) break;
        }
        else foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None)) if (CheckReturned(player)) break;
    }
    bool CheckReturned(PlayerController player)
    {
        if (!CanTrigger(player) || !player.PresentationReady) return false;
        var oxygen = player.GetComponent<OxygenSystem>();
        if (oxygen == null) return false;
        if (!oxygen.IsInsideBunkerZone()) { returningPlayers.Add(player); return false; }
        if (!returningPlayers.Contains(player) || meteorite == null) return false;
        float radius = 1;
        foreach (var mesh in meteorite.GetComponentsInChildren<MeshRenderer>()) radius = Mathf.Max(radius, mesh.bounds.extents.x, mesh.bounds.extents.z);
        foreach (var drill in FindObjectsByType<DrillSystem>(FindObjectsSortMode.None))
            if (drill.gameObject.scene == gameObject.scene && drill.RequireMeteoriteDrilling(impact, radius)) drillObjectiveIssued = true;
        return drillObjectiveIssued;
    }

    bool TryContact(Vector3 sky, Vector3 bottom, Vector3 extents, out Vector3 center, out Vector3 ground)
    {
        var delta = bottom - sky;
        float radius = Mathf.Max(.1f, Mathf.Max(extents.x, Mathf.Max(extents.y, extents.z)));
        var hits = Physics.SphereCastAll(sky, radius, delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        center = ground = Vector3.zero;
        foreach (var hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<PlayerController>() != null) continue;
            if (meteorite != null && hit.collider.transform.IsChildOf(meteorite.transform)) continue;
            if (hit.collider.gameObject.scene != gameObject.scene || hit.distance >= nearest || hit.normal.y < .25f) continue;
            nearest = hit.distance;
            center = sky + delta.normalized * Mathf.Max(0, hit.distance - .05f);
            ground = hit.point;
        }
        return !float.IsPositiveInfinity(nearest);
    }

    void ApplyFlight(Vector3 from, Vector3 to, Vector3 contact, double at, float seconds)
    {
        ApplyFlightState(from, to, contact, at, seconds, null, 0);
    }

    void ApplyFlightState(Vector3 from, Vector3 to, Vector3 contact, double at, float seconds, Vector3? hostBuriedFinish, float hostBurialSeconds)
    {
        start = from; finish = to; impact = contact; began = at; duration = Mathf.Max(.05f, seconds);
        hasState = flying = true;
        impacted = false;
        lookOfferMade = false;
        var bounds = MeteorBounds();
        var direction = (finish - start).normalized;
        // Follow the entry direction until the entire sphere is below the surface,
        // with a few metres of clearance; a shallow approach needs a longer run-out.
        float depth = bounds.max.y - transform.position.y + finish.y - contact.y + burialDepth;
        float travel = Mathf.Max(1, depth / Mathf.Max(.05f, -direction.y));
        buriedFinish = finish + direction * travel;
        burialSeconds = travel / Mathf.Max(1, Vector3.Distance(from, to) / duration);
        if (hostBuriedFinish.HasValue) { buriedFinish = hostBuriedFinish.Value; burialSeconds = Mathf.Max(.01f, hostBurialSeconds); }
        nextStrike = began + duration + burialSeconds + 2;
        audioSource.Stop();
        flightAudio.Stop();
        effects.ResetTrail();
        effects.SetStrikeSeed((uint)sequence);
        FindMeteorite();
        if (meteorite != null) meteorite.SetActive(false);
        SetFlightVisible(true);
        for (int i = 0; i < flightColliders.Length; i++) if (flightColliders[i] != null) flightColliders[i].enabled = colliderEnabled[i];
        // All peers move the same authored object. Disable physics while driving it.
        foreach (var body in GetComponentsInChildren<Rigidbody>()) { body.isKinematic = true; body.useGravity = false; }
        TickFlight();
    }

    void TickFlight()
    {
        if (!flying) return;
        float elapsed = (float)(Now - began);
        transform.position = Vector3.Lerp(start, finish, Mathf.Clamp01(elapsed / duration));
        if (elapsed < duration)
        {
            if (elapsed >= 0 && !flightAudio.isPlaying) flightAudio.Play();
            if (elapsed >= 0)
            {
                effects.BeginFlight(finish - start);
                OfferMeteorLook();
            }
            return;
        }
        if (!impacted)
        {
            impacted = true;
            flightAudio.Stop();
            audioSource.Stop();
            foreach (var collider in flightColliders) if (collider != null) collider.enabled = false;
            // Late joiners see the landed rock without replaying an old explosion.
            if (elapsed - duration < .5f)
            {
                audioSource.PlayOneShot(impactClip);
                effects.Impact(impact, showerStrike);
            }
            else effects.StopTrail();
            ShowMeteorite(Mathf.Max(0, elapsed - duration));
        }
        transform.position = Vector3.Lerp(finish, buriedFinish, Mathf.Clamp01((elapsed - duration) / Mathf.Max(.01f, burialSeconds)));
        if (elapsed < duration + burialSeconds) return;
        flying = false;
        SetFlightVisible(false);
    }

    void OfferMeteorLook()
    {
        if (lookOfferMade || !IsAirborne) return;
        if (!localViewer)
            localViewer = NightTimeManager.Instance ? NightTimeManager.Instance.CurrentPlayer : FindFirstObjectByType<PlayerController>();
        if (IsOutside(localViewer) && localViewer.BeginMeteorLook(this)) lookOfferMade = true;
    }

    void SetFlightVisible(bool visible)
    {
        for (int i = 0; i < flightMeshes.Length; i++) if (flightMeshes[i] != null) flightMeshes[i].enabled = visible && meshVisibility[i];
    }

    void FindMeteorite()
    {
        if (meteorite != null) return;
        if (showerStrike)
        {
            var remnant = Resources.Load<GameObject>("Meteorite");
            if (remnant == null) return;
            meteorite = Instantiate(remnant, transform.parent);
            meteorite.name = "Shower fragment";
            var fragment = Resources.Load<Mesh>("MeteoriteFragment");
            if (fragment && meteorite.TryGetComponent<MeshFilter>(out var filter)) filter.sharedMesh = fragment;
            if (meteorite.TryGetComponent<MeshRenderer>(out var renderer))
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meteorite.transform.localScale *= .38f;
            meteorite.SetActive(false);
            return;
        }
        foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var candidate in root.GetComponentsInChildren<Transform>(true))
                if (string.Equals(candidate.name, "Meteorite", System.StringComparison.OrdinalIgnoreCase))
                { meteorite = candidate.gameObject; return; }
        // Prefer the authored scene object; other nights use the same model.
        var prefab = Resources.Load<GameObject>("Meteorite");
        if (prefab == null) return;
        meteorite = Instantiate(prefab); meteorite.name = "Meteorite";
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(meteorite, gameObject.scene);
    }

    void ShowMeteorite(float landedAge)
    {
        FindMeteorite();
        if (meteorite == null)
        {
            Debug.LogWarning("[Meteor] Add a scene object named Meteorite to show the landed rock.");
            return;
        }
        meteorite.SetActive(true);
        foreach (var body in meteorite.GetComponentsInChildren<Rigidbody>()) { body.isKinematic = true; body.useGravity = false; }
        bool first = true;
        var bounds = new Bounds(meteorite.transform.position, Vector3.zero);
        foreach (var mesh in meteorite.GetComponentsInChildren<Renderer>())
        {
            if (mesh is ParticleSystemRenderer) continue;
            if (first) { bounds = mesh.bounds; first = false; } else bounds.Encapsulate(mesh.bounds);
        }
        // Imported models can have an offset pivot. Seat the visible mesh on the
        // surface, slightly embedded, without replacing its authored rotation/scale.
        var basePoint = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * .1f, bounds.center.z);
        var movement = impact - basePoint;
        meteorite.transform.position += movement;
        bounds.center += movement;
        if (meteorite.TryGetComponent<MeshFilter>(out var surface))
        {
            // Both models share a pivot. Reuse the fragment mesh for static collision.
            if (!meteorite.TryGetComponent<MeshCollider>(out var rock))
                rock = meteorite.AddComponent<MeshCollider>();
            rock.sharedMesh = Resources.Load<Mesh>("MeteoriteFragment") ?? surface.sharedMesh;
            rock.isTrigger = false;
            rock.enabled = true;
        }
        effects.LeaveRemnant(bounds, showerStrike);
        if (landedAge > .5f) effects.WarmRemnant(landedAge);
    }

    void Bind()
    {
        var current = NetworkManager.Singleton;
        if (current == null || !current.IsListening || current.CustomMessagingManager == null) { Unbind(); return; }
        if (messages == current.CustomMessagingManager) return;
        Unbind(); manager = current; messages = current.CustomMessagingManager;
        // Scene-specific handlers cannot be removed by an outgoing night's meteor.
        stateMessage = State + "." + gameObject.scene.name;
        syncMessage = Sync + "." + gameObject.scene.name;
        sequence = 0; hasState = false;
        messages.RegisterNamedMessageHandler(stateMessage, OnState);
        messages.RegisterNamedMessageHandler(syncMessage, OnSync);
        awaitingSync = !manager.IsServer;
        if (awaitingSync) RequestState();
    }

    void RequestState()
    {
        nextSyncRequest = Time.unscaledTime + 1;
        using (var writer = new FastBufferWriter(256, Allocator.Temp))
        {
            writer.WriteValueSafe(gameObject.scene.name);
            messages.SendNamedMessage(syncMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }
    }

    void OnSync(ulong sender, FastBufferReader reader)
    {
        if (!manager.IsServer || !manager.ConnectedClients.ContainsKey(sender)) return;
        reader.ReadValueSafe(out string scene);
        if (scene == gameObject.scene.name) SendState(sender);
    }
    void SendState(ulong client)
    {
        using (var writer = new FastBufferWriter(512, Allocator.Temp))
        {
            writer.WriteValueSafe(gameObject.scene.name); writer.WriteValueSafe(hasState);
            if (hasState)
            {
                writer.WriteValueSafe(sequence);
                writer.WriteValueSafe(start); writer.WriteValueSafe(finish); writer.WriteValueSafe(impact);
                writer.WriteValueSafe(began); writer.WriteValueSafe(duration);
                writer.WriteValueSafe(buriedFinish); writer.WriteValueSafe(burialSeconds);
            }
            messages.SendNamedMessage(stateMessage, client, writer, NetworkDelivery.ReliableSequenced);
        }
    }
    void OnState(ulong sender, FastBufferReader reader)
    {
        if (manager.IsServer || sender != NetworkManager.ServerClientId) return;
        reader.ReadValueSafe(out string scene); reader.ReadValueSafe(out bool exists);
        if (scene != gameObject.scene.name) return;
        awaitingSync = false;
        if (!exists) return;
        reader.ReadValueSafe(out int id);
        reader.ReadValueSafe(out Vector3 from); reader.ReadValueSafe(out Vector3 to); reader.ReadValueSafe(out Vector3 contact);
        reader.ReadValueSafe(out double at); reader.ReadValueSafe(out float seconds);
        reader.ReadValueSafe(out Vector3 buried); reader.ReadValueSafe(out float burialTime);
        if (id <= sequence) return;
        sequence = id; ApplyFlightState(from, to, contact, at, seconds, buried, burialTime);
    }
    void Unbind()
    {
        if (messages != null)
        {
            messages.UnregisterNamedMessageHandler(stateMessage); messages.UnregisterNamedMessageHandler(syncMessage);
        }
        messages = null; manager = null; awaitingSync = false;
    }
    void OnDestroy()
    {
        if (showerStrike && meteorite != null) Destroy(meteorite);
        Unbind();
        if (impactClip && impactClip != sharedImpact) DestroyImmediate(impactClip);
        if (flightClip && flightClip != sharedFlight) DestroyImmediate(flightClip);
    }

    static AudioClip CreateFlightClip()
    {
        const int rate = 22050;
        var samples = new float[rate];
        // Integer frequencies make a seamless one-second loop, with a low rumble
        // beneath a soft rushing-air texture rather than a passing one-shot sound.
        var random = new System.Random(90210);
        for (int band = 0; band < 28; band++)
        {
            int frequency = band < 6 ? 30 + band * 13 : 150 + (band - 6) * 61;
            float amplitude = band < 6 ? .065f : .012f;
            float phase = (float)random.NextDouble() * Mathf.PI * 2;
            for (int i = 0; i < rate; i++)
                samples[i] += Mathf.Sin(2 * Mathf.PI * frequency * i / rate + phase) * amplitude;
        }
        var clip = AudioClip.Create("Meteor continuous air rumble", rate, 1, rate, false);
        clip.SetData(samples, 0); return clip;
    }

    internal static AudioClip CreateImpactClip()
    {
        const int rate = 22050;
        var samples = new float[rate * 2];
        var random = new System.Random(1701);
        float rumble = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float noise = (float)random.NextDouble() * 2 - 1;
            rumble = Mathf.Lerp(rumble, noise, .12f);
            float bass = Mathf.Sin(2 * Mathf.PI * (56 * t - 9 * t * t));
            float attack = Mathf.Min(1, t * 300);
            float fade = Mathf.Clamp01((2 - t) * 4);
            samples[i] = Mathf.Clamp((bass * .65f + rumble * 1.3f) * Mathf.Exp(-t * 2.5f)
                + noise * .4f * Mathf.Exp(-t * 22), -1, 1) * attack * fade;
        }
        var clip = AudioClip.Create("Meteor ground impact", samples.Length, 1, rate, false);
        clip.SetData(samples, 0); return clip;
    }
}
