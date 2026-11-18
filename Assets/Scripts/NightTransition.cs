using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.Netcode;
using Unity.Collections;
using TMPro;

// Persistent local curtain, coordinated with reliable host messages and black-screen acknowledgements.
public sealed class NightTransition : MonoBehaviour
{
    const string BeginMessage="NightCurtain.Begin",ReadyMessage="NightCurtain.Ready",RevealMessage="NightCurtain.Reveal",CancelMessage="NightCurtain.Cancel",MenuMessage="NightCurtain.Menu",PrepareMessage="NightCurtain.Prepare",ArrivedMessage="NightCurtain.Arrived";
    static NightTransition instance;
    public static bool BlocksGameplay => instance!=null&&instance.busy;
    public static bool IsNightScene(string scene)=>scene!=null&&scene.StartsWith("Night",StringComparison.OrdinalIgnoreCase);
    public static NightTransition Instance {get {Ensure();return instance;}}
    public static string NightTitle(string scene)=>IsNightScene(scene)?"NIGHT "+RadarWearRules.NightNumber(scene):"";
    public bool FullyBlack => curtain!=null&&curtain.color.a>=.999f;
    public string VisibleTitle => title!=null&&title.color.a>.01f?title.text:"";
    public int CompletedCovers {get;private set;}
    public int EightAmCards {get;private set;}
    public int NightCards {get;private set;}
    public bool AllPeersCovered {get;private set;}
    public bool AllPeersLoaded {get;private set;}
    readonly HashSet<ulong> arrived=new HashSet<ulong>();
    readonly List<ulong> arrivalRoster=new List<ulong>();
    bool awaitingArrival,arrivalSent;string arrivalScene="";float nextPrepare;
    double revealAt;
    const double MinimumNightLoadingSeconds=10;
    double loadingStarted=-1;
    RectTransform loadingSymbol;
    int preparedScene=-1;
    TerrainRockNavigation preparedNavigation;
    double stableSince,lastPreparationFrame;
    bool PrepareScene(string scene){
        var active=SceneManager.GetActiveScene();
        if(active.name!=scene)return false;
        if(preparedScene!=active.handle){
            preparedScene=active.handle;stableSince=lastPreparationFrame=Time.realtimeSinceStartupAsDouble;
            var network=NetworkManager.Singleton;
            // Enemy movement otherwise creates this surface only after BlocksGameplay clears.
            preparedNavigation=network==null||!network.IsListening||network.IsServer?TerrainRockNavigation.ForScene(active):null;
        }
        double now=Time.realtimeSinceStartupAsDouble;
        if(now-lastPreparationFrame>.5)stableSince=now;
        lastPreparationFrame=now;
        if(preparedNavigation!=null&&!preparedNavigation.Ready){stableSince=now;return false;}
        return now-stableSince>=1;
    }
    void ShowLoading(){if(loadingStarted<0)loadingStarted=Time.realtimeSinceStartupAsDouble;loadingSymbol.gameObject.SetActive(true);}
    void HideLoading(){loadingSymbol.gameObject.SetActive(false);loadingStarted=-1;}
    bool LoadingDelayComplete=>loadingStarted<0||Time.realtimeSinceStartupAsDouble-loadingStarted>=MinimumNightLoadingSeconds;
    Image curtain,cardPanel,cardAccent,cardRule;TMP_Text title,cardSubtitle,cardBody,cardFooter;Camera loadingCamera;NetworkManager manager;CustomMessagingManager messages;
    Coroutine animation;readonly HashSet<ulong> covered=new HashSet<ulong>();
    int token,nextToken;string expected="";bool busy,localCovered,readySent,showEight,wasOnline,revealing;float nextBroadcast,coverStarted;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]static void Ensure(){if(instance!=null)return;var root=new GameObject("Persistent Night Transition");DontDestroyOnLoad(root);instance=root.AddComponent<NightTransition>();}
    void Awake(){instance=this;Build();SceneManager.sceneLoaded+=SceneLoaded;}
    void Build(){
        // Keep a black rendering target alive between the outgoing scene camera
        // and the incoming owned player camera. No listener is attached here.
        var view=new GameObject("Transition black camera",typeof(Camera));view.transform.SetParent(transform,false);
        loadingCamera=view.GetComponent<Camera>();loadingCamera.clearFlags=CameraClearFlags.SolidColor;
        loadingCamera.backgroundColor=Color.black;loadingCamera.cullingMask=0;loadingCamera.depth=-100;
        loadingCamera.nearClipPlane=.01f;loadingCamera.farClipPlane=1;loadingCamera.enabled=false;
        var root=new GameObject("Transition Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));root.transform.SetParent(transform,false);
        var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32760;
        var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        var black=new GameObject("Black curtain",typeof(RectTransform),typeof(Image));black.transform.SetParent(root.transform,false);var rect=black.GetComponent<RectTransform>();rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;curtain=black.GetComponent<Image>();curtain.color=Color.clear;curtain.raycastTarget=false;
        var panel=new GameObject("Detailed night briefing",typeof(RectTransform),typeof(Image),typeof(Outline));panel.transform.SetParent(root.transform,false);
        var panelRect=panel.GetComponent<RectTransform>();panelRect.anchorMin=new Vector2(.12f,.16f);panelRect.anchorMax=new Vector2(.88f,.84f);panelRect.offsetMin=panelRect.offsetMax=Vector2.zero;
        cardPanel=panel.GetComponent<Image>();cardPanel.color=new Color(.015f,.025f,.035f,0);cardPanel.raycastTarget=false;
        var outline=panel.GetComponent<Outline>();outline.effectColor=new Color(.35f,.8f,.86f,0);outline.effectDistance=new Vector2(2,-2);
        var accentObject=new GameObject("Briefing accent",typeof(RectTransform),typeof(Image));accentObject.transform.SetParent(panel.transform,false);var accentRect=accentObject.GetComponent<RectTransform>();accentRect.anchorMin=new Vector2(0,.985f);accentRect.anchorMax=Vector2.one;accentRect.offsetMin=accentRect.offsetMax=Vector2.zero;cardAccent=accentObject.GetComponent<Image>();cardAccent.color=new Color(.35f,.8f,.86f,0);
        var text=new GameObject("Centered night card",typeof(RectTransform),typeof(TextMeshProUGUI));text.transform.SetParent(panel.transform,false);var tr=text.GetComponent<RectTransform>();tr.anchorMin=new Vector2(.08f,.62f);tr.anchorMax=new Vector2(.92f,.9f);tr.offsetMin=tr.offsetMax=Vector2.zero;
        title=text.GetComponent<TextMeshProUGUI>();title.font=TMP_Settings.defaultFontAsset;title.fontSize=82;title.fontStyle=FontStyles.Bold;title.characterSpacing=8;title.alignment=TextAlignmentOptions.Center;title.color=Color.clear;title.raycastTarget=false;
        cardSubtitle=CreateCardText(panel.transform,"Briefing subtitle",new Vector2(.08f,.53f),new Vector2(.92f,.64f),23,TextAlignmentOptions.Center);
        cardBody=CreateCardText(panel.transform,"Briefing body",new Vector2(.14f,.29f),new Vector2(.86f,.51f),27,TextAlignmentOptions.Center);
        cardRule=CreateCardRule(panel.transform,new Vector2(.2f,.22f),new Vector2(.8f,.225f));
        cardFooter=CreateCardText(panel.transform,"Briefing footer",new Vector2(.08f,.08f),new Vector2(.92f,.2f),16,TextAlignmentOptions.Center);
        BuildLoadingSymbol(root.transform);
    }
    TMP_Text CreateCardText(Transform parent,string name,Vector2 min,Vector2 max,float size,TextAlignmentOptions alignment){
        var go=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);var rect=go.GetComponent<RectTransform>();rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=rect.offsetMax=Vector2.zero;var text=go.GetComponent<TextMeshProUGUI>();text.font=TMP_Settings.defaultFontAsset;text.fontSize=size;text.alignment=alignment;text.color=Color.clear;text.enableWordWrapping=true;text.raycastTarget=false;return text;
    }
    Image CreateCardRule(Transform parent,Vector2 min,Vector2 max){var go=new GameObject("Briefing divider",typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);var rect=go.GetComponent<RectTransform>();rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=rect.offsetMax=Vector2.zero;var image=go.GetComponent<Image>();image.color=Color.clear;image.raycastTarget=false;return image;}
    void BuildLoadingSymbol(Transform parent){
        var root=new GameObject("Loading symbol",typeof(RectTransform));root.transform.SetParent(parent,false);
        loadingSymbol=root.GetComponent<RectTransform>();loadingSymbol.anchorMin=loadingSymbol.anchorMax=new Vector2(.5f,.18f);loadingSymbol.sizeDelta=new Vector2(64,64);
        for(int i=0;i<8;i++){
            var dot=new GameObject("Loading dot",typeof(RectTransform),typeof(Image));dot.transform.SetParent(root.transform,false);
            var rect=dot.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(7,7);float angle=i*Mathf.PI/4;rect.anchoredPosition=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*24;
            var image=dot.GetComponent<Image>();image.color=new Color(1,1,1,.2f+.8f*i/7);image.raycastTarget=false;
        }
        root.SetActive(false);
    }
    void Bind(){
        var current=NetworkManager.Singleton;
        if(current==null||!current.IsListening||current.CustomMessagingManager==null)return;
        if(messages==current.CustomMessagingManager)return;
        Unbind();token=nextToken=0;readySent=false;covered.Clear();manager=current;messages=current.CustomMessagingManager;
        messages.RegisterNamedMessageHandler(BeginMessage,OnBegin);messages.RegisterNamedMessageHandler(ReadyMessage,OnReady);messages.RegisterNamedMessageHandler(RevealMessage,OnReveal);messages.RegisterNamedMessageHandler(CancelMessage,OnCancel);messages.RegisterNamedMessageHandler(MenuMessage,OnMenu);messages.RegisterNamedMessageHandler(PrepareMessage,OnPrepare);messages.RegisterNamedMessageHandler(ArrivedMessage,OnArrived);wasOnline=true;
    }
    void Unbind(){if(messages!=null){messages.UnregisterNamedMessageHandler(BeginMessage);messages.UnregisterNamedMessageHandler(ReadyMessage);messages.UnregisterNamedMessageHandler(RevealMessage);messages.UnregisterNamedMessageHandler(CancelMessage);messages.UnregisterNamedMessageHandler(MenuMessage);messages.UnregisterNamedMessageHandler(PrepareMessage);messages.UnregisterNamedMessageHandler(ArrivedMessage);}messages=null;manager=null;}
    void Update(){
        Bind();
        if(loadingSymbol.gameObject.activeSelf)loadingSymbol.Rotate(0,0,-180*Time.unscaledDeltaTime);
        if(wasOnline&&(manager==null||!manager.IsListening)){
            wasOnline=false;Unbind();if(expected!="MainMenu")CancelLocal();
        }
        if(messages!=null&&localCovered&&!readySent){SendReady();}
        TickArrival();
    }
    void LateUpdate(){if(loadingCamera!=null)loadingCamera.enabled=busy||(curtain!=null&&curtain.color.a>0);}
    void SceneLoaded(Scene scene,LoadSceneMode mode){
        if(mode!=LoadSceneMode.Single)return;
        if(IsNightScene(scene.name)&&(!string.IsNullOrEmpty(expected)||scene.path.StartsWith("Assets/Scenes/",StringComparison.Ordinal))){
            busy=true;SetBlack(1);SetTitle("",0);
            // Count the visible hold after scene activation, not during the blocking load.
            loadingStarted=Time.realtimeSinceStartupAsDouble;preparedScene=-1;ShowLoading();
            // A direct/offline Play also gets the correct night number.
            if(string.IsNullOrEmpty(expected)){expected=scene.name;BeginReveal(scene.name);}
        }else if(scene.name=="MainMenu"){
            if(busy||FullyBlack)BeginReveal(scene.name);else CancelLocal();
        }
    }
    void SetBlack(float alpha){curtain.color=new Color(0,0,0,alpha);curtain.raycastTarget=alpha>0||busy;}
    void SetTitle(string value,float alpha){
        title.text=value;title.color=new Color(1,1,1,alpha);
        bool night=alpha>.01f&&value.StartsWith("NIGHT ",StringComparison.OrdinalIgnoreCase);
        string briefingScene=expected;
        if(string.IsNullOrEmpty(briefingScene)&&night) briefingScene="Night "+value.Substring(6).Trim();
        var briefing=GetNightBriefing(briefingScene);
        cardPanel.color=new Color(.015f,.025f,.035f,night ? .94f : 0f);
        cardAccent.color=new Color(.35f,.8f,.86f,night ? 1f : 0f);cardRule.color=new Color(.35f,.8f,.86f,night ? .5f : 0f);
        var outline=cardPanel.GetComponent<Outline>();if(outline!=null)outline.effectColor=new Color(.35f,.8f,.86f,night ? .65f : 0f);
        cardSubtitle.text=night?briefing.subtitle:"";cardBody.text=night?briefing.body:"";cardFooter.text=night?briefing.footer:"";
        cardSubtitle.color=new Color(.55f,.9f,.92f,night?1:0);cardBody.color=new Color(.9f,.94f,.93f,night?1:0);cardFooter.color=new Color(.55f,.65f,.68f,night?1:0);
    }
    struct NightBriefingData{public string subtitle,body,footer;public NightBriefingData(string subtitle,string body,string footer){this.subtitle=subtitle;this.body=body;this.footer=footer;}}
    static NightBriefingData GetNightBriefing(string scene){
        int number=RadarWearRules.NightNumber(scene);
        switch(number){
            case 1:return new NightBriefingData("DUST BASIN  /  OUTPOST RED SAND","SECURE THE PERIMETER\nKeep the beacon online, survey the surface, and bring the crew home before first light.","THREAT LEVEL  UNCONFIRMED     VISIBILITY  LOW     WATCH  22:00 - 08:00");
            case 2:return new NightBriefingData("SUBSURFACE ACCESS  /  POWER STATION","TRACE THE BLACKOUT\nThe station is losing power again. Restore the grid, watch the dark corridors, and trust no empty signal.","THREAT LEVEL  ELEVATED     POWER  UNSTABLE     WATCH  22:00 - 08:00");
            case 3:return new NightBriefingData("DEEP DESERT  /  BLIND ZONE","DO NOT TRUST THE SILENCE\nThe perimeter is open and something is listening. Keep moving, keep the PA close, and never stand alone.","THREAT LEVEL  SEVERE     RADIO  UNRELIABLE     WATCH  22:00 - 08:00");
            case 4:return new NightBriefingData("OLD BUNKER  /  COMMS LEVEL","HOLD THE LINE\nThe bunker is no longer quiet. Split the work, conserve the radar, and survive the voices beyond the walls.","THREAT LEVEL  CRITICAL     COMMS  COMPROMISED     WATCH  22:00 - 08:00");
            case 5:return new NightBriefingData("RED SAND  /  FINAL WATCH","MAKE IT TO FIRST LIGHT\nEvery system is degrading. Finish the watch, stay together, and do not let the dark choose who remains.","THREAT LEVEL  EXTREME     RESERVES  LIMITED     WATCH  22:00 - 08:00");
            default:return new NightBriefingData("SURFACE OPERATIONS  /  RED SAND","HOLD THE NIGHT\nKeep the crew together, protect the station, and make it to first light.","THREAT LEVEL  UNKNOWN     WATCH  22:00 - 08:00");
        }
    }
    IEnumerator Fade(float from,float to,float seconds){float elapsed=0;while(elapsed<seconds){elapsed+=Time.unscaledDeltaTime;SetBlack(Mathf.Lerp(from,to,Mathf.Clamp01(elapsed/seconds)));yield return null;}SetBlack(to);}
    void StartCover(int id,string scene,bool eight){
        if(token==id&&busy){if(localCovered)SendReady();return;}
        if(animation!=null)StopCoroutine(animation);
        preparedScene=-1;preparedNavigation=null;HideLoading();token=id;expected=scene;showEight=eight;busy=true;localCovered=readySent=revealing=false;AllPeersCovered=false;ResetArrival();coverStarted=Time.realtimeSinceStartup;
        animation=StartCoroutine(Cover());
    }
    IEnumerator Cover(){
        SetTitle("",0);yield return Fade(curtain.color.a,1,.8f);
        if(showEight){EightAmCards++;SetTitle("8 AM",1);yield return new WaitForSecondsRealtime(1.25f);float elapsed=0;while(elapsed<.35f){elapsed+=Time.unscaledDeltaTime;SetTitle("8 AM",1-Mathf.Clamp01(elapsed/.35f));yield return null;}}
        SetTitle("",0);if(IsNightScene(expected))ShowLoading();
        // Present the loading symbol before allowing the scene load to block rendering.
        yield return null;yield return null;
        yield return new WaitForSecondsRealtime(.4f);
        localCovered=true;CompletedCovers++;SendReady();animation=null;
    }
    public IEnumerator CoverForLoad(string scene,bool eightAm){
        Bind();covered.Clear();nextToken=Mathf.Max(nextToken,token)+1;StartCover(nextToken,scene,eightAm);
        nextBroadcast=0;
        if(manager!=null&&manager.IsServer){
            while(manager!=null&&manager.IsListening){
                if(Time.realtimeSinceStartup>=nextBroadcast){nextBroadcast=Time.realtimeSinceStartup+.4f;BroadcastBegin();}
                bool all=localCovered;
                foreach(var id in manager.ConnectedClientsIds)if(!covered.Contains(id))all=false;
                if(all){AllPeersCovered=true;break;}
                if(Time.realtimeSinceStartup-coverStarted>Networking.NetworkLoadingSettings.TransitionTimeoutSeconds){
                    foreach(var id in new List<ulong>(manager.ConnectedClientsIds))if(id!=manager.LocalClientId&&!covered.Contains(id)){Debug.LogWarning($"[NightTransition] Client {id} did not acknowledge transition to {expected} within {Networking.NetworkLoadingSettings.TransitionTimeoutSeconds}s.");manager.DisconnectClient(id,"Transition acknowledgement timed out.");}
                    if(localCovered){AllPeersCovered=true;break;}
                }
                yield return null;
            }
        }else while(busy&&!localCovered)yield return null;
    }
    void BroadcastBegin(){if(messages==null||!manager.IsServer)return;using(var writer=new FastBufferWriter(512,Allocator.Temp)){writer.WriteValueSafe(token);writer.WriteValueSafe(expected);writer.WriteValueSafe(showEight);foreach(var id in manager.ConnectedClientsIds)if(id!=manager.LocalClientId)messages.SendNamedMessage(BeginMessage,id,writer,NetworkDelivery.ReliableSequenced);}}
    void OnBegin(ulong sender,FastBufferReader reader){if(manager==null||manager.IsServer||sender!=NetworkManager.ServerClientId)return;reader.ReadValueSafe(out int id);reader.ReadValueSafe(out string scene);reader.ReadValueSafe(out bool eight);if(id<token)return;StartCover(id,scene,eight);}
    void SendReady(){
        if(!localCovered||manager==null||!manager.IsListening||messages==null)return;
        readySent=true;
        if(manager.IsServer){covered.Add(manager.LocalClientId);return;}
        using(var writer=new FastBufferWriter(4,Allocator.Temp)){writer.WriteValueSafe(token);messages.SendNamedMessage(ReadyMessage,NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableSequenced);}
    }
    void OnReady(ulong sender,FastBufferReader reader){if(manager==null||!manager.IsServer||!manager.ConnectedClients.ContainsKey(sender))return;reader.ReadValueSafe(out int id);if(id==token&&busy)covered.Add(sender);}
    void ResetArrival(){awaitingArrival=arrivalSent=false;arrivalScene="";arrivalRoster.Clear();arrived.Clear();AllPeersLoaded=false;revealAt=0;}
    public bool LocalSceneReady(string scene){
        if(SceneManager.GetActiveScene().name!=scene)return false;
        if(!PrepareScene(scene))return false;
        var nm=NetworkManager.Singleton;
        if(nm==null||!nm.IsListening)return FindFirstObjectByType<PlayerController>()?.PresentationReady==true;
        var clock=NightTimeManager.Instance;
        if(clock==null||!clock.IsSpawned||nm.LocalClient?.PlayerObject==null)return false;
        foreach(var owner in arrivalRoster){
            bool found=false;
            foreach(var obj in nm.SpawnManager.SpawnedObjectsList){
                if(obj==null||!obj.IsPlayerObject||obj.OwnerClientId!=owner||!obj.IsSpawned)continue;
                var life=obj.GetComponent<NetworkOxygenState>();var movement=obj.GetComponent<NetworkPlayerMovementState>();
                if(life==null||!life.IsSpawned||movement==null||!movement.IsSpawned)return false;
                if(!life.IsDead.Value&&obj.GetComponent<PlayerController>()?.PresentationReady!=true)return false;
                found=true;break;
            }
            if(!found)return false;
        }
        var local=nm.LocalClient.PlayerObject;
        if(!local.IsSpawned)return false;
        if(local.GetComponent<NetworkOxygenState>()?.IsDead.Value==true)
            return local.GetComponent<PlayerDeathSpectator>()?.IsSpectating==true;
        var player=local.GetComponent<PlayerController>();
        if(player==null||!player.PresentationReady||player.playerCamera==null)return false;
        var camera=player.playerCamera.GetComponent<Camera>();var listener=player.playerCamera.GetComponent<AudioListener>();
        return camera!=null&&camera.isActiveAndEnabled&&listener!=null&&listener.isActiveAndEnabled;
    }
    public void ReleaseAfterLoad(string scene){
        Bind();
        if(manager==null||!manager.IsListening){BeginReveal(scene);return;}
        if(!manager.IsServer||!busy||expected!=scene||awaitingArrival||revealing)return;
        ResetArrival();awaitingArrival=true;arrivalScene=scene;nextPrepare=0;
    }
    void SetRoster(List<ulong> roster){
        roster.Sort();bool changed=roster.Count!=arrivalRoster.Count;
        if(!changed)for(int i=0;i<roster.Count;i++)if(roster[i]!=arrivalRoster[i]){changed=true;break;}
        if(!changed)return;
        arrivalRoster.Clear();arrivalRoster.AddRange(roster);arrivalSent=false;arrived.Clear();
    }
    void BroadcastPrepare(){
        using(var writer=new FastBufferWriter(1024,Allocator.Temp)){
            writer.WriteValueSafe(token);writer.WriteValueSafe(arrivalScene);writer.WriteValueSafe(arrivalRoster.Count);
            foreach(var owner in arrivalRoster)writer.WriteValueSafe(owner);
            foreach(var id in manager.ConnectedClientsIds)if(id!=manager.LocalClientId)messages.SendNamedMessage(PrepareMessage,id,writer,NetworkDelivery.ReliableSequenced);
        }
    }
    void OnPrepare(ulong sender,FastBufferReader reader){
        if(manager==null||manager.IsServer||sender!=NetworkManager.ServerClientId)return;
        reader.ReadValueSafe(out int id);reader.ReadValueSafe(out string scene);reader.ReadValueSafe(out int count);
        if(id!=token||!busy||revealing||expected!=scene||count<1||count>64)return;
        var roster=new List<ulong>();for(int i=0;i<count;i++){reader.ReadValueSafe(out ulong owner);roster.Add(owner);}
        arrivalScene=scene;awaitingArrival=true;SetRoster(roster);
    }
    void OnArrived(ulong sender,FastBufferReader reader){
        if(manager==null||!manager.IsServer||!awaitingArrival||!manager.ConnectedClients.ContainsKey(sender))return;
        reader.ReadValueSafe(out int id);reader.ReadValueSafe(out string scene);
        if(id==token&&scene==arrivalScene&&arrivalRoster.Contains(sender))arrived.Add(sender);
    }
    void TickArrival(){
        if(!awaitingArrival||manager==null||!manager.IsListening||messages==null)return;
        if(manager.IsServer){
            SetRoster(new List<ulong>(manager.ConnectedClientsIds));
            if(Time.realtimeSinceStartup>=nextPrepare){nextPrepare=Time.realtimeSinceStartup+.4f;BroadcastPrepare();}
        }
        if(!arrivalSent&&LocalSceneReady(arrivalScene)&&LoadingDelayComplete){
            arrivalSent=true;
            if(manager.IsServer)arrived.Add(manager.LocalClientId);
            else using(var writer=new FastBufferWriter(256,Allocator.Temp)){writer.WriteValueSafe(token);writer.WriteValueSafe(arrivalScene);messages.SendNamedMessage(ArrivedMessage,NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableSequenced);}
        }
        if(!manager.IsServer||arrivalRoster.Count==0)return;
        foreach(var owner in arrivalRoster)if(!arrived.Contains(owner))return;
        AllPeersLoaded=true;awaitingArrival=false;revealAt=manager.ServerTime.Time+.4;
        using(var writer=new FastBufferWriter(256,Allocator.Temp)){writer.WriteValueSafe(token);writer.WriteValueSafe(arrivalScene);writer.WriteValueSafe(revealAt);foreach(var id in manager.ConnectedClientsIds)if(id!=manager.LocalClientId)messages.SendNamedMessage(RevealMessage,id,writer,NetworkDelivery.ReliableSequenced);}
        BeginReveal(arrivalScene);
    }
    void OnReveal(ulong sender,FastBufferReader reader){
        if(sender!=NetworkManager.ServerClientId||manager==null||manager.IsServer)return;
        reader.ReadValueSafe(out int id);reader.ReadValueSafe(out string scene);reader.ReadValueSafe(out double time);
        if(id!=token||!busy||expected!=scene||!arrivalSent)return;
        awaitingArrival=false;AllPeersLoaded=true;revealAt=time;BeginReveal(scene);
    }
    void BeginReveal(string scene){if(revealing)return;if(animation!=null)StopCoroutine(animation);revealing=true;busy=true;animation=StartCoroutine(Reveal(scene));}
    IEnumerator Reveal(string scene){
        SetBlack(1);SetTitle("",0);
        while(SceneManager.GetActiveScene().name!=scene)yield return null;
        bool night=IsNightScene(scene);
        if(night){
            while(true){
                var nm=NetworkManager.Singleton;var clock=NightTimeManager.Instance;
                bool online=nm!=null&&nm.IsListening;
                bool ready=LocalSceneReady(scene);
                if(ready)break;yield return null;
            }
            bool scheduled=revealAt>0&&NetworkManager.Singleton!=null&&NetworkManager.Singleton.IsListening;
            if(scheduled)while(NetworkManager.Singleton.ServerTime.Time<revealAt)yield return null;
            while(!LoadingDelayComplete)yield return null;
            HideLoading();SetTitle(NightTitle(scene),1);NightCards++;
            if(scheduled)while(NetworkManager.Singleton.ServerTime.Time<revealAt+1.25)yield return null;
            else yield return new WaitForSecondsRealtime(1.25f);
            SetTitle("",0);
        }else yield return new WaitForSecondsRealtime(.2f);
        if(revealAt>0&&NetworkManager.Singleton!=null&&NetworkManager.Singleton.IsListening){
            while(NetworkManager.Singleton.ServerTime.Time<revealAt+2){SetBlack(1-Mathf.Clamp01((float)(NetworkManager.Singleton.ServerTime.Time-revealAt-1.25)/.75f));yield return null;}SetBlack(0);
        }else yield return Fade(1,0,.75f);
        SetTitle("",0);busy=false;localCovered=false;expected="";revealing=false;animation=null;curtain.raycastTarget=false;
    }
    public void Cancel(){if(manager!=null&&manager.IsServer&&messages!=null)using(var writer=new FastBufferWriter(4,Allocator.Temp)){writer.WriteValueSafe(token);foreach(var id in manager.ConnectedClientsIds)if(id!=manager.LocalClientId)messages.SendNamedMessage(CancelMessage,id,writer,NetworkDelivery.ReliableSequenced);}CancelLocal();}
    void OnCancel(ulong sender,FastBufferReader reader){if(sender!=NetworkManager.ServerClientId)return;reader.ReadValueSafe(out int id);if(id==token)CancelLocal();}
    void CancelLocal(){if(animation!=null)StopCoroutine(animation);animation=null;busy=localCovered=revealing=false;ResetArrival();expected="";preparedScene=-1;preparedNavigation=null;HideLoading();SetTitle("",0);SetBlack(0);}
    public void ReturnPartyToMenu(){
        if(manager!=null&&manager.IsServer&&messages!=null)using(var writer=new FastBufferWriter(4,Allocator.Temp)){writer.WriteValueSafe(token);foreach(var id in manager.ConnectedClientsIds)if(id!=manager.LocalClientId)messages.SendNamedMessage(MenuMessage,id,writer,NetworkDelivery.ReliableSequenced);}
        StartCoroutine(ReturnLocal());
    }
    void OnMenu(ulong sender,FastBufferReader reader){if(sender!=NetworkManager.ServerClientId)return;reader.ReadValueSafe(out int id);if(id==token)StartCoroutine(ReturnLocal());}
    IEnumerator ReturnLocal(){expected="MainMenu";SetBlack(1);SetTitle("",0);yield return new WaitForSecondsRealtime(.2f);var relay=FindFirstObjectByType<Networking.RelayPartyManager>();if(relay!=null){relay.ReturnToMainMenuAfterMatch();yield break;}var nm=NetworkManager.Singleton;if(nm!=null&&nm.IsListening)nm.Shutdown();while(nm!=null&&nm.ShutdownInProgress)yield return null;SceneManager.LoadScene("MainMenu");}
    public IEnumerator CompleteOffline(string scene,bool eight){yield return CoverForLoad(scene,eight);SceneManager.LoadScene(scene);BeginReveal(scene);}
    void OnDestroy(){SceneManager.sceneLoaded-=SceneLoaded;Unbind();if(instance==this)instance=null;}
}
