using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public enum DrillRelocationStage : byte { Bunker, Depleted, Carried, Dropped, Deployed }

public struct DrillRelocationSnapshot : INetworkSerializable, IEquatable<DrillRelocationSnapshot>
{
    public DrillRelocationStage Stage;
    public ulong Carrier;
    public Vector3 Position, Site;
    public float SiteRadius, Yaw;
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        byte stage = (byte)Stage; serializer.SerializeValue(ref stage); Stage = (DrillRelocationStage)stage;
        serializer.SerializeValue(ref Carrier); serializer.SerializeValue(ref Position); serializer.SerializeValue(ref Site);
        serializer.SerializeValue(ref SiteRadius); serializer.SerializeValue(ref Yaw);
    }
    public bool Equals(DrillRelocationSnapshot other) => Stage == other.Stage && Carrier == other.Carrier &&
        Position == other.Position && Site == other.Site && SiteRadius == other.SiteRadius && Yaw == other.Yaw;
}

public sealed partial class DrillSystem
{
    public NetworkVariable<DrillRelocationSnapshot> Relocation = new NetworkVariable<DrillRelocationSnapshot>(default,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public DrillRelocationSnapshot CurrentRelocation => Online ? Relocation.Value : offlineRelocation;
    public bool RelocationBlocksDrilling => CurrentRelocation.Stage != DrillRelocationStage.Bunker && CurrentRelocation.Stage != DrillRelocationStage.Deployed;
    DrillRelocationSnapshot offlineRelocation;
    Transform portableBody;
    Vector3 portableScale;
    Quaternion portableRotation;
    Collider[] portableColliders;
    bool[] portableColliderFlags;
    Image screenBackground;
    Color normalScreenColor;
    float nextCarrySync;

    bool EnsurePortableDrill()
    {
        if (portableBody != null) return true;
        foreach (var candidate in GetComponentsInChildren<Transform>(true))
            if (candidate != transform && string.Equals(candidate.name, "drill", StringComparison.OrdinalIgnoreCase))
            { portableBody = candidate; break; }
        if (portableBody == null) return false;
        portableScale = portableBody.localScale; portableRotation = portableBody.rotation;
        portableColliders = portableBody.GetComponentsInChildren<Collider>();
        portableColliderFlags = Array.ConvertAll(portableColliders, collider => collider.enabled);
        if (statusText != null && statusText.transform.parent != null)
        {
            var display = statusText.transform.parent;
            var background = display.Find("Screen background");
            if (background != null) screenBackground = background.GetComponent<Image>();
            if (screenBackground != null) normalScreenColor = screenBackground.color;
            // The placed model already contains the physical screen. Move its
            // world-space display with it, keeping the authored alignment.
            display.SetParent(portableBody, true);
        }
        return true;
    }

    public bool RequireMeteoriteDrilling(Vector3 site, float radius)
    {
        if (!Authority || (!MeteorStrike.SupportsScene(gameObject.scene.name) && NightTimeManager.Instance?.Chapter != 7) || !EnsurePortableDrill()) return false;
        if (CurrentRelocation.Stage != DrillRelocationStage.Bunker) return true;
        StopDrilling();
        CommitRelocation(new DrillRelocationSnapshot { Stage = DrillRelocationStage.Depleted, Carrier = ulong.MaxValue,
            Site = site, SiteRadius = Mathf.Max(1, radius), Position = portableBody.position });
        return true;
    }

    void CommitRelocation(DrillRelocationSnapshot state)
    {
        if (!Authority || CurrentRelocation.Equals(state)) return;
        if (Online) Relocation.Value = state;
        else { offlineRelocation = state; ApplyRelocationVisual(); RefreshScreen(); }
    }
    void RelocationChanged(DrillRelocationSnapshot before, DrillRelocationSnapshot after) { ApplyRelocationVisual(); RefreshScreen(); }

    PlayerController CarrierPlayer(ulong owner)
    {
        if (!Online) return localPlayer != null ? localPlayer : FindFirstObjectByType<PlayerController>();
        if (IsServer)
            return NetworkManager.ConnectedClients.TryGetValue(owner, out var client) && client.PlayerObject != null ? client.PlayerObject.GetComponent<PlayerController>() : null;
        if (owner == NetworkManager.LocalClientId) return NetworkManager.LocalClient?.PlayerObject?.GetComponent<PlayerController>();
        foreach (var player in NetworkManager.SpawnManager.SpawnedObjectsList)
            if (player.IsPlayerObject && player.OwnerClientId == owner) return player.GetComponent<PlayerController>();
        return null;
    }
    bool Alive(GameObject player)
    {
        if (player == null || !player.activeInHierarchy || player.scene != gameObject.scene) return false;
        var control = player.GetComponent<PlayerController>();
        var oxygen = player.GetComponent<OxygenSystem>();
        var networkOxygen = player.GetComponent<NetworkOxygenState>();
        var movement = player.GetComponent<NetworkPlayerMovementState>();
        return control != null && control.enabled && (oxygen == null || !oxygen.IsDead()) && (!Online || networkOxygen == null || !networkOxygen.IsDead.Value) &&
            (!Online || movement == null || movement.MovementEnabled.Value);
    }

    void UpdateRelocation()
    {
        var state = CurrentRelocation;
        if (state.Stage == DrillRelocationStage.Bunker || !EnsurePortableDrill()) return;
        if (Authority && state.Stage == DrillRelocationStage.Carried)
        {
            var carrier = CarrierPlayer(state.Carrier);
            if (carrier == null || !Alive(carrier.gameObject))
            {
                state.Stage = DrillRelocationStage.Dropped; state.Carrier = ulong.MaxValue;
                if (GroundAt(state.Position, null, out var ground)) state.Position = ground;
                CommitRelocation(state);
            }
            else if (Time.unscaledTime >= nextCarrySync)
            {
                nextCarrySync = Time.unscaledTime + .1f;
                state.Position = carrier.transform.position + carrier.transform.forward * 1.6f;
                state.Yaw = carrier.transform.eulerAngles.y;
                CommitRelocation(state);
            }
        }
        ApplyRelocationVisual();
    }

    void ApplyRelocationVisual()
    {
        var state = CurrentRelocation;
        if (state.Stage == DrillRelocationStage.Bunker || !EnsurePortableDrill()) return;
        bool carried = state.Stage == DrillRelocationStage.Carried;
        for (int i = 0; i < portableColliders.Length; i++) if (portableColliders[i] != null) portableColliders[i].enabled = !carried && portableColliderFlags[i];
        if (state.Stage == DrillRelocationStage.Depleted) return;
        if (carried)
        {
            if (fieldStand && fieldStand.gameObject.activeSelf)
            {
                if (drillBit)
                {
                    var mount=drillBit.parent;
                    mount.SetParent(portableBody,true);
                    mount.position=portableBody.position-Vector3.up*.74f;
                }
                fieldStand.gameObject.SetActive(false);
            }
            var carrier = CarrierPlayer(state.Carrier);
            var yaw = Quaternion.Euler(0, carrier ? carrier.transform.eulerAngles.y : state.Yaw, 0);
            var center = carrier ? carrier.transform.position + yaw * Vector3.forward * 1.35f : state.Position;
            portableBody.localScale = portableScale * .29f;
            portableBody.SetPositionAndRotation(center + Vector3.up * .68f + yaw * Vector3.right * .37f,
                yaw * Quaternion.Euler(16, 180, 0) * portableRotation);
            return;
        }
        SetFieldStand(state);
    }

    bool CanReachDrill(GameObject player)
    {
        if (!Alive(player) || !EnsurePortableDrill()) return false;
        var eye = player.transform.position + Vector3.up * 1.5f;
        foreach (var collider in portableColliders)
        {
            if (collider == null || !collider.enabled) continue;
            var point = collider.ClosestPoint(eye);
            if (Vector3.Distance(player.transform.position, point) <= interactionDistance && ClearReach(eye, point, player.transform)) return true;
        }
        return false;
    }
    bool ClearReach(Vector3 eye, Vector3 point, Transform player)
    {
        float distance = Vector3.Distance(eye, point);
        foreach (var hit in Physics.RaycastAll(eye, (point - eye).normalized, distance, ~0, QueryTriggerInteraction.Ignore))
            if (!hit.transform.IsChildOf(portableBody) && (player == null || !hit.transform.IsChildOf(player)) && hit.distance < distance - .03f) return false;
        return true;
    }
    bool GroundAt(Vector3 point, Transform player, out Vector3 ground)
    {
        float nearest = float.PositiveInfinity; ground = point;
        foreach (var hit in Physics.RaycastAll(point + Vector3.up * 3, Vector3.down, 12, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(portableBody) || hit.collider.GetComponentInParent<PlayerController>() || (player != null && hit.transform.IsChildOf(player)) || hit.collider.gameObject.scene != gameObject.scene || hit.normal.y < .6f || hit.distance >= nearest) continue;
            nearest = hit.distance; ground = hit.point;
        }
        return !float.IsPositiveInfinity(nearest);
    }

    bool TryRelocationAction(GameObject player, ulong owner, byte action)
    {
        if (!Authority || !Alive(player) || !EnsurePortableDrill() || NightTransition.BlocksGameplay) return false;
        var state = CurrentRelocation;
        if (action == 0)
        {
            if ((state.Stage != DrillRelocationStage.Depleted && state.Stage != DrillRelocationStage.Dropped) || !CanReachDrill(player)) return false;
            StopDrilling(); state.Stage = DrillRelocationStage.Carried; state.Carrier = owner;
            state.Position = player.transform.position + player.transform.forward * 1.6f; state.Yaw = player.transform.eulerAngles.y;
        }
        else
        {
            if ((action != 1 && action != 2) || state.Stage != DrillRelocationStage.Carried || state.Carrier != owner) return false;
            var point = player.transform.position + player.transform.forward * 1.8f;
            if (action == 1)
            {
                var offset = Vector3.ProjectOnPlane(point - state.Site, Vector3.up);
                if (Vector3.ProjectOnPlane(player.transform.position - state.Site, Vector3.up).magnitude > state.SiteRadius + 5) return false;
                if (offset.magnitude < state.SiteRadius + 1)
                    point = state.Site + (offset.sqrMagnitude > .01f ? offset.normalized : Vector3.forward) * (state.SiteRadius + 1);
                if (Vector3.Distance(Vector3.ProjectOnPlane(point - player.transform.position, Vector3.up), Vector3.zero) > interactionDistance + 1) return false;
            }
            if (!GroundAt(point, player.transform, out var ground) || !ClearReach(player.transform.position + Vector3.up * 1.5f, ground + Vector3.up * .4f, player.transform)) return false;
            state.Position = ground; state.Yaw = player.transform.eulerAngles.y;
            state.Stage = action == 1 ? DrillRelocationStage.Deployed : DrillRelocationStage.Dropped; state.Carrier = ulong.MaxValue;
        }
        CommitRelocation(state); return true;
    }

    [ServerRpc(RequireOwnership = false)]
    void RelocateServerRpc(byte action, ServerRpcParams rpc = default)
    {
        if (!IsServer || !NetworkManager.ConnectedClients.TryGetValue(rpc.Receive.SenderClientId, out var client) || client.PlayerObject == null) return;
        TryRelocationAction(client.PlayerObject.gameObject, rpc.Receive.SenderClientId, action);
    }
    void RequestRelocation(byte action)
    {
        if (Online) { if (IsSpawned) RelocateServerRpc(action); }
        else if (localPlayer != null) TryRelocationAction(localPlayer.gameObject, 0, action);
    }
    string Deposit => NightTimeManager.Instance?.Chapter == 7 ? "SURVEY SITE" : "METEORITE";
    bool UpdateRelocationInteraction()
    {
        var state = CurrentRelocation;
        if (state.Stage == DrillRelocationStage.Bunker || !EnsurePortableDrill()) return false;
        if (localPlayer == null) localPlayer = Online ? NetworkManager.LocalClient?.PlayerObject?.GetComponent<PlayerController>() : FindFirstObjectByType<PlayerController>();
        if (localPlayer == null || !Alive(localPlayer.gameObject) || NightTransition.BlocksGameplay || PlayerSettingsUI.IsGameMenuOpen || Time.timeScale <= 0 || Cursor.lockState != CursorLockMode.Locked)
        { if (promptCanvas != null) promptCanvas.SetActive(false); return true; }
        bool carrying = state.Stage == DrillRelocationStage.Carried && (!Online || state.Carrier == NetworkManager.LocalClientId);
        bool aimed = false;
        if (!carrying && localPlayer.playerCamera != null && Physics.Raycast(localPlayer.playerCamera.position, localPlayer.playerCamera.forward, out var hit, interactionDistance, ~0, QueryTriggerInteraction.Ignore))
            aimed = hit.transform.IsChildOf(portableBody) && CanReachDrill(localPlayer.gameObject);
        if (!carrying && !aimed) return false;
        if (prompt == null) CreatePrompt(); promptCanvas.SetActive(true);
        if (carrying)
        {
            float distance = Mathf.Max(0, Vector3.ProjectOnPlane(localPlayer.transform.position - state.Site, Vector3.up).magnitude - state.SiteRadius);
            bool nearby = distance <= 5;
            prompt.text = nearby ? "[E] DEPLOY AT " + Deposit + "  /  [G] DROP DRILL" : Deposit + " " + distance.ToString("0") + " m  /  [G] DROP DRILL";
            if (Time.unscaledTime >= nextRequest && (Input.GetKeyDown(KeyCode.G) || (nearby && Input.GetKeyDown(KeyCode.E))))
            { nextRequest = Time.unscaledTime + .25f; RequestRelocation(Input.GetKeyDown(KeyCode.G) ? (byte)2 : (byte)1); }
        }
        else
        {
            bool deployed = state.Stage == DrillRelocationStage.Deployed;
            prompt.text = deployed ? (PowerUnavailable ? "DRILL / POWER UNAVAILABLE" : Current.Enabled ? "[E] DISABLE DRILL" : "[E] ENABLE DRILL") : "[E] CARRY DRILL TO " + Deposit;
            if (Input.GetKeyDown(KeyCode.E) && Time.unscaledTime >= nextRequest)
            { nextRequest = Time.unscaledTime + .25f; if (deployed) RequestEnabled(!Current.Enabled); else RequestRelocation(0); }
        }
        return true;
    }

    bool RefreshRelocationScreen()
    {
        var state = CurrentRelocation;
        if (state.Stage == DrillRelocationStage.Bunker || !EnsurePortableDrill()) return false;
        bool deployed = state.Stage == DrillRelocationStage.Deployed;
        if (screenBackground != null) screenBackground.color = deployed ? normalScreenColor : new Color(.27f, .018f, .012f, 1);
        if (statusText != null && statusText.transform.parent != null)
            foreach (var label in statusText.transform.parent.GetComponentsInChildren<TMP_Text>())
            {
                if (label.name.StartsWith("BUNKER /")) label.text = deployed ? Deposit + " / RESOURCE EXTRACTION" : "EXTRACTION / RELOCATION REQUIRED";
                if (label.name.StartsWith("[E]")) label.text = deployed ? "[E] AT DRILL TO ENABLE / DISABLE" : "[E] CARRY / DEPLOY     [G] DROP";
            }
        if (deployed) return false;
        if (statusText != null)
        {
            statusText.text = state.Stage == DrillRelocationStage.Carried ? "DRILL IN TRANSIT" : "DEPOSIT DEPLETED";
            statusText.color = new Color(1, .35f, .2f);
        }
        if (materialsText != null) materialsText.text = "RELOCATE DRILL\nTO " + Deposit + "\n" + (state.Stage == DrillRelocationStage.Carried ? "[E] DEPLOY / [G] DROP" : "[E] AT DRILL TO CARRY");
        return true;
    }
}
