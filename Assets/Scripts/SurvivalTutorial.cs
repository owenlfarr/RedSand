using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

// Local presentation only: never changes time scale or another player's progress.
public sealed class SurvivalTutorial : MonoBehaviour
{
    enum Action { Move, Look, Drill, Radar, Defense, Broadcast, Tablet, Surface, Recharge }
    struct Step
    {
        public Action action; public string title, detail;
        public Step(Action action, string title, string detail) { this.action=action; this.title=title; this.detail=detail; }
    }
    // Edit the sequence and copy here. Completion is evaluated in Completed().
    static readonly Step[] Steps = {
        new Step(Action.Move,"USE WASD TO MOVE","Walk a few metres to get familiar with your suit."),
        new Step(Action.Look,"LOOK AROUND WITH THE MOUSE","Check your surroundings. Keep an eye on your crew."),
        new Step(Action.Drill,"KEEP THE DRILL RUNNING","Follow the arrow; press E at the control. A powered drill supplies the crew with materials for repairs."),
        new Step(Action.Radar,"CHECK DISTANCES WITH THE LOCATOR","Press E to check threat distances. Scan regularly: neglecting the locator lets the Surveyor advance toward the bunker."),
        new Step(Action.Defense,"SAVE DEFENSE FOR CLOSE THREATS","Check locator distances first. Only press E when a threat is close; activating too early wastes the defense cooldown."),
        new Step(Action.Broadcast,"USE THE ONE-WAY PA SCREEN","Aim at the red-outlined station and hold E to speak to the crew. They can hear your broadcast, but cannot reply through this screen."),
        new Step(Action.Tablet,"PRESS 1 TO EQUIP YOUR TABLET","The handheld scanner helps you find the bunker. Left-click while equipped to scan."),
        new Step(Action.Surface,"STEP OUTSIDE THE BUNKER","Watch your oxygen gauge: your suit consumes oxygen on the surface."),
        new Step(Action.Recharge,"RETURN TO THE BUNKER TO RECHARGE","Follow the arrow back to shelter before oxygen runs out. Stay inside to refill; bunker power is required.")
    };
    const string SeenKey = "RedSand.Tutorial.Seen";
    static int progress;
    static bool finished;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InitializeSession()
    {
        progress = 0;
        finished = PlayerPrefs.GetInt(SeenKey, 0) != 0;
    }
    PlayerController player; OxygenSystem oxygen; BunkerTablet tablet;
    CanvasGroup group; GameObject canvasObject; RectTransform marker;
    Texture2D arrowTexture;Sprite arrowSprite;
    TMP_Text heading, instruction, detail, skip, counter;
    TutorialTargetOutline outline; RadarSystem radar; DefenseSystem defense; RadioBroadcastStation radio;
    string completedAction;
    public static void Report(string action)
    {
        foreach(var tutorial in FindObjectsByType<SurvivalTutorial>(FindObjectsSortMode.None))
            if(tutorial.Local&&tutorial.initialized&&!tutorial.switching&&!finished) tutorial.completedAction=action;
    }
    DrillSystem drill; Transform target;
    Vector3 origin; Quaternion lookOrigin; float walked, looked, enterHeld, transition, baselineOxygen;
    bool initialized, switching, enterDown, drillRequested, requestedDrillState;
    public void DrillRequested(DrillSystem source, bool enabled)
    {
        if(initialized&&!finished&&!switching&&Local&&Steps[step].action==Action.Drill&&source==drill){drillRequested=true;requestedDrillState=enabled;}
    }
    int step;
    void Awake() { player=GetComponent<PlayerController>();oxygen=GetComponent<OxygenSystem>(); }
    bool Local {
        get { var nm=NetworkManager.Singleton; return nm==null||!nm.IsListening||(player.IsSpawned&&player.IsOwner); }
    }
    void Update()
    {
        if(outline!=null)outline.enabled=false;
        if(!Local||finished) { if(canvasObject!=null)canvasObject.SetActive(false); return; }
        bool active=NightTransition.IsNightScene(gameObject.scene.name)&&player.PresentationReady&&!NightTransition.BlocksGameplay&&
            !PlayerSettingsUI.IsGameMenuOpen&&Time.timeScale>0&&player.IsMovementEnabled()&&(oxygen==null||!oxygen.IsDead());
        if(!active) { if(canvasObject!=null)canvasObject.SetActive(false);enterDown=false;enterHeld=0;return; }
        if (!initialized)
        {
            Build();
            initialized = true;
            step = Mathf.Clamp(progress, 0, Steps.Length - 1);
            BeginStep();
            if (!PlayerPrefs.HasKey(SeenKey))
            {
                PlayerPrefs.SetInt(SeenKey, 1);
                PlayerPrefs.Save();
            }
        }
        canvasObject.SetActive(true);
        bool held=Input.GetKey(KeyCode.Return)||Input.GetKey(KeyCode.KeypadEnter);
        if(held) { enterDown=true;enterHeld+=Time.unscaledDeltaTime;skip.text="HOLD ENTER TO END TUTORIAL";if(enterHeld>=1.2f){Finish();return;} }
        else if(enterDown) { enterDown=false;enterHeld=0;skip.text="ENTER: SKIP STEP  /  HOLD: SKIP ALL";Advance(); }
        float goal=switching?0:1;group.alpha=Mathf.MoveTowards(group.alpha,goal,Time.unscaledDeltaTime/0.25f);
        if(switching&&group.alpha<=0) { switching=false;step++;progress=step;if(step>=Steps.Length){Finish();return;}BeginStep(); }
        if(!switching&&!held&&Completed())Advance();
        UpdateMarker();
    }
    void BeginStep()
    {
        origin=transform.position;lookOrigin=player.playerCamera!=null?player.playerCamera.rotation:transform.rotation;
        walked=looked=0;drillRequested=false;transition=Time.unscaledTime;baselineOxygen=oxygen!=null?oxygen.GetOxygenPercent():100;
        tablet=GetComponent<BunkerTablet>();target=null;drill=null;completedAction=null;
        heading.text="TUTORIAL";counter.text=(step+1).ToString("00")+" / "+Steps.Length.ToString("00");
        instruction.text=Steps[step].title;detail.text=Steps[step].detail;
        if(Steps[step].action==Action.Drill) {
            float nearest=float.MaxValue;
            foreach(var candidate in FindObjectsByType<DrillSystem>(FindObjectsSortMode.None)) {
                if(candidate.drillButton==null||candidate.gameObject.scene!=gameObject.scene)continue;
                float distance=Vector3.SqrMagnitude(candidate.drillButton.position-transform.position);
                if(distance<nearest){nearest=distance;drill=candidate;target=candidate.drillButton;}
            }
            if(drill==null)detail.text="No drill is available here. Press ENTER to continue.";
        }
        if(Steps[step].action==Action.Recharge&&tablet!=null)target=tablet.bunkerArrowWaypoint;
        // objectiveTransform is the protected bunker, not the interactable pad.
        if(Steps[step].action==Action.Radar){radar=Nearest<RadarSystem>();if(radar!=null)target=radar.transform;}
        if(Steps[step].action==Action.Defense){defense=Nearest<DefenseSystem>();if(defense!=null)target=defense.transform;}
        if(defense!=null&&Steps[step].action==Action.Defense)
            detail.text="Check locator distances first. Only press E for a threat within "+defense.threatRadius.ToString("0")+" m of the objective. Too early wastes the cooldown.";
        if(Steps[step].action==Action.Broadcast){radio=Nearest<RadioBroadcastStation>();if(radio!=null)target=radio.transform;}
        if((Steps[step].action==Action.Radar||Steps[step].action==Action.Defense||Steps[step].action==Action.Broadcast)&&target==null)
            detail.text="This station is unavailable in this area. Press ENTER to continue.";
        if(Steps[step].action==Action.Broadcast&&(NetworkManager.Singleton==null||!NetworkManager.Singleton.IsListening))
            detail.text="Hold E here to broadcast your voice one way to the crew in multiplayer. Voice requires an online session; press ENTER to continue offline.";
        outline.SetTarget(target);
    }
    T Nearest<T>() where T:Component {
        T nearest=null;float distance=float.MaxValue;
        foreach(var item in FindObjectsByType<T>(FindObjectsSortMode.None)){
            if(item.gameObject.scene!=gameObject.scene)continue;
            float d=(item.transform.position-transform.position).sqrMagnitude;
            if(d<distance){distance=d;nearest=item;}
        }return nearest;
    }
    bool Completed()
    {
        if(Time.unscaledTime-transition<.5f)return false;
        switch(Steps[step].action) {
            case Action.Move:
                Vector3 delta=transform.position-origin;delta.y=0;origin=transform.position;
                if(Mathf.Abs(Input.GetAxisRaw("Horizontal"))+Mathf.Abs(Input.GetAxisRaw("Vertical"))>.1f)walked+=delta.magnitude;
                return walked>=3;
            case Action.Look:
                if(player.playerCamera==null)return false;
                if(Mathf.Abs(Input.GetAxis("Mouse X"))+Mathf.Abs(Input.GetAxis("Mouse Y"))>.01f)looked+=Quaternion.Angle(lookOrigin,player.playerCamera.rotation);
                lookOrigin=player.playerCamera.rotation;return looked>=65;
            case Action.Drill:
                if(drill==null)return false;
                return drillRequested&&drill.Current.Enabled==requestedDrillState;
            case Action.Tablet:return tablet!=null&&tablet.IsEquipped;
            case Action.Radar:return completedAction=="Radar";
            case Action.Defense:return completedAction=="Defense";
            case Action.Broadcast:return completedAction=="Broadcast";
            case Action.Surface:return oxygen!=null&&!oxygen.IsInBunker()&&oxygen.GetOxygenPercent()<99;
            case Action.Recharge:
                if(target==null&&tablet!=null)target=tablet.bunkerArrowWaypoint;
                float current=oxygen!=null?oxygen.GetOxygenPercent():0;
                bool charged=oxygen!=null&&oxygen.IsInBunker()&&(current>baselineOxygen+.15f||current>=99.9f);
                baselineOxygen=Mathf.Min(baselineOxygen,current);return charged;
        }
        return false;
    }
    void Advance(){if(switching)return;switching=true;if(marker!=null)marker.gameObject.SetActive(false);}
    void Finish(){finished=true;progress=Steps.Length;if(canvasObject!=null)canvasObject.SetActive(false);}
    void Build()
    {
        canvasObject=new GameObject("Local survival tutorial",typeof(Canvas),typeof(CanvasScaler));
        var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=20000;
        var scaler=canvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);
        var panel=new GameObject("Tutorial card",typeof(RectTransform),typeof(Image),typeof(CanvasGroup));panel.transform.SetParent(canvasObject.transform,false);
        var rect=panel.GetComponent<RectTransform>();rect.anchorMin=rect.anchorMax=new Vector2(0,1);rect.pivot=new Vector2(0,1);rect.anchoredPosition=new Vector2(28,-120);rect.sizeDelta=new Vector2(540,220);
        panel.GetComponent<Image>().color=new Color(.018f,.024f,.023f,.94f);panel.GetComponent<Image>().raycastTarget=false;
        group=panel.GetComponent<CanvasGroup>();group.alpha=0;group.blocksRaycasts=false;group.interactable=false;
        heading=Label(panel.transform,"",new Vector2(.045f,.81f),new Vector2(.7f,.94f),14,new Color(.76f,.32f,.20f));
        counter=Label(panel.transform,"",new Vector2(.75f,.81f),new Vector2(.955f,.94f),14,new Color(.63f,.65f,.62f));counter.alignment=TextAlignmentOptions.Right;
        instruction=Label(panel.transform,"",new Vector2(.045f,.53f),new Vector2(.955f,.78f),25,new Color(.95f,.92f,.84f));instruction.enableAutoSizing=true;instruction.fontSizeMin=19;instruction.fontSizeMax=25;
        detail=Label(panel.transform,"",new Vector2(.045f,.19f),new Vector2(.955f,.51f),17,new Color(.72f,.73f,.69f));detail.enableAutoSizing=true;detail.fontSizeMin=14;detail.fontSizeMax=17;
        skip=Label(panel.transform,"ENTER: SKIP STEP  /  HOLD: SKIP ALL",new Vector2(.045f,.04f),new Vector2(.955f,.15f),12,new Color(.65f,.57f,.50f));
        var rule=new GameObject("Mars red rule",typeof(RectTransform),typeof(Image));rule.transform.SetParent(panel.transform,false);
        var rr=rule.GetComponent<RectTransform>();rr.anchorMin=new Vector2(0,.985f);rr.anchorMax=Vector2.one;rr.offsetMin=rr.offsetMax=Vector2.zero;rule.GetComponent<Image>().color=new Color(.8f,.22f,.10f);rule.GetComponent<Image>().raycastTarget=false;
        var arrow=new GameObject("Target direction arrow",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));arrow.transform.SetParent(canvasObject.transform,false);
        marker=arrow.GetComponent<RectTransform>();marker.anchorMin=marker.anchorMax=marker.pivot=new Vector2(.5f,.5f);marker.sizeDelta=new Vector2(48,68);
        // Use the built-in Image renderer, so no custom Graphic import is required.
        arrowTexture=new Texture2D(48,68,TextureFormat.RGBA32,false);arrowTexture.name="Tutorial arrow";arrowTexture.filterMode=FilterMode.Bilinear;arrowTexture.wrapMode=TextureWrapMode.Clamp;
        var pixels=new Color32[48*68];
        for(int y=0;y<68;y++)for(int x=0;x<48;x++){
            float distance=Mathf.Abs(x-23.5f);
            bool head=y>=33&&y<=65&&distance<=(65-y)*.70f;
            bool stem=y>=3&&y<36&&distance<=6.5f;
            pixels[y*48+x]=head||stem?new Color32(255,255,255,255):new Color32(0,0,0,0);
        }
        arrowTexture.SetPixels32(pixels);arrowTexture.Apply(false,true);
        arrowSprite=Sprite.Create(arrowTexture,new Rect(0,0,48,68),new Vector2(.5f,.5f),100);
        var arrowImage=arrow.GetComponent<Image>();arrowImage.sprite=arrowSprite;arrowImage.color=new Color(1,.22f,.08f,1);arrowImage.raycastTarget=false;
        var shadow=arrow.AddComponent<Shadow>();shadow.effectColor=new Color(0,0,0,.9f);shadow.effectDistance=new Vector2(2,-3);
        outline=gameObject.AddComponent<TutorialTargetOutline>();outline.enabled=false;
    }
    TMP_Text Label(Transform parent,string value,Vector2 min,Vector2 max,float size,Color color)
    {
        var go=new GameObject("Tutorial text",typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);
        var text=go.GetComponent<TextMeshProUGUI>();text.rectTransform.anchorMin=min;text.rectTransform.anchorMax=max;text.rectTransform.offsetMin=text.rectTransform.offsetMax=Vector2.zero;
        text.font=TMP_Settings.defaultFontAsset;text.text=value;text.fontSize=size;text.color=color;text.raycastTarget=false;text.alignment=TextAlignmentOptions.TopLeft;text.overflowMode=TextOverflowModes.Ellipsis;return text;
    }
    void UpdateMarker()
    {
        bool visible=target!=null&&!switching&&player.playerCamera!=null;marker.gameObject.SetActive(visible);if(!visible)return;
        var camera=player.playerCamera.GetComponent<Camera>();if(camera==null){marker.gameObject.SetActive(false);return;}
        Vector3 targetPoint=target.position;
        var targetCollider=target.GetComponent<Collider>();if(targetCollider!=null)targetPoint=targetCollider.bounds.center;
        else {var targetRenderer=target.GetComponent<Renderer>();if(targetRenderer!=null)targetPoint=targetRenderer.bounds.center;}
        Vector3 screen=camera.WorldToScreenPoint(targetPoint);
        bool offscreen=screen.z<=0||screen.x<80||screen.x>Screen.width-80||screen.y<70||screen.y>Screen.height-220;
        Vector2 direction=(Vector2)screen-new Vector2(Screen.width*.5f,Screen.height*.5f);
        if(screen.z<0)direction=-direction;
        if(direction.sqrMagnitude<1)direction=Vector2.down;
        if(offscreen){direction.Normalize();float radius=Mathf.Min(Screen.width,Screen.height)*.36f;screen=(Vector2)new Vector2(Screen.width*.5f,Screen.height*.5f)+direction*radius;}
        else screen.y+=65+5*Mathf.Sin(Time.unscaledTime*4);
        marker.position=screen;marker.localScale=Vector3.one*(1+.06f*Mathf.Sin(Time.unscaledTime*4));
        marker.localRotation=Quaternion.Euler(0,0,offscreen?Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg-90:180);
        outline.SetTarget(target);outline.ViewCamera=camera;outline.enabled=true;
    }
    void OnDestroy(){if(canvasObject!=null)Destroy(canvasObject);if(arrowSprite!=null)Destroy(arrowSprite);if(arrowTexture!=null)Destroy(arrowTexture);}
}
