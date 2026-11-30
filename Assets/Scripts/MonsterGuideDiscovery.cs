using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(PlayerController))]
public sealed class MonsterGuideDiscovery : MonoBehaviour
{
    const string Prefix = "RedSand.MonsterGuide.Seen.";
    const float SightDistance = 60f;
    PlayerController player;
    OxygenSystem oxygen;
    float nextCheck;

    public static bool HasSeen(string id) => PlayerPrefs.GetInt(Prefix + id, 0) == 1;

    void Awake()
    {
        player = GetComponent<PlayerController>();
        oxygen = GetComponent<OxygenSystem>();
    }

    void LateUpdate()
    {
        if (DevPlay.Active) return;
        if (!player.PresentationReady || !NightTransition.IsNightScene(gameObject.scene.name) ||
            PlayerSettingsUI.IsGameMenuOpen || Time.timeScale <= 0 || (oxygen != null && oxygen.IsDead()))
            return;

        var network = NetworkManager.Singleton;
        if (network != null && network.IsListening && (!player.IsSpawned || !player.IsOwner))
            return;

        if (Time.unscaledTime < nextCheck || player.playerCamera == null ||
            !player.playerCamera.TryGetComponent<Camera>(out var camera) || !camera.isActiveAndEnabled)
            return;

        nextCheck = Time.unscaledTime + .12f;
        Check<ZombieAI>(camera, "Predator");
        Check<EyeMonster>(camera, "Eye");
        Check<PowerStationWatcher>(camera, "Watcher");
        Check<BlindLungeMonster>(camera, "Crawler");
        Check<Yeller>(camera, "Yeller");
        var receiver = NightTimeManager.Instance?.Receiver;
        if (receiver != null && receiver.VisibleBody is Transform receiverBody)
            CheckSighting(camera, receiverBody, "Receiver");
        if (!HasSeen("Whisper") || !HasSeen("Burrow"))
        {
            foreach (var stalker in FindObjectsByType<SandStalker>(FindObjectsSortMode.None))
                CheckSighting(camera, stalker, stalker.burrow ? "Burrow" : "Whisper");
        }
    }

    void Check<T>(Camera camera, string id) where T : Component
    {
        if (HasSeen(id)) return;
        foreach (var monster in FindObjectsByType<T>(FindObjectsSortMode.None))
            if (CheckSighting(camera, monster, id)) break;
    }

    bool CheckSighting(Camera camera, Component monster, string id)
    {
        if (HasSeen(id) || monster.gameObject.scene != gameObject.scene ||
            (monster.transform.position - camera.transform.position).sqrMagnitude > SightDistance * SightDistance)
            return false;

        foreach (var renderer in monster.GetComponentsInChildren<Renderer>())
        {
            if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) ||
                !renderer.enabled || renderer.forceRenderingOff ||
                (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0)
                continue;

            Bounds bounds = renderer.bounds;
            Vector3 vertical = Vector3.up * (bounds.extents.y * .65f);
            if (!CanSee(camera, monster.transform, bounds.center) &&
                !CanSee(camera, monster.transform, bounds.center + vertical) &&
                !CanSee(camera, monster.transform, bounds.center - vertical))
                continue;

            PlayerPrefs.SetInt(Prefix + id, 1);
            PlayerPrefs.Save();
            return true;
        }
        return false;
    }

    static bool CanSee(Camera camera, Transform monster, Vector3 point)
    {
        Vector3 viewport = camera.WorldToViewportPoint(point);
        if (viewport.z <= camera.nearClipPlane || viewport.z >= camera.farClipPlane ||
            viewport.x < .30f || viewport.x > .70f || viewport.y < .25f || viewport.y > .75f)
            return false;

        Ray ray = camera.ViewportPointToRay(viewport);
        float distance = Vector3.Distance(ray.origin, point);
        if (distance > SightDistance) return false;

        return !Physics.Raycast(ray, out var hit, distance, camera.cullingMask, QueryTriggerInteraction.Ignore) ||
               hit.transform == monster || hit.transform.IsChildOf(monster);
    }
}
