using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Explicitly opt-in test sessions; multiplayer sessions are enabled by the host.
public sealed partial class DevPlay : MonoBehaviour
{
    static DevPlay instance;
    public static bool Active { get; private set; }
    public static bool MenuOpen => Active && instance != null && instance.panel != null && instance.panel.activeSelf;
    public static bool InfiniteOxygen => Active && instance != null && instance.infiniteOxygen;
    public static bool MonstersIgnorePlayer => HiddenFromMonsters(LocalPlayer);
    public static bool Invincible => IsInvincible(LocalPlayer);
    static bool SoloDev => Active && instance != null && (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening);
    readonly List<string> nights = new List<string>();
    GameObject ui, panel, choices, playerPrefab;
    PlayerController player;
    TMP_Text selection, status, oxygenLabel, speedLabel, ignoreLabel, invincibleLabel;
    TMP_FontAsset font;
    string selectedScene;
    bool launching;
    bool infiniteOxygen, ignoreMonsters, invincible;
    int speedIndex=1;
    static readonly float[] Speeds={1f,3f,6f,10f};
    float walk, sprint;
    Vector3 spawn;
    Quaternion facing;
    static readonly Color Red = new Color(.8f,.22f,.1f), Ink = new Color(.95f,.92f,.84f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Active = false; NetworkStartingScene = null; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        instance = new GameObject("Dev Play controller").AddComponent<DevPlay>();
        DontDestroyOnLoad(instance.gameObject);
        SceneManager.sceneLoaded += instance.Loaded;
        instance.Loaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }
    void OnDestroy() { UnregisterNetworkTest(); SceneManager.sceneLoaded -= Loaded; if(instance == this) { instance = null; Active = false; NetworkStartingScene = null; } }
    void Loaded(Scene scene, LoadSceneMode mode)
    {
        if(mode != LoadSceneMode.Single) return;
        if(ui != null) Destroy(ui);
        ui = null; player = null;
        panel = null;
        if(scene.name == "MainMenu") { EndNetworkTest(); launching=false; Active = false; infiniteOxygen = ignoreMonsters = invincible = false; speedIndex=1; BuildLauncher(); return; }
        if(NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) return;
        if(!Active) return;
        if(!NightTransition.IsNightScene(scene.name)) { Active = false; return; }
        foreach(var old in FindObjectsByType<PlayerController>(FindObjectsSortMode.None)) old.gameObject.SetActive(false);
        foreach(var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            if(camera.CompareTag("MainCamera") && camera.GetComponentInParent<PlayerController>()==null) {
                camera.enabled=false;
                if(camera.TryGetComponent<AudioListener>(out var listener)) listener.enabled=false;
            }
        var points = FindObjectsByType<Networking.NetworkStartPosition>(FindObjectsSortMode.None);
        Array.Sort(points,(a,b)=>string.CompareOrdinal(a.name,b.name));
        if(points.Length == 0 || playerPrefab == null) { Debug.LogError("Dev Play: player prefab or spawn missing."); Active=false; SceneManager.LoadScene("MainMenu"); return; }
        spawn = points[0].transform.position; facing = points[0].transform.rotation;
        player = Instantiate(playerPrefab,spawn,facing).GetComponent<PlayerController>();
        walk=player.walkSpeed; sprint=player.sprintSpeed; ApplySpeed();
        BuildTools();
    }
    void Update()
    {
        UpdateNetworkTest();
        if(!Active) return;
        if(Input.GetKeyDown(KeyCode.Escape) && panel != null) SetOpen(!panel.activeSelf);
    }
    void SetOpen(bool open)
    {
        panel.SetActive(open);
        Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = open;
    }
    void BuildCanvas()
    {
        font = TMP_Settings.defaultFontAsset;
        foreach(var label in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            if(label.font != null && label.font.name.Contains("SpaceMono")) {font=label.font;break;}
        ui = new GameObject("Dev tools canvas",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        ui.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        ui.GetComponent<Canvas>().sortingOrder=29000;
        var scaler=ui.GetComponent<CanvasScaler>(); scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1920,1080); scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        if(EventSystem.current==null) new GameObject("Dev event system",typeof(EventSystem),typeof(StandaloneInputModule));
    }
    RectTransform Box(Transform parent,string name,Vector2 position,Vector2 size,Color color)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image)); go.transform.SetParent(parent,false);
        var rt=(RectTransform)go.transform; rt.sizeDelta=size; rt.anchoredPosition=position;
        go.GetComponent<Image>().color=color; return rt;
    }
    TMP_Text Label(Transform parent,string text,Vector2 pos,Vector2 size,int fontSize=20)
    {
        var go=new GameObject(text,typeof(RectTransform),typeof(TextMeshProUGUI)); go.transform.SetParent(parent,false);
        var label=go.GetComponent<TextMeshProUGUI>(); label.rectTransform.sizeDelta=size;label.rectTransform.anchoredPosition=pos;
        label.text=text;label.font=font;label.fontSize=fontSize;label.color=Ink;label.alignment=TextAlignmentOptions.MidlineLeft;label.raycastTarget=false;
        return label;
    }
    TMP_Text Button(Transform parent,string text,Vector2 pos,Vector2 size,UnityEngine.Events.UnityAction action)
    {
        var rt=Box(parent,text,pos,size,new Color(.07f,.085f,.08f));
        var button=rt.gameObject.AddComponent<Button>();button.targetGraphic=rt.GetComponent<Image>();button.onClick.AddListener(action);
        var colors=button.colors;colors.highlightedColor=new Color(1,.55f,.35f);button.colors=colors;
        return Label(rt,text,Vector2.zero,size-new Vector2(24,0));
    }
    void BuildLauncher()
    {
        BuildCanvas(); nights.Clear();
        for(int n=1;n<=9;n++) {string scene=n==1?"Night1_MultiplayerTest":"Night "+n;if(Application.CanStreamedLevelBeLoaded(scene))nights.Add(scene);}
        if(!nights.Contains(selectedScene)) selectedScene=nights.Count>0?nights[0]:null;
        var launcher=Box(ui.transform,"Dev launch",Vector2.zero,new Vector2(470,112),new Color(.015f,.02f,.018f,.97f));
        launcher.anchorMin=launcher.anchorMax=launcher.pivot=Vector2.zero;launcher.anchoredPosition=new Vector2(70,24);
        Label(launcher,"DEVELOPER  //  SOLO OR HOSTED PARTY",new Vector2(0,32),new Vector2(438,24),14);
        selection=Button(launcher,"",new Vector2(-105,-12),new Vector2(220,44),()=>choices.SetActive(!choices.activeSelf));
        Button(launcher,"DEV PLAY",new Vector2(125,-12),new Vector2(210,44),()=>Launch(selectedScene));
        status=Label(launcher,"",new Vector2(0,-76),new Vector2(470,36),14);
        choices=Box(launcher,"Night dropdown",new Vector2(-105,65+nights.Count*23),new Vector2(220,nights.Count*46),Color.black).gameObject;
        for(int i=0;i<nights.Count;i++)
        {
            string scene=nights[i];
            Button(choices.transform,DisplayNight(scene),new Vector2(0,(nights.Count-1)*23-i*46),new Vector2(216,44),()=>{
                selectedScene=scene;
                selection.text=DisplayNight(scene)+"  v";
                choices.SetActive(false);
                Launch(scene);
            });
        }
        selection.text=selectedScene!=null?DisplayNight(selectedScene)+"  v":"NO NIGHTS";choices.SetActive(false);
    }
    string DisplayNight(string scene) => scene=="Night1_MultiplayerTest"?"NIGHT 1":scene.ToUpperInvariant();
    void Launch(string scene)
    {
        if(launching || string.IsNullOrEmpty(scene)) return;
        var net=NetworkManager.Singleton;
        if(net==null || net.NetworkConfig.PlayerPrefab==null) {status.text="Player rig is not ready yet.";return;}
        if(net.ShutdownInProgress) {status.text="Wait for the previous session to close.";return;}
        if(net.IsListening) { LaunchNetworkTest(scene); return; }
        if(nights.Count==0)return;
        playerPrefab=net.NetworkConfig.PlayerPrefab;
        Active=true;infiniteOxygen=true;ignoreMonsters=invincible=false;speedIndex=1;
        launching=true;
        Debug.Log("[Dev Play] Loading "+scene);
        SceneManager.LoadScene(scene,LoadSceneMode.Single);
    }
    void BuildTools()
    {
        BuildCanvas();
        Label(ui.transform,DisplayNight(SceneManager.GetActiveScene().name)+"  //  ESC: TOOLS",new Vector2(0,-500),new Vector2(480,30),16);
        panel=Box(ui.transform,"Developer tools",Vector2.zero,new Vector2(880,840),new Color(.012f,.018f,.016f,.98f)).gameObject;
        Label(panel.transform,"DEVELOPER TOOLS",new Vector2(0,325),new Vector2(800,55),34);
        Label(panel.transform,Online ? "PARTY TEST / PERSONAL TOGGLES / HOST CONTROLS WORLD" : "SOLO TEST / WORLD CONTINUES RUNNING",new Vector2(0,278),new Vector2(800,28),15);
        Box(panel.transform,"Red rule",new Vector2(0,250),new Vector2(800,2),Red);
        oxygenLabel=Button(panel.transform,"",new Vector2(-205,197),new Vector2(390,48),()=>{infiniteOxygen=!infiniteOxygen;Refresh();});
        speedLabel=Button(panel.transform,"",new Vector2(205,197),new Vector2(390,48),()=>{speedIndex=(speedIndex+1)%Speeds.Length;ApplySpeed();Refresh();});
        Button(panel.transform,"RETURN TO SPAWN",new Vector2(-205,137),new Vector2(390,48),()=>{if(player==null)return;var c=player.GetComponent<CharacterController>();bool enabled=c.enabled;c.enabled=false;player.transform.SetPositionAndRotation(spawn,facing);c.enabled=enabled;});
        Button(panel.transform,"RESET MONSTERS + NIGHT",new Vector2(205,137),new Vector2(390,48),()=>HostAction(RestartNight));
        ignoreLabel=Button(panel.transform,"",new Vector2(-205,81),new Vector2(390,42),()=>{ignoreMonsters=!ignoreMonsters;Refresh();});
        invincibleLabel=Button(panel.transform,"",new Vector2(205,81),new Vector2(390,42),()=>{invincible=!invincible;Refresh();});
        string[] names={"CLEAR WEATHER","DUST FRONT","STATIC STORM","CROSSWIND","METEOR SHOWER","DUST VORTEX"};
        for(int i=0;i<names.Length;i++){var kind=(NightWeather)i;Button(panel.transform,names[i],new Vector2(i%2==0?-205:205,35-(i/2)*60),new Vector2(390,48),()=>Weather(kind));}
        Button(panel.transform,"POWER OUTAGE",new Vector2(-205,-155),new Vector2(390,48),()=>HostAction(()=>PowerSystem.Instance?.TriggerWeatherOutage()));
        Button(panel.transform,"RESTORE POWER",new Vector2(205,-155),new Vector2(390,48),()=>HostAction(()=>PowerSystem.Instance?.RestorePower()));
        Button(panel.transform,"SOLAR FLARE",new Vector2(-205,-215),new Vector2(390,48),()=>{
            if(!CanControlWorld())return;
            var flare=FindFirstObjectByType<SolarFlareSystem>();
            if(flare!=null){flare.TriggerDevFlare();status.text=flare.IsFlareActive?"Solar flare active.":"Restore power before triggering a solar flare.";}
            else status.text="This night has no solar flare system.";
        });
        Button(panel.transform,"FLASHLIGHT ON",new Vector2(205,-215),new Vector2(390,48),()=>player?.GetComponent<OxygenSystem>()?.SetFlashlightEnabled(true));
        if (SceneManager.GetActiveScene().name=="Night 9")
            Button(panel.transform,"SKIP TO CHECKPOINT WALK",new Vector2(0,-273),new Vector2(800,40),()=>HostAction(()=>NightTimeManager.Instance?.DevCheckpoint()));
        else Button(panel.transform,"REPLAY HORIZON GIANT (NIGHT 4)",new Vector2(0,-273),new Vector2(800,40),()=>{
            if(!CanControlWorld())return;
            status.text=HorizonWalker.ReplayForDev()?"Giant crossing restarted beyond the north edge of the map.":"Available in Night 4 and 9 Dev Play.";
        });
        status=Label(panel.transform,"Weather spawns ahead of you. Go outside to see it.",new Vector2(0,-310),new Vector2(800,30),14);
        Button(panel.transform,"RESUME  [ESC]",new Vector2(-205,-350),new Vector2(390,52),()=>SetOpen(false));
        Button(panel.transform,Online ? "LEAVE SESSION" : "MAIN MENU",new Vector2(205,-350),new Vector2(390,52),LeaveTest);
        Refresh();SetOpen(false);
    }
    void Refresh(){oxygenLabel.text="INFINITE OXYGEN: "+(infiniteOxygen?"ON":"OFF");speedLabel.text="MOVE SPEED: "+Speeds[speedIndex]+"x";ignoreLabel.text="MONSTERS IGNORE ME: "+(ignoreMonsters?"ON":"OFF");invincibleLabel.text="INVINCIBLE: "+(ignoreMonsters?"ON (HIDDEN)":invincible?"ON":"OFF");PublishPersonalSettings();}
    void ApplySpeed(){if(player!=null){player.walkSpeed=walk*Speeds[speedIndex];player.sprintSpeed=sprint*Speeds[speedIndex];}}
    void Weather(NightWeather kind)
    {
        if(!CanControlWorld())return;
        var clock=NightTimeManager.Instance;if(clock==null||player==null)return;
        if(kind==NightWeather.None){clock.SetDevWeather(default);status.text="Weather cleared.";return;}
        Vector3 center=player.transform.position+player.transform.forward*43;
        float travel=kind==NightWeather.DustFront||kind==NightWeather.Tornado?45:0;
        clock.SetDevWeather(new WeatherSnapshot{Kind=kind,Start=NightTimeManager.WeatherGround(center-player.transform.right*travel),End=NightTimeManager.WeatherGround(center+player.transform.right*travel),StormFocus=center,StartsAt=clock.WeatherTime,EndsAt=clock.WeatherTime+42,Seed=UnityEngine.Random.Range(1,int.MaxValue)});
        status.text=kind+" triggered ahead of the player.";
    }
}
