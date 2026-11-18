using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>One scene meteor, driven locally offline and by the host online.</summary>
public sealed class MeteorStrike : MonoBehaviour
{
    [Min(20)] public float spawnHeight = 320;
    [Min(1)] public float speed = 650;
    [Min(10)] public float landingDistance = 45;
    const string Request = "RedSand.Meteor.Request", State = "RedSand.Meteor.State", Sync = "RedSand.Meteor.Sync";
    NetworkManager manager;
    CustomMessagingManager messages;
    AudioSource audioSource;
    AudioClip impactClip;
    Vector3 start, finish, impact;
    double began;
    float duration;
    int sequence;
    bool flying, hasState;
    double nextStrike;
    double Now => manager != null && manager.IsListening ? manager.ServerTime.Time : Time.unscaledTimeAsDouble;

    void Awake()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = .7f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = 30;
        audioSource.maxDistance = 600;
        audioSource.volume = 1;
        impactClip = CreateImpactClip();
    }

    void Update()
    {
        Bind();
        if (Input.GetKeyDown(KeyCode.M) && !NightTransition.BlocksGameplay && !PlayerSettingsUI.IsGameMenuOpen)
        {
            var player = LocalPlayer();
            if (CanTrigger(player))
            {
                if (manager == null || !manager.IsListening || manager.IsServer) Launch(player);
                else using (var writer = new FastBufferWriter(256, Allocator.Temp))
                {
                    writer.WriteValueSafe(gameObject.scene.name);
                    messages.SendNamedMessage(Request, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                }
            }
        }
        TickFlight();
    }

    PlayerController LocalPlayer()
    {
        if (manager != null && manager.IsListening)
            return manager.LocalClient?.PlayerObject?.GetComponent<PlayerController>();
        return FindFirstObjectByType<PlayerController>();
    }

    bool CanTrigger(PlayerController player)
    {
        if (player == null || player.gameObject.scene != gameObject.scene) return false;
        var oxygen = player.GetComponent<OxygenSystem>();
        return oxygen == null || !oxygen.IsDead();
    }

    void Launch(PlayerController player)
    {
        if (flying || Now < nextStrike || !CanTrigger(player) || NightTransition.BlocksGameplay) return;
        var forward = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
        var aim = player.transform.position + forward * landingDistance;
        var sky = aim + Vector3.up * spawnHeight;
        var bounds = MeteorBounds();
        // A swept sphere catches the first solid surface even during a sub-second fall.
        if (!TryContact(sky, aim + Vector3.down * spawnHeight, bounds.extents, out var center, out var hit))
        {
            Debug.LogWarning("[Meteor] No ground found for this strike; move onto the terrain and try M again.");
            return;
        }
        sequence++;
        ApplyFlight(sky - (bounds.center - transform.position), center - (bounds.center - transform.position),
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
            if (!mesh.enabled) continue;
            if (first) { bounds = mesh.bounds; first = false; } else bounds.Encapsulate(mesh.bounds);
        }
        return bounds;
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
            if (hit.collider.gameObject.scene != gameObject.scene || hit.distance >= nearest || hit.normal.y < .25f) continue;
            nearest = hit.distance;
            center = sky + delta.normalized * Mathf.Max(0, hit.distance - .05f);
            ground = hit.point;
        }
        return !float.IsPositiveInfinity(nearest);
    }

    void ApplyFlight(Vector3 from, Vector3 to, Vector3 contact, double at, float seconds)
    {
        start = from; finish = to; impact = contact; began = at; duration = Mathf.Max(.05f, seconds);
        hasState = flying = true;
        nextStrike = began + duration + 2;
        audioSource.Stop();
        // All peers move the same authored object. Disable physics while driving it.
        foreach (var body in GetComponentsInChildren<Rigidbody>()) { body.isKinematic = true; body.useGravity = false; }
        TickFlight();
        var clip = GetComponent<MeteorGlow>()?.flybyClip;
        if (flying && Now < began + duration && clip != null) audioSource.PlayOneShot(clip, .75f);
    }

    void TickFlight()
    {
        if (!flying) return;
        float elapsed = (float)(Now - began);
        transform.position = Vector3.Lerp(start, finish, Mathf.Clamp01(elapsed / duration));
        if (elapsed < duration) return;
        flying = false;
        audioSource.Stop();
        // Late joiners receive the resting position without replaying an old explosion.
        if (elapsed - duration < .5f) audioSource.PlayOneShot(impactClip);
    }

    void Bind()
    {
        var current = NetworkManager.Singleton;
        if (current == null || !current.IsListening || current.CustomMessagingManager == null) { Unbind(); return; }
        if (messages == current.CustomMessagingManager) return;
        Unbind(); manager = current; messages = current.CustomMessagingManager;
        messages.RegisterNamedMessageHandler(Request, OnRequest);
        messages.RegisterNamedMessageHandler(State, OnState);
        messages.RegisterNamedMessageHandler(Sync, OnSync);
        if (!manager.IsServer) using (var writer = new FastBufferWriter(256, Allocator.Temp))
        {
            writer.WriteValueSafe(gameObject.scene.name);
            messages.SendNamedMessage(Sync, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }
    }

    void OnRequest(ulong sender, FastBufferReader reader)
    {
        if (!manager.IsServer) return;
        reader.ReadValueSafe(out string scene);
        if (scene == gameObject.scene.name && manager.ConnectedClients.TryGetValue(sender, out var client))
            Launch(client.PlayerObject != null ? client.PlayerObject.GetComponent<PlayerController>() : null);
    }
    void OnSync(ulong sender, FastBufferReader reader)
    {
        if (!manager.IsServer || !hasState || !manager.ConnectedClients.ContainsKey(sender)) return;
        reader.ReadValueSafe(out string scene);
        if (scene == gameObject.scene.name) SendState(sender);
    }
    void SendState(ulong client)
    {
        using (var writer = new FastBufferWriter(512, Allocator.Temp))
        {
            writer.WriteValueSafe(gameObject.scene.name); writer.WriteValueSafe(sequence);
            writer.WriteValueSafe(start); writer.WriteValueSafe(finish); writer.WriteValueSafe(impact);
            writer.WriteValueSafe(began); writer.WriteValueSafe(duration);
            messages.SendNamedMessage(State, client, writer, NetworkDelivery.ReliableSequenced);
        }
    }
    void OnState(ulong sender, FastBufferReader reader)
    {
        if (manager.IsServer || sender != NetworkManager.ServerClientId) return;
        reader.ReadValueSafe(out string scene); reader.ReadValueSafe(out int id);
        reader.ReadValueSafe(out Vector3 from); reader.ReadValueSafe(out Vector3 to); reader.ReadValueSafe(out Vector3 contact);
        reader.ReadValueSafe(out double at); reader.ReadValueSafe(out float seconds);
        if (scene != gameObject.scene.name || id <= sequence) return;
        sequence = id; ApplyFlight(from, to, contact, at, seconds);
    }
    void Unbind()
    {
        if (messages != null)
        {
            messages.UnregisterNamedMessageHandler(Request); messages.UnregisterNamedMessageHandler(State); messages.UnregisterNamedMessageHandler(Sync);
        }
        messages = null; manager = null;
    }
    void OnDestroy()
    {
        Unbind();
        if (impactClip != null) { if (Application.isPlaying) Destroy(impactClip); else DestroyImmediate(impactClip); }
    }

    static AudioClip CreateImpactClip()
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
