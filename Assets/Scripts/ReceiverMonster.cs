using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class ReceiverMonster : MonoBehaviour
{
    private enum Phase : byte { Absent, Idle, Listening, Approaching, Guarding, Disabled }

    private const float BroadcastThreshold = 3f;
    private const float BroadcastTimeout = 0.85f;
    private const float GuardDuration = 18f;
    private const float ApproachTimeout = 30f;
    private const float SightRadius = 10f;
    private const float StrikeRadius = 1.5f;

    private readonly TerrainRockRoute route = new TerrainRockRoute();
    private NightTimeManager clock;
    private Transform radio;
    private GameObject body;
    private CharacterController motor;
    private Transform dish;
    private Material shell;
    private Material reflector;
    private AudioSource cueSource;
    private AudioClip cue;
    private Phase phase;
    private Phase presentedPhase;
    private bool rolled;
    private bool spawnedThisNight;
    private Vector3 entrance;
    private Vector3 home;
    private Vector3 guardPoint;
    private float phaseDeadline;
    private float nextPlacementAttempt;
    private float nextSnapshot;
    private float fallSpeed;
    private PlayerController broadcaster;
    private float broadcastStarted;
    private float broadcastExpires;
    internal Transform VisibleBody => body != null && body.activeInHierarchy ? body.transform : null;

    private bool Online => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    private bool HasAuthority => !Online || (clock.IsSpawned && clock.IsServer);

    internal static float SpawnChance(int night)
    {
        if (night <= 1) return 0f;
        if (night == 2) return 0.10f;
        if (night == 3) return 0.25f;
        if (night == 4) return 0.45f;
        return 0.50f;
    }

    private void Awake()
    {
        clock = GetComponent<NightTimeManager>();
    }

    private void Update()
    {
        if (Online && !clock.IsSpawned) return;

        if (HasAuthority)
        {
            if (!rolled)
            {
                rolled = true;
                spawnedThisNight = Random.value < CustomNight.ReceiverChance(SpawnChance(RadarWearRules.NightNumber(gameObject.scene.name)));
            }
            if (!spawnedThisNight) return;
            if (clock.NightEnded)
            {
                broadcaster = null;
                return;
            }
            if (body == null)
            {
                if (Time.unscaledTime < nextPlacementAttempt) return;
                nextPlacementAttempt = Time.unscaledTime + 1f;
                if (!TrySetUpAuthority()) return;
            }
            if (!NightTransition.BlocksGameplay) Simulate();
            Publish();
        }
        else
        {
            phase = (Phase)clock.ReceiverPhase.Value;
            if (phase == Phase.Absent) return;
            if (body == null)
                CreateBody(clock.ReceiverPosition.Value, false);
            body.transform.position = phase == Phase.Disabled || presentedPhase == Phase.Disabled
                ? clock.ReceiverPosition.Value
                : Vector3.Lerp(body.transform.position, clock.ReceiverPosition.Value, 1f - Mathf.Exp(-18f * Time.deltaTime));
            body.transform.rotation = Quaternion.Lerp(body.transform.rotation,
                Quaternion.Euler(0f, clock.ReceiverYaw.Value, 0f), 1f - Mathf.Exp(-18f * Time.deltaTime));
        }

        Present();
    }

    private bool TrySetUpAuthority()
    {
        foreach (var teleporter in FindObjectsByType<TeleportOnTouch>(FindObjectsSortMode.None))
        {
            if (teleporter.gameObject.scene != gameObject.scene || !teleporter.enableFlashlightOnTeleport ||
                teleporter.teleportDestination == null) continue;

            entrance = teleporter.teleportDestination.position;
            float startAngle = Random.Range(0f, 360f);
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector3 outward = Quaternion.Euler(0f, startAngle + attempt * 30f, 0f) * Vector3.forward;
                if (!TryGround(entrance + outward * 48f, out home) ||
                    !TryGround(entrance + outward * 6f, out guardPoint) ||
                    Physics.CheckCapsule(home + Vector3.up * 0.65f, home + Vector3.up * 1.75f,
                        0.55f, ~0, QueryTriggerInteraction.Ignore)) continue;

                CreateBody(home, true);
                phase = Phase.Idle;
                return true;
            }
        }
        return false;
    }

    private bool TryGround(Vector3 point, out Vector3 grounded)
    {
        foreach (var terrain in Terrain.activeTerrains)
        {
            if (terrain.gameObject.scene != gameObject.scene) continue;
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            if (point.x < origin.x || point.x > origin.x + size.x ||
                point.z < origin.z || point.z > origin.z + size.z) continue;

            point.y = terrain.SampleHeight(point) + origin.y + 0.06f;
            grounded = point;
            return true;
        }
        grounded = default;
        return false;
    }

    internal void ReportBroadcast(PlayerController player, bool held)
    {
        if (!HasAuthority || body == null || phase == Phase.Disabled || clock.NightEnded ||
            NightTransition.BlocksGameplay) return;
        if (!held)
        {
            if (player == broadcaster || !Online) broadcaster = null;
            return;
        }
        if (!CanUseRadio(player)) return;

        float now = Time.unscaledTime;
        if (broadcaster != null && broadcaster != player && now < broadcastExpires && CanUseRadio(broadcaster))
            return;
        if (broadcaster != player || now >= broadcastExpires)
            broadcastStarted = now;
        broadcaster = player;
        broadcastExpires = now + BroadcastTimeout;
    }

    private bool CanUseRadio(PlayerController player)
    {
        if (!Living(player) || !player.GetComponent<OxygenSystem>().IsInsideBunkerZone()) return false;
        if (radio == null)
        {
            var console = GameObject.Find("Radio");
            if (console == null || console.scene != gameObject.scene) return false;
            radio = console.transform;
        }

        float range = radio.TryGetComponent<RadioBroadcastStation>(out var station)
            ? station.interactionDistance
            : RadioBroadcastStation.DefaultInteractionDistance;
        return Vector3.Distance(player.transform.position + Vector3.up, radio.position) <= range + 0.75f;
    }

    private bool Living(PlayerController player)
    {
        if (player == null || !player.isActiveAndEnabled ||
            (Online && !player.IsSpawned)) return false;
        var oxygen = player.GetComponent<OxygenSystem>();
        return oxygen != null && !oxygen.IsDead();
    }

    private void Simulate()
    {
        float now = Time.time;
        if (phase == Phase.Disabled)
        {
            if (now < phaseDeadline) return;
            motor.enabled = false;
            body.transform.position = home;
            body.SetActive(true);
            motor.enabled = true;
            fallSpeed = 0f;
            phase = Phase.Idle;
        }

        if (broadcaster != null && (Time.unscaledTime >= broadcastExpires || !CanUseRadio(broadcaster)))
            broadcaster = null;

        if (phase == Phase.Idle || phase == Phase.Listening)
        {
            phase = broadcaster != null ? Phase.Listening : Phase.Idle;
            if (phase == Phase.Listening && Time.unscaledTime - broadcastStarted >= BroadcastThreshold)
            {
                phase = Phase.Approaching;
                phaseDeadline = now + ApproachTimeout;
            }
        }

        if (phase == Phase.Approaching && (FlatDistance(guardPoint) < 1.5f || now >= phaseDeadline))
        {
            phase = Phase.Guarding;
            phaseDeadline = now + GuardDuration;
        }
        if (phase == Phase.Guarding && now >= phaseDeadline)
        {
            phase = Phase.Idle;
            broadcastStarted = float.PositiveInfinity;
        }

        if (phase == Phase.Guarding && now >= phaseDeadline - GuardDuration + 0.75f)
        {
            var target = FindTarget();
            if (target != null)
            {
                if (Vector3.Distance(body.transform.position, target.transform.position) <= StrikeRadius)
                {
                    Kill(target);
                    phase = Phase.Idle;
                    broadcastStarted = float.PositiveInfinity;
                }
                else
                {
                    Move(target.transform.position, 4.5f);
                    return;
                }
            }
        }

        switch (phase)
        {
            case Phase.Listening:
                Turn(entrance - body.transform.position);
                Move(body.transform.position, 0f);
                break;
            case Phase.Approaching:
            case Phase.Guarding:
                Move(guardPoint, 4.5f);
                break;
            default:
                Move(home, 2.5f);
                break;
        }
    }

    private PlayerController FindTarget()
    {
        PlayerController closest = null;
        float distance = SightRadius;
        foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (!Living(player) || player.GetComponent<OxygenSystem>().IsInBunker() ||
                Vector3.Distance(entrance, player.transform.position) > 18f) continue;
            float range = Vector3.Distance(body.transform.position, player.transform.position);
            if (range >= distance) continue;
            Vector3 from = body.transform.position + Vector3.up * 1.5f;
            Vector3 to = player.transform.position + Vector3.up;
            if (Physics.Linecast(from, to, out var hit, ~0, QueryTriggerInteraction.Ignore) &&
                !hit.transform.IsChildOf(player.transform)) continue;
            closest = player;
            distance = range;
        }
        return closest;
    }

    internal void ShowScare()
    {
        if (body != null) LocalJumpscarePresentation.Show(null, null, 1.6f, model: body.transform);
    }

    private void Kill(PlayerController player)
    {
        if (!Online)
        {
            player.GetComponent<OxygenSystem>().MarkDeadFromMonster();
            ShowScare();
            return;
        }
        var life = player.GetComponent<NetworkOxygenState>();
        if (life == null || !life.IsSpawned) return;
        life.UseBlackDeathIntro.Value = false;
        life.IsDead.Value = true;
        clock.ReceiverKillClientRpc(new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { player.OwnerClientId } }
        });
    }

    private float FlatDistance(Vector3 point) =>
        Vector3.ProjectOnPlane(point - body.transform.position, Vector3.up).magnitude;

    private void Turn(Vector3 direction)
    {
        direction = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (direction.sqrMagnitude < 0.001f) return;
        body.transform.rotation = Quaternion.RotateTowards(body.transform.rotation,
            Quaternion.LookRotation(direction), 360f * Time.deltaTime);
    }

    private void Move(Vector3 goal, float speed)
    {
        Vector3 offset = Vector3.ProjectOnPlane(goal - body.transform.position, Vector3.up);
        Vector3 step = Vector3.zero;
        if (offset.sqrMagnitude > 0.25f)
        {
            var navigation = TerrainRockNavigation.ForScene(gameObject.scene);
            Vector3 direction = navigation != null && navigation.Ready
                ? route.Direction(motor, goal, offset.normalized)
                : offset.normalized;
            step = direction * Mathf.Min(speed * Time.deltaTime, offset.magnitude);
            Turn(direction);
        }
        fallSpeed = motor.isGrounded ? -2f : Mathf.Max(-30f, fallSpeed - 25f * Time.deltaTime);
        motor.Move(step + Vector3.up * (fallSpeed * Time.deltaTime));
    }

    internal bool TryNeutralize(Vector3 origin, float radius, float duration)
    {
        if (!HasAuthority || body == null || phase == Phase.Disabled ||
            Vector3.Distance(origin, body.transform.position) > radius) return false;
        phase = Phase.Disabled;
        phaseDeadline = Time.time + duration;
        broadcaster = null;
        motor.enabled = false;
        Publish();
        Present();
        return true;
    }

    private void Publish()
    {
        if (!Online || (clock.ReceiverPhase.Value == (byte)phase && Time.time < nextSnapshot)) return;
        clock.ReceiverPosition.Value = body.transform.position;
        clock.ReceiverYaw.Value = body.transform.eulerAngles.y;
        clock.ReceiverPhase.Value = (byte)phase;
        nextSnapshot = Time.time + 0.1f;
    }

    private void CreateBody(Vector3 position, bool authoritative)
    {
        body = new GameObject("The Receiver");
        body.tag = "Enemy";
        SceneManager.MoveGameObjectToScene(body, gameObject.scene);
        body.transform.position = position;
        if (authoritative)
        {
            motor = body.AddComponent<CharacterController>();
            motor.height = 2.3f;
            motor.radius = 0.55f;
            motor.center = Vector3.up * 1.15f;
        }

        shell = new Material(Shader.Find("Standard")) { color = new Color(0.19f, 0.13f, 0.11f) };
        reflector = new Material(shell) { color = new Color(0.57f, 0.32f, 0.20f) };
        AddPart(PrimitiveType.Capsule, body.transform, new Vector3(0f, 1.25f, 0f), new Vector3(0.65f, 0.72f, 0.48f), shell);
        for (int side = -1; side <= 1; side += 2)
        {
            AddPart(PrimitiveType.Capsule, body.transform, new Vector3(side * 0.27f, 0.52f, 0f), new Vector3(0.2f, 0.54f, 0.27f), shell);
            var arm = AddPart(PrimitiveType.Capsule, body.transform, new Vector3(side * 0.46f, 1.1f, 0.05f), new Vector3(0.18f, 0.62f, 0.18f), shell);
            arm.localRotation = Quaternion.Euler(0f, 0f, side * 17f);
        }
        dish = new GameObject("Dish pivot").transform;
        dish.SetParent(body.transform, false);
        dish.localPosition = new Vector3(0f, 2.13f, 0.12f);
        AddPart(PrimitiveType.Sphere, dish, Vector3.zero, new Vector3(1.18f, 0.95f, 0.28f), shell);
        AddPart(PrimitiveType.Sphere, dish, new Vector3(0f, 0f, 0.12f), new Vector3(1.05f, 0.83f, 0.08f), reflector);
        AddPart(PrimitiveType.Sphere, dish, new Vector3(0f, 0f, 0.27f), Vector3.one * 0.18f, shell);

        cueSource = body.AddComponent<AudioSource>();
        cueSource.spatialBlend = 1f;
        cueSource.maxDistance = 45f;
        const int rate = 22050;
        var samples = new float[rate / 2];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            samples[i] = Mathf.Sin(2f * Mathf.PI * (360f * t - 220f * t * t)) *
                Mathf.Sin(Mathf.PI * i / samples.Length) * 0.24f;
        }
        cue = AudioClip.Create("Receiver tuning call", samples.Length, 1, rate, false);
        cue.SetData(samples, 0);
    }

    private static Transform AddPart(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        var collider = part.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
        return part.transform;
    }

    private void Present()
    {
        if (body == null) return;
        body.SetActive(phase != Phase.Disabled);
        dish.localRotation = Quaternion.Euler(phase == Phase.Listening ? -18f : 0f,
            phase == Phase.Idle ? Mathf.Sin(Time.time * 1.4f) * 25f : 0f, 0f);
        if (phase != presentedPhase && !NightTransition.BlocksGameplay &&
            !PlayerDeathSpectator.SuppressLocalMonsterFootsteps &&
            (phase == Phase.Listening || phase == Phase.Approaching || phase == Phase.Guarding))
            cueSource.PlayOneShot(cue);
        presentedPhase = phase;
    }

    private void OnDisable()
    {
        if (body != null) body.SetActive(false);
    }

    private void OnDestroy()
    {
        if (body != null) Destroy(body);
        if (shell != null) Destroy(shell);
        if (reflector != null) Destroy(reflector);
        if (cue != null) Destroy(cue);
    }
}
