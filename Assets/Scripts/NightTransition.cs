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
    public static bool BlocksGameplay => (instance!=null&&instance.busy) ||
        (NightTimeManager.Instance != null && NightTimeManager.Instance.CoinIntermissionActive);
    internal string OfflineStockpileDestination { get; set; }
    internal DrillSnapshot OfflineStockpile { get; set; }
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
    const double NightCardSeconds=6.3; // 1.2s entrance, 4.5s hold, .6s exit.
    const double BlackArrivalSeconds=.25;
    bool showNightCard=true;
    CanvasGroup chapterGroup;RectTransform chapterRect;TMP_Text chapterSubtitle;
    Texture2D sandTexture;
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
    Image curtain,cardPanel,cardAccent,cardRule;TMP_Text title;Camera loadingCamera;NetworkManager manager;CustomMessagingManager messages;
    Coroutine animation;readonly HashSet<ulong> covered=new HashSet<ulong>();
    bool hasLoadedScene;
    int token,nextToken;string expected="";bool busy,localCovered,readySent,showEight,wasOnline,revealing;float nextBroadcast,coverStarted;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InitializeCurtain(){Ensure();instance.SetBlack(1);}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void HandleInitialScene(){if(instance!=null&&!instance.hasLoadedScene)instance.SceneLoaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    static void Ensure(){if(instance!=null)return;var root=new GameObject("Persistent Night Transition");DontDestroyOnLoad(root);instance=root.AddComponent<NightTransition>();}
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
        var panelRect=panel.GetComponent<RectTransform>();panelRect.anchorMin=new Vector2(.25f,.35f);panelRect.anchorMax=new Vector2(.75f,.65f);panelRect.offsetMin=panelRect.offsetMax=Vector2.zero;
        cardPanel=panel.GetComponent<Image>();cardPanel.color=new Color(.02f,.008f,.006f,0);cardPanel.raycastTarget=false;
        var outline=panel.GetComponent<Outline>();outline.effectColor=new Color(.65f,.1f,.08f,0);outline.effectDistance=new Vector2(2,-2);
        var accentObject=new GameObject("Briefing accent",typeof(RectTransform),typeof(Image));accentObject.transform.SetParent(panel.transform,false);var accentRect=accentObject.GetComponent<RectTransform>();accentRect.anchorMin=new Vector2(0,.985f);accentRect.anchorMax=Vector2.one;accentRect.offsetMin=accentRect.offsetMax=Vector2.zero;cardAccent=accentObject.GetComponent<Image>();cardAccent.color=new Color(.65f,.1f,.08f,0);
        var text=new GameObject("Centered night card",typeof(RectTransform),typeof(TextMeshProUGUI));text.transform.SetParent(panel.transform,false);var tr=text.GetComponent<RectTransform>();tr.anchorMin=new Vector2(.04f,.18f);tr.anchorMax=new Vector2(.96f,.82f);tr.offsetMin=tr.offsetMax=Vector2.zero;
        title=text.GetComponent<TextMeshProUGUI>();title.font=TMP_Settings.defaultFontAsset;title.fontSize=78;title.fontStyle=FontStyles.Bold;title.characterSpacing=5;title.alignment=TextAlignmentOptions.Center;title.color=Color.clear;title.raycastTarget=false;
        cardRule=CreateCardRule(panel.transform,new Vector2(.16f,.015f),new Vector2(.84f,.025f));
        BuildChapterDesign(panel.transform);
        BuildLoadingSymbol(root.transform);
    }
    void BuildChapterDesign(Transform panel){
        chapterRect=(RectTransform)panel;chapterRect.anchorMin=new Vector2(.18f,.29f);chapterRect.anchorMax=new Vector2(.82f,.71f);
        chapterGroup=panel.gameObject.AddComponent<CanvasGroup>();chapterGroup.alpha=0;chapterGroup.blocksRaycasts=false;chapterGroup.interactable=false;
        Destroy(panel.GetComponent<Outline>());
        cardPanel.color=Color.clear;
        var grain=new GameObject("Faint Martian sand",typeof(RectTransform),typeof(RawImage));grain.transform.SetParent(panel,false);
        var gr=grain.GetComponent<RectTransform>();gr.anchorMin=Vector2.zero;gr.anchorMax=Vector2.one;gr.offsetMin=gr.offsetMax=Vector2.zero;
        sandTexture=new Texture2D(256,128,TextureFormat.RGBA32,false);sandTexture.name="Chapter sand grain";sandTexture.wrapMode=TextureWrapMode.Clamp;
        var pixels=new Color[256*128];
        for(int y=0;y<128;y++)for(int x=0;x<256;x++){
            float edge=Mathf.Sin(x/255f*Mathf.PI)*Mathf.Sin(y/127f*Mathf.PI);
            float dune=Mathf.PerlinNoise(x*.025f,y*.045f);float speck=((x*73856093u ^ y*19349663u)%1000)/1000f;
            pixels[y*256+x]=new Color(.6f,.16f,.065f,edge*(.035f+dune*.10f+speck*.035f));
        }
        sandTexture.SetPixels(pixels);sandTexture.Apply(false,true);var raw=grain.GetComponent<RawImage>();raw.texture=sandTexture;raw.raycastTarget=false;
        grain.transform.SetAsFirstSibling();
        var font=Resources.Load<TMP_FontAsset>("Fonts & Materials/Anton SDF");if(font!=null)title.font=font;
        title.fontSize=116;title.fontStyle=FontStyles.Normal;title.characterSpacing=7;
        var titleRect=title.rectTransform;titleRect.anchorMin=new Vector2(.08f,.32f);titleRect.anchorMax=new Vector2(.92f,.75f);
        chapterSubtitle=ChapterLabel(panel,"SURFACE OPERATIONS // DUST BASIN",new Vector2(.1f,.22f),new Vector2(.9f,.30f),18,new Color(.65f,.64f,.59f));
        ChapterLabel(panel,"R E D  S A N D   /   S U R F A C E  W A T C H",new Vector2(.06f,.87f),new Vector2(.94f,.94f),13,new Color(.47f,.51f,.51f));
        ChapterLabel(panel,"N E X O R A",new Vector2(.06f,.05f),new Vector2(.94f,.12f),12,new Color(.47f,.51f,.51f));
        SetRule(cardAccent,new Vector2(.06f,.82f),new Vector2(.94f,.824f),new Color(.34f,.36f,.35f));
        SetRule(cardRule,new Vector2(.06f,.17f),new Vector2(.94f,.174f),new Color(.34f,.36f,.35f));
        for(int x=0;x<2;x++)for(int y=0;y<2;y++){
            float left=x==0?0:.96f,bottom=y==0?0:.995f;
            SetRule(CreateCardRule(panel,Vector2.zero,Vector2.one),new Vector2(left,bottom),new Vector2(left+.04f,bottom+.005f),new Color(.8f,.22f,.10f));
            left=x==0?0:.998f;bottom=y==0?0:.90f;
            SetRule(CreateCardRule(panel,Vector2.zero,Vector2.one),new Vector2(left,bottom),new Vector2(left+.002f,bottom+.10f),new Color(.8f,.22f,.10f));
        }
    }
    static void SetRule(Image image,Vector2 min,Vector2 max,Color color){image.rectTransform.anchorMin=min;image.rectTransform.anchorMax=max;image.color=color;image.raycastTarget=false;}
    TMP_Text ChapterLabel(Transform parent,string value,Vector2 min,Vector2 max,float size,Color color){
        var go=new GameObject("Chapter label",typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);
        var text=go.GetComponent<TextMeshProUGUI>();text.rectTransform.anchorMin=min;text.rectTransform.anchorMax=max;text.rectTransform.offsetMin=text.rectTransform.offsetMax=Vector2.zero;
        text.font=TMP_Settings.defaultFontAsset;text.text=value;text.fontSize=size;text.characterSpacing=2;text.alignment=TextAlignmentOptions.Center;text.color=color;text.raycastTarget=false;return text;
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
        bool firstScene=!hasLoadedScene;
        hasLoadedScene=true;
        if(IsNightScene(scene.name)&&(!string.IsNullOrEmpty(expected)||scene.path.StartsWith("Assets/Scenes/",StringComparison.Ordinal))){
            busy=true;SetBlack(1);SetTitle("",0);
            // Count the visible hold after scene activation, not during the blocking load.
            loadingStarted=Time.realtimeSinceStartupAsDouble;preparedScene=-1;ShowLoading();
            // A direct/offline Play also gets the correct night number.
            if(string.IsNullOrEmpty(expected)){showNightCard=true;expected=scene.name;BeginReveal(scene.name);}
        }else if(scene.name=="MainMenu"){
            bool needsReveal=firstScene||busy||FullyBlack;
            CancelLocal();
            if(needsReveal)BeginReveal(scene.name,firstScene ? 1.25f : .75f);
        }else if(firstScene)CancelLocal();
    }
    void SetBlack(float alpha){curtain.color=new Color(0,0,0,alpha);curtain.raycastTarget=alpha>0||busy;}
    void SetTitle(string value,float alpha){
        title.text=value;title.color=new Color(.95f,.92f,.84f,alpha);
        bool night=alpha>.01f&&value.StartsWith("NIGHT ",StringComparison.OrdinalIgnoreCase);
        chapterGroup.alpha=night?alpha:0;
        // The dawn title uses the same text object without the chapter decoration.
        title.canvasRenderer.SetAlpha(1);
        if(!night&&alpha>0)chapterGroup.alpha=alpha;
        chapterSubtitle.gameObject.SetActive(night);
        for(int i=0;i<chapterRect.childCount;i++)if(chapterRect.GetChild(i)!=title.transform)chapterRect.GetChild(i).gameObject.SetActive(night);
        title.color=new Color(.95f,.92f,.84f,alpha>0?1:0);
    }
    IEnumerator Fade(float from,float to,float seconds){float elapsed=0;while(elapsed<seconds){elapsed+=Time.unscaledDeltaTime;SetBlack(Mathf.Lerp(from,to,Mathf.Clamp01(elapsed/seconds)));yield return null;}SetBlack(to);}
    void StartCover(int id,string scene,bool eight,bool nightCard){
        if(token==id&&busy){if(localCovered)SendReady();return;}
        if(animation!=null)StopCoroutine(animation);
        preparedScene=-1;preparedNavigation=null;HideLoading();token=id;expected=scene;showEight=eight;showNightCard=nightCard;busy=true;localCovered=readySent=revealing=false;AllPeersCovered=false;ResetArrival();coverStarted=Time.realtimeSinceStartup;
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
    public IEnumerator CoverForLoad(string scene,bool eightAm,bool nightCard=true){
        Bind();covered.Clear();nextToken=Mathf.Max(nextToken,token)+1;StartCover(nextToken,scene,eightAm,nightCard);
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
    void BroadcastBegin(){if(messages==null||!manager.IsServer)return;using(var writer=new FastBufferWriter(512,Allocator.Temp)){writer.WriteValueSafe(token);writer.WriteValueSafe(expected);writer.WriteValueSafe(showEight);writer.WriteValueSafe(showNightCard);foreach(var id in manager.ConnectedClientsIds)if(id!=manager.LocalClientId)messages.SendNamedMessage(BeginMessage,id,writer,NetworkDelivery.ReliableSequenced);}}
    void OnBegin(ulong sender,FastBufferReader reader){if(manager==null||manager.IsServer||sender!=NetworkManager.ServerClientId)return;reader.ReadValueSafe(out int id);reader.ReadValueSafe(out string scene);reader.ReadValueSafe(out bool eight);reader.ReadValueSafe(out bool nightCard);if(id<token)return;StartCover(id,scene,eight,nightCard);}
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
        if(clock==null||!clock.IsSpawned)return false;
        if(nm.IsServer&&!nm.IsClient)return true;
        if(nm.LocalClient?.PlayerObject==null)return false;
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
        if(manager.IsClient&&!arrivalSent&&LocalSceneReady(arrivalScene)&&LoadingDelayComplete){
            arrivalSent=true;
            if(manager.IsServer)arrived.Add(manager.LocalClientId);
            else using(var writer=new FastBufferWriter(256,Allocator.Temp)){writer.WriteValueSafe(token);writer.WriteValueSafe(arrivalScene);messages.SendNamedMessage(ArrivedMessage,NetworkManager.ServerClientId,writer,NetworkDelivery.ReliableSequenced);}
        }
        if(!manager.IsServer||arrivalRoster.Count==0)return;
        if(!manager.IsClient&&(!LocalSceneReady(arrivalScene)||!LoadingDelayComplete))return;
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
    void BeginReveal(string scene,float fadeSeconds=.75f){if(revealing)return;if(animation!=null)StopCoroutine(animation);revealing=true;busy=true;animation=StartCoroutine(Reveal(scene,fadeSeconds));}
    IEnumerator Reveal(string scene,float fadeSeconds){
        SetBlack(1);SetTitle("",0);
        while(SceneManager.GetActiveScene().name!=scene)yield return null;
        bool night=IsNightScene(scene);
        bool plainNightArrival=night&&!showNightCard;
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
            HideLoading();
            if(plainNightArrival){
                // Preserve the full local blackout even when a client renders its first
                // ready frame after the scheduled reveal time.
                yield return new WaitForSecondsRealtime((float)BlackArrivalSeconds);
            }else{
                NightCards++;
                double localStart=Time.realtimeSinceStartupAsDouble;
                while(true){
                    double elapsed=scheduled?NetworkManager.Singleton.ServerTime.Time-revealAt:Time.realtimeSinceStartupAsDouble-localStart;
                    if(elapsed>=NightCardSeconds)break;
                    float entrance=Mathf.SmoothStep(0,1,Mathf.Clamp01((float)elapsed/1.2f));
                    float exit=1-Mathf.SmoothStep(0,1,Mathf.Clamp01(((float)elapsed-5.7f)/.6f));
                    SetTitle(NightTitle(scene),entrance*exit);chapterRect.anchoredPosition=new Vector2(0,Mathf.Lerp(-18,0,entrance));
                    chapterRect.localScale=Vector3.one*Mathf.Lerp(.975f,1,entrance);
                    yield return null;
                }
            }
            chapterRect.anchoredPosition=Vector2.zero;chapterRect.localScale=Vector3.one;
            SetTitle("",0);
        }else yield return new WaitForSecondsRealtime(.2f);
        if(!plainNightArrival&&revealAt>0&&NetworkManager.Singleton!=null&&NetworkManager.Singleton.IsListening){
            while(NetworkManager.Singleton.ServerTime.Time<revealAt+NightCardSeconds+.75){SetBlack(1-Mathf.Clamp01((float)(NetworkManager.Singleton.ServerTime.Time-revealAt-NightCardSeconds)/.75f));yield return null;}SetBlack(0);
        }else yield return Fade(1,0,fadeSeconds);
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
    public IEnumerator CompleteOffline(string scene,bool eight,bool nightCard=true){yield return CoverForLoad(scene,eight,nightCard);SceneManager.LoadScene(scene);BeginReveal(scene);}
    void OnDestroy(){SceneManager.sceneLoaded-=SceneLoaded;Unbind();if(sandTexture!=null)Destroy(sandTexture);if(instance==this)instance=null;}
}
