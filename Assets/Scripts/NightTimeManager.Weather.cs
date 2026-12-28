using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

internal enum NightWeather : byte { None, DustFront, StaticStorm, Crosswind, MeteorShower, Tornado }

internal struct WeatherSnapshot : INetworkSerializable, IEquatable<WeatherSnapshot>
{
    public NightWeather Kind;
    public Vector3 Start, End, StormFocus;
    public double StartsAt, EndsAt;
    public int Seed;
    public bool SampleTaken;
    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Kind);
        s.SerializeValue(ref Start);
        s.SerializeValue(ref End); s.SerializeValue(ref StormFocus);
        s.SerializeValue(ref StartsAt);
        s.SerializeValue(ref EndsAt);
        s.SerializeValue(ref Seed);
        s.SerializeValue(ref SampleTaken);
    }
    public bool Equals(WeatherSnapshot other) => Kind == other.Kind && Start.Equals(other.Start) &&
        End.Equals(other.End) && StormFocus.Equals(other.StormFocus) && StartsAt == other.StartsAt && EndsAt == other.EndsAt &&
        Seed == other.Seed && SampleTaken == other.SampleTaken;

    public Vector3 Center(double now) =>
        Vector3.Lerp(Start, End, Mathf.Clamp01((float)((now - StartsAt) / (EndsAt - StartsAt))));
}

internal struct ShowerImpact : INetworkSerializable, IEquatable<ShowerImpact>
{
    public Vector3 Point;
    public double LandsAt;
    public int Seed;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Point);
        serializer.SerializeValue(ref LandsAt);
        serializer.SerializeValue(ref Seed);
    }

    public bool Equals(ShowerImpact other) =>
        Point.Equals(other.Point) && LandsAt == other.LandsAt && Seed == other.Seed;
}

public partial class NightTimeManager
{
    internal const float WeatherWarningSeconds = 7f;
    private readonly NetworkVariable<WeatherSnapshot> weatherNetwork = new NetworkVariable<WeatherSnapshot>();
    private const int ShowerSize = 7;
    private NetworkList<ShowerImpact> networkShowerImpacts;
    private readonly List<ShowerImpact> offlineShowerImpacts = new List<ShowerImpact>();
    internal int ShowerImpactCount => IsNetworkSessionActive() ? networkShowerImpacts.Count : offlineShowerImpacts.Count;
    internal ShowerImpact GetShowerImpact(int index) =>
        IsNetworkSessionActive() ? networkShowerImpacts[index] : offlineShowerImpacts[index];

    private WeatherSnapshot offlineWeather;
    private NightWeatherPresentation weatherPresentation;
    private readonly HashSet<(ulong Player, int Impact)> weatherFlingTargets = new HashSet<(ulong, int)>();
    private bool dustHitPower;
    internal WeatherSnapshot Weather => IsNetworkSessionActive() ? weatherNetwork.Value : offlineWeather;
    internal double WeatherTime => IsNetworkSessionActive() ? NetworkManager.ServerTime.Time : Time.unscaledTimeAsDouble;
    internal bool WeatherReserved => Weather.Kind != NightWeather.None && WeatherTime < Weather.EndsAt && !NightEnded;
    internal bool WeatherActive(NightWeather kind) => WeatherReserved && Weather.Kind == kind && WeatherTime >= Weather.StartsAt;

    internal float DustDensity(PlayerController player)
    {
        if (!WeatherActive(NightWeather.DustFront) || !WeatherExposed(player)) return 0;
        var state = Weather;
        Vector3 offset = player.transform.position - state.Center(WeatherTime);
        var axis = Vector3.ProjectOnPlane(state.End - state.Start, Vector3.up).normalized;
        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-15f, 50f, Vector3.Dot(offset, axis)));
    }

    internal static float HourlyWeatherChance(int night) => night switch
    {
        1 => .03f, 2 => .10f, 3 => .18f, 4 => .24f, 5 => .29f, 6 => .34f, _ => .40f
    };

    private void SetWeather(WeatherSnapshot value)
    {
        var previous = Weather;
        bool sameEvent = value.Kind == previous.Kind && value.StartsAt == previous.StartsAt && value.Seed == previous.Seed;
        if (!sameEvent)
        {
            // Keep landed debris for this scene, cancelling only strikes still in flight.
            double now = WeatherTime;
            for (int i = ShowerImpactCount - 1; i >= 0 && GetShowerImpact(i).LandsAt > now; i--)
            {
                if (IsNetworkSessionActive()) networkShowerImpacts.RemoveAt(i);
                else offlineShowerImpacts.RemoveAt(i);
            }
            if (value.Kind == NightWeather.MeteorShower)
            {
                for (int i = 0; i < ShowerSize; i++)
                {
                    var impact = new ShowerImpact
                    {
                        Point = MeteorImpact(value, i),
                        LandsAt = value.StartsAt + 10f + i * 3.2f,
                        Seed = unchecked(value.Seed + i)
                    };
                    if (IsNetworkSessionActive()) networkShowerImpacts.Add(impact);
                    else offlineShowerImpacts.Add(impact);
                }
            }
        }

        if (IsNetworkSessionActive()) weatherNetwork.Value = value;
        else offlineWeather = value;
    }

    internal void SetDevWeather(WeatherSnapshot value)
    {
        if (!DevPlay.WorldToolsAllowed || (IsNetworkSessionActive() && !IsSpawned)) return;
        weatherFlingTargets.Clear();
        dustHitPower = false;
        SetWeather(value);
    }

#if UNITY_EDITOR
    internal void SetEditorWeather(WeatherSnapshot value)
    {
        weatherFlingTargets.Clear();
        dustHitPower = false;
        SetWeather(value);
    }
#endif

    private void RollHourlyWeather(NightWeather scheduled = NightWeather.None)
    {
        if (!NightTransition.IsNightScene(gameObject.scene.name) || NightEnded || WeatherReserved ||
            (IsNetworkSessionActive() && (!IsSpawned || !IsServer)) ||
            SolarFlareSystem.Instance?.IsFlareActive == true || MeteorStrike.IsFlyingIn(gameObject.scene) ||
            scheduled == NightWeather.None && UnityEngine.Random.value >= HourlyWeatherChance(RadarWearRules.NightNumber(gameObject.scene.name))) return;

        var kind = scheduled != NightWeather.None ? scheduled : (NightWeather)UnityEngine.Random.Range(1, 6);
        if (!BunkerTablet.TryGetMapBounds(gameObject.scene, out var min, out var max)) return;
        Vector3 start = new Vector3(UnityEngine.Random.Range(min.x, max.x), 0, UnityEngine.Random.Range(min.y, max.y));
        Vector3 focus = StoryWorld.Home;
        int exposedCount = 0;
        foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if (player.gameObject.scene == gameObject.scene && WeatherExposed(player) &&
                UnityEngine.Random.Range(0, ++exposedCount) == 0)
                focus = player.transform.position;
        }
        if (kind == NightWeather.MeteorShower)
        {
            var offset = UnityEngine.Random.insideUnitCircle * 28f;
            start = new Vector3(Mathf.Clamp(focus.x + offset.x, min.x, max.x), 0,
                Mathf.Clamp(focus.z + offset.y, min.y, max.y));
        }
        Vector3 end = start;
        Vector3 axis = Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0) * Vector3.forward;
        if (kind == NightWeather.StaticStorm)
        {
            if (exposedCount == 0) focus = StoryWorld.Home;
            start = new Vector3(min.x, 0, min.y);
            end = new Vector3(max.x, 0, max.y);
        }
        else if (kind == NightWeather.DustFront)
        {
            Vector3 center = focus;
            const float reach = 110f;
            start = center - axis * reach;
            end = center + axis * reach;
        }
        else if (kind == NightWeather.Tornado)
        {
            var middle = focus + Vector3.Cross(axis,Vector3.up) * UnityEngine.Random.Range(-18f,18f);
            start = middle - axis * 55f;
            start.x = Mathf.Clamp(start.x, min.x, max.x);
            start.z = Mathf.Clamp(start.z, min.y, max.y);
            end = middle + axis * 55f;
            end.x = Mathf.Clamp(end.x, min.x, max.x);
            end.z = Mathf.Clamp(end.z, min.y, max.y);
        }
        double begins = WeatherTime + WeatherWarningSeconds;
        weatherFlingTargets.Clear();
        dustHitPower = false;
        SetWeather(new WeatherSnapshot
        {
            Kind = kind, Start = WeatherGround(start), End = WeatherGround(end), StormFocus = focus,
            StartsAt = begins, EndsAt = begins + (kind == NightWeather.MeteorShower ? 34 : 42),
            Seed = UnityEngine.Random.Range(1, int.MaxValue)
        });
    }

    internal static Vector3 WeatherGround(Vector3 point) => WeatherGround(point, Terrain.activeTerrains);

    internal static Vector3 WeatherGround(Vector3 point, Terrain[] terrains)
    {
        foreach (var terrain in terrains)
        {
            Vector3 offset = point - terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            if (offset.x >= 0 && offset.z >= 0 && offset.x <= size.x && offset.z <= size.z)
            {
                point.y = terrain.SampleHeight(point) + terrain.transform.position.y;
                break;
            }
        }
        return point;
    }

    private Vector3 MeteorImpact(WeatherSnapshot state, int index)
    {
        var random = new System.Random(unchecked(state.Seed + index));
        float angle = state.Seed % 360 + 60f * (index - 1) + Mathf.Lerp(-16f, 16f, (float)random.NextDouble());
        float radius = index == 0 ? 0f : Mathf.Lerp(32f, 62f, (float)random.NextDouble());
        Vector3 point = state.Start + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
        if (BunkerTablet.TryGetMapBounds(gameObject.scene, out var min, out var max))
        {
            point.x = min.x + Mathf.PingPong(point.x - min.x, max.x - min.x);
            point.z = min.y + Mathf.PingPong(point.z - min.y, max.y - min.y);
        }
        return WeatherGround(point);
    }

    internal bool TryGetSampleImpact(out ShowerImpact impact)
    {
        int first = ShowerImpactCount - ShowerSize;
        impact = first >= 0 ? GetShowerImpact(first) : default;
        return first >= 0 && Weather.Kind == NightWeather.MeteorShower &&
            impact.LandsAt == Weather.StartsAt + 10f && impact.Seed == Weather.Seed;
    }

    private void UpdateWeather()
    {
        var state = Weather;
        bool ownsWeather = !IsNetworkSessionActive() || IsSpawned && IsServer;
        double now = WeatherTime;
        bool showWeather = WeatherReserved && !NightTransition.BlocksGameplay;
        if (!showWeather && ownsWeather && state.Kind != NightWeather.None) SetWeather(default);

        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && (!IsNetworkSessionActive() || IsClient) &&
            (showWeather || ShowerImpactCount > 0 || weatherPresentation != null))
        {
            weatherPresentation ??= new NightWeatherPresentation(transform);
            weatherPresentation.SyncMeteors(this, now);
        }
        if (!showWeather)
        {
            weatherPresentation?.Hide();
            return;
        }

        if (weatherPresentation != null)
        {
            var player = IsNetworkSessionActive()
                ? NetworkManager.LocalClient?.PlayerObject?.GetComponent<PlayerController>()
                : FindFirstObjectByType<PlayerController>();
            weatherPresentation.Draw(this, state, now, player, () => RequestWeatherSample(player));
        }
        if (!ownsWeather || now < state.StartsAt) return;
        if (state.Kind == NightWeather.DustFront && !dustHitPower &&
            PowerSystem.Instance is { } power && power.powerBoxTransform != null &&
            Vector3.Dot(power.powerBoxTransform.position - state.Center(now),
                Vector3.ProjectOnPlane(state.End - state.Start, Vector3.up).normalized) <= 0f)
        {
            dustHitPower = true;
            power.TriggerWeatherOutage();
        }
        if (state.Kind == NightWeather.Tornado)
        {
            PushWeatherPlayers(WeatherGround(state.Center(now)), -1, 7f, 17f, 13f);
        }
        else if (state.Kind == NightWeather.MeteorShower)
        {
            int first = ShowerImpactCount - ShowerSize;
            for (int i = 0; i < ShowerSize; i++)
            {
                var impact = GetShowerImpact(first + i);
                if (now >= impact.LandsAt && now - impact.LandsAt < .55)
                    PushWeatherPlayers(impact.Point, i, 5f, 6f, 5f);
            }
        }
    }

    private void PushWeatherPlayers(Vector3 center, int impact, float radius, float speed, float lift)
    {
        if (IsNetworkSessionActive())
        {
            foreach (var peer in NetworkManager.ConnectedClientsList)
                if (peer.PlayerObject != null &&
                    TryWeatherLaunch(peer.PlayerObject.GetComponent<PlayerController>(), peer.ClientId,
                        center, impact, radius, speed, lift, out var launch))
                    WeatherLaunchClientRpc(launch, new ClientRpcParams
                        { Send = new ClientRpcSendParams { TargetClientIds = new[] { peer.ClientId } } });
        }
        else
        {
            var player = FindFirstObjectByType<PlayerController>();
            if (TryWeatherLaunch(player, 0, center, impact, radius, speed, lift, out var launch))
                player.ApplyWeatherLaunch(launch);
        }
    }

    internal static bool WeatherExposed(PlayerController player) =>
        player != null && player.TryGetComponent<OxygenSystem>(out var oxygen) &&
        !oxygen.IsDead() && !oxygen.IsInBunker() && !oxygen.IsInsideBunkerZone();

    private bool TryWeatherLaunch(PlayerController player, ulong id, Vector3 center, int impact,
        float radius, float speed, float lift, out Vector3 launch)
    {
        launch = default;
        if (!WeatherExposed(player)) return false;
        Vector3 offset = Vector3.ProjectOnPlane(player.transform.position - center, Vector3.up);
        if (offset.sqrMagnitude > radius * radius || Mathf.Abs(player.transform.position.y - center.y) > (impact < 0 ? 22f : 8f) ||
            !weatherFlingTargets.Add((id, impact))) return false;
        Vector3 direction = offset.sqrMagnitude > 1f ? offset.normalized : player.transform.forward;
        launch = direction * speed + Vector3.up * lift;
        return true;
    }

    [ClientRpc]
    private void WeatherLaunchClientRpc(Vector3 launch, ClientRpcParams rpc = default)
    {
        NetworkManager.LocalClient?.PlayerObject?.GetComponent<PlayerController>()?.ApplyWeatherLaunch(launch);
    }

    internal Vector3 WeatherWind(PlayerController player)
    {
        if ((!WeatherActive(NightWeather.Tornado) && !WeatherActive(NightWeather.Crosswind)) ||
            !WeatherExposed(player)) return Vector3.zero;
        var state = Weather;
        if (state.Kind == NightWeather.Crosswind)
        {
            Vector3 direction = Quaternion.Euler(0, state.Seed % 360, 0) * Vector3.forward;
            return direction * (1.15f + .65f * Mathf.Sin((float)(WeatherTime - state.StartsAt) * 1.8f));
        }
        Vector3 inward = Vector3.ProjectOnPlane(state.Center(WeatherTime) - player.transform.position, Vector3.up);
        float distance = inward.magnitude;
        if (distance >= 31f) return Vector3.zero;
        float strength = Mathf.InverseLerp(31f, 4f, distance);
        return (inward.normalized + Vector3.Cross(Vector3.up, inward.normalized) * .48f) * (7.5f * strength)
            + Vector3.up * (3.5f * strength);
    }

    private void RequestWeatherSample(PlayerController player)
    {
        if (IsNetworkSessionActive())
        {
            if (IsSpawned) RequestWeatherSampleServerRpc();
        }
        else TryCollectWeatherSample(player);
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestWeatherSampleServerRpc(ServerRpcParams rpc = default)
    {
        if (NetworkManager.ConnectedClients.TryGetValue(rpc.Receive.SenderClientId, out var peer) && peer.PlayerObject != null)
            TryCollectWeatherSample(peer.PlayerObject.GetComponent<PlayerController>());
    }

    private void TryCollectWeatherSample(PlayerController player)
    {
        var state = Weather;
        if (!WeatherActive(NightWeather.MeteorShower) || state.SampleTaken || !TryGetSampleImpact(out var impact) ||
            WeatherTime < impact.LandsAt || !WeatherExposed(player) ||
            Vector3.Distance(player.transform.position, impact.Point) > 4f) return;
        var drill = FindFirstObjectByType<DrillSystem>();
        if (drill == null) return;
        drill.AwardWeatherPlasma();
        state.SampleTaken = true;
        SetWeather(state);
    }

    private void CloseWeather()
    {
        weatherPresentation?.Dispose();
        weatherPresentation = null;
    }
}
