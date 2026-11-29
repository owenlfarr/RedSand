#if UNITY_EDITOR
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class WeatherRangeController : MonoBehaviour
{
    private static readonly string[] EventNames =
        { "Rolling Dust Front", "Static Storm", "Crosswind", "Meteor Shower", "Convective Dust Vortex" };
    private const string CampaignScene = "Night 2";
    private NightTimeManager clock;
    private PlayerController player;
    private OxygenSystem oxygen;
    private Vector3 spawn;
    private Quaternion facing;
    private bool showControls = true;
    internal static bool MenuOpen { get; private set; }
    internal static bool Active { get; private set; }

    private IEnumerator Start()
    {
        Active = true;
        DontDestroyOnLoad(gameObject);
        yield return SceneManager.LoadSceneAsync(CampaignScene, LoadSceneMode.Single);
        clock = NightTimeManager.Instance;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/NetworkRealPlayer.prefab");
        foreach (var exit in FindObjectsByType<TeleportOnTouch>(FindObjectsSortMode.None))
        {
            if (!exit.enableFlashlightOnTeleport || exit.teleportDestination == null) continue;
            var destination = exit.teleportDestination;
            facing = Quaternion.Euler(0f, destination.eulerAngles.y, 0f);
            spawn = NightTimeManager.WeatherGround(destination.position + facing * Vector3.forward * 32f);
            spawn.y += .15f;
            break;
        }
        if (clock == null || prefab == null || facing == default)
        {
            Debug.LogError("Weather Test Range could not find the campaign clock, player prefab, or exterior entrance.");
            yield break;
        }

        // Use the same player rig, camera stack and character movement as a crew member.
        foreach (var scenePlayer in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            scenePlayer.gameObject.SetActive(false);
        player = Instantiate(prefab, spawn, facing).GetComponent<PlayerController>();
        oxygen = player.GetComponent<OxygenSystem>();
        oxygen.SetFlashlightEnabled(true);
    }

    private void Update()
    {
        if (player == null || NightTransition.BlocksGameplay) return;
        if (Input.GetKeyDown(KeyCode.Tab)) MenuOpen = !MenuOpen;
        if (Input.GetKeyDown(KeyCode.H)) showControls = !showControls;
        if (Input.GetKeyDown(KeyCode.F)) oxygen.SetFlashlightEnabled(oxygen.WeatherFlashlight == null);
        if (Input.GetKeyDown(KeyCode.R)) ReturnToSpawn();
        if (Input.GetKeyDown(KeyCode.Alpha0)) clock.SetEditorWeather(default);
        for (int key = 1; key <= EventNames.Length; key++)
            if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0 + key))) SpawnWeather((NightWeather)key);
    }

    private void SpawnWeather(NightWeather kind)
    {
        Vector3 center = player.transform.position + player.transform.forward * 43f;
        float travel = kind == NightWeather.DustFront || kind == NightWeather.Tornado ? 45f : 0f;
        double now = clock.WeatherTime;
        clock.SetEditorWeather(new WeatherSnapshot
        {
            Kind = kind,
            Start = NightTimeManager.WeatherGround(center - player.transform.right * travel),
            End = NightTimeManager.WeatherGround(center + player.transform.right * travel),
            StartsAt = now,
            EndsAt = now + (kind == NightWeather.MeteorShower ? 34f : 42f),
            Seed = Random.Range(1, int.MaxValue)
        });
    }

    private void ReturnToSpawn()
    {
        var capsule = player.GetComponent<CharacterController>();
        capsule.enabled = false;
        player.transform.SetPositionAndRotation(spawn, facing);
        capsule.enabled = true;
    }

    private void OnGUI()
    {
        if (!showControls && !MenuOpen) return;
        GUILayout.BeginArea(new Rect(14, 14, 310, MenuOpen ? 285 : 190), GUI.skin.box);
        GUILayout.Label("REDSAND  /  NIGHT 2 WEATHER TEST");
        if (player == null || NightTransition.BlocksGameplay)
        {
            GUILayout.Label("Loading the campaign scene…");
            GUILayout.EndArea();
            return;
        }

        for (int i = 0; i < EventNames.Length; i++)
        {
            string line = $"{i + 1}  {EventNames[i]}";
            if (MenuOpen)
            {
                if (GUILayout.Button(line)) SpawnWeather((NightWeather)(i + 1));
            }
            else GUILayout.Label(line);
        }
        if (MenuOpen)
        {
            if (GUILayout.Button("Clear weather")) clock.SetEditorWeather(default);
            if (GUILayout.Button("Return to spawn")) ReturnToSpawn();
        }
        GUILayout.Label("0 Clear   F Flashlight   R Reset");
        GUILayout.Label("Tab Mouse controls   H Hide");
        GUILayout.EndArea();
    }

    private void OnDestroy()
    {
        MenuOpen = Active = false;
    }
}
#endif

