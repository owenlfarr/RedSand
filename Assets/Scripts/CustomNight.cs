using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class CustomNight : MonoBehaviour
{
    const string ClearsKey = "Campaign.ClearedNights.v1";
    const int AllNights = 31;
    static bool active, menu;
    static int blind = 10, crawler = 10, eye = 10, watcher = 10, rush = 10, screecher = 10, receiver = 10;
    public static bool Unlocked => (PlayerPrefs.GetInt(ClearsKey) & AllNights) == AllNights;

    internal static int MarkClear(int mask, string scene)
    {
        int night = scene == "Night1_MultiplayerTest" ? 1 :
            scene != null && scene.Length == 7 && scene.StartsWith("Night ") ? scene[6] - '0' : 0;
        return night >= 1 && night <= 5 ? mask | (1 << (night - 1)) : mask;
    }

    internal static void RecordClear(string scene)
    {
        if (active || DevPlay.Active) return;
        int mask = PlayerPrefs.GetInt(ClearsKey);
        int next = MarkClear(mask, scene);
        if (mask == next) return;
        PlayerPrefs.SetInt(ClearsKey, next);
        PlayerPrefs.Save();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var controller = new GameObject("Custom Night launcher").AddComponent<CustomNight>();
        DontDestroyOnLoad(controller.gameObject);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession()
    {
        active = menu = false;
        blind = crawler = eye = watcher = rush = screecher = receiver = 10;
    }

    internal static void ApplyScreecher(PAScreecher monster)
    {
        if (!active) return;
        monster.enabled = screecher > 0;
        monster.eventChance = Mathf.Clamp01(monster.eventChance * Difficulty(screecher));
        monster.checkInterval /= Difficulty(screecher);
    }

    internal static float ReceiverChance(float defaultChance) =>
        active ? Mathf.Clamp01(defaultChance * receiver / 10f) : defaultChance;

    void OnEnable() => SceneManager.sceneLoaded += Configure;
    void OnDisable() => SceneManager.sceneLoaded -= Configure;

    void Configure(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        menu = false;
        if (scene.name != "Night 5") { active = false; return; }
        if (!active) return;

        foreach (var monster in FindObjectsByType<BlindLungeMonster>(FindObjectsSortMode.None))
        {
            monster.gameObject.SetActive(blind > 0);
            monster.roamSpeed *= Difficulty(blind);
            monster.lungeSpeed *= Difficulty(blind);
            monster.windupSeconds /= Difficulty(blind);
        }
        foreach (var monster in FindObjectsByType<ZombieAI>(FindObjectsSortMode.None))
        {
            monster.gameObject.SetActive(crawler > 0);
            monster.roamSpeed *= Difficulty(crawler);
            monster.chaseSpeed *= Difficulty(crawler);
        }
        foreach (var monster in FindObjectsByType<EyeMonster>(FindObjectsSortMode.None))
        {
            monster.gameObject.SetActive(eye > 0);
            monster.roamSpeed *= Difficulty(eye);
            monster.chaseSpeed *= Difficulty(eye);
        }
        foreach (var monster in FindObjectsByType<PowerStationWatcher>(FindObjectsSortMode.None))
        {
            monster.gameObject.SetActive(watcher > 0);
            monster.roamSpeed *= Difficulty(watcher);
            monster.reactionSeconds /= Difficulty(watcher);
        }
        foreach (var monster in FindObjectsByType<RushMonsterEvent>(FindObjectsSortMode.None))
        {
            monster.enabled = rush > 0;
            monster.eventChance = Mathf.Clamp01(monster.eventChance * rush / 10f);
            monster.hideTimeLimit /= Difficulty(rush);
        }
    }

    static float Difficulty(int value) => Mathf.Lerp(.55f, 1.45f, value / 20f);

    void OnGUI()
    {
        if (SceneManager.GetActiveScene().name != "MainMenu" || !Unlocked ||
            (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)) return;
        if (!menu)
        {
            if (GUI.Button(new Rect(Screen.width - 208, Screen.height - 72, 184, 44), "CUSTOM NIGHT")) menu = true;
            return;
        }
        GUILayout.BeginArea(new Rect((Screen.width - 380) * .5f, (Screen.height - 392) * .5f, 380, 392), GUI.skin.box);
        GUILayout.Label("CUSTOM NIGHT  /  SOLO");
        GUILayout.Label("0 disables a threat. 20 is maximum difficulty.");
        blind = Level("Blind Lunge", blind);
        crawler = Level("Roaming monsters", crawler);
        eye = Level("Eye Monster", eye);
        watcher = Level("Power Station Watcher", watcher);
        rush = Level("Rush", rush);
        screecher = Level("PA Screecher", screecher);
        receiver = Level("Receiver", receiver);
        GUILayout.Space(12);
        if (GUILayout.Button("START NIGHT"))
        {
            active = true;
            menu = false;
            SceneManager.LoadSceneAsync("Night 5");
        }
        if (GUILayout.Button("BACK")) menu = false;
        GUILayout.EndArea();
    }

    static int Level(string label, int value)
    {
        GUILayout.Label(label + "   " + value);
        return Mathf.RoundToInt(GUILayout.HorizontalSlider(value, 0, 20));
    }
}
