using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

// Local presentation only: never changes time scale or another player's progress.
public sealed class SurvivalTutorial : MonoBehaviour
{
    enum Action { Move, Look, Drill, Tablet, Surface, Recharge }
    struct Step
    {
        public Action action; public string title, detail;
        public Step(Action action, string title, string detail) { this.action=action; this.title=title; this.detail=detail; }
    }
    // Edit the sequence and copy here. Completion is evaluated in Completed().
    static readonly Step[] Steps = {
        new Step(Action.Move,"USE WASD TO MOVE","Walk a few metres to get familiar with your suit."),
        new Step(Action.Look,"LOOK AROUND WITH THE MOUSE","Check your surroundings. Keep an eye on your crew."),
        new Step(Action.Drill,"PRESS E AT THE DRILL CONTROL","The drill produces shared materials while powered. Aim at its highlighted button and toggle it."),
        new Step(Action.Tablet,"PRESS 1 TO EQUIP YOUR TABLET","The handheld scanner helps you find the bunker. Left-click while equipped to scan."),
        new Step(Action.Surface,"STEP OUTSIDE THE BUNKER","Watch your oxygen gauge: your suit consumes oxygen on the surface."),
        new Step(Action.Recharge,"RETURN TO THE BUNKER TO RECHARGE","Follow the highlighted shelter. Stay inside until your oxygen starts replenishing; bunker power is required.")
    };
    static int progress;
    static bool finished;
    PlayerController player; OxygenSystem oxygen; BunkerTablet tablet;
    CanvasGroup group; GameObject canvasObject; RectTransform marker;
    TMP_Text heading, instruction, detail, skip, markerText;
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
        if(!Local||finished) { if(canvasObject!=null)canvasObject.SetActive(false); return; }
        bool active=NightTransition.IsNightScene(gameObject.scene.name)&&player.PresentationReady&&!NightTransition.BlocksGameplay&&
            !PlayerSettingsUI.IsGameMenuOpen&&Time.timeScale>0&&player.IsMovementEnabled()&&(oxygen==null||!oxygen.IsDead());
        if(!active) { if(canvasObject!=null)canvasObject.SetActive(false);enterDown=false;enterHeld=0;return; }
        if(!initialized) { Build();initialized=true;step=Mathf.Clamp(progress,0,Steps.Length-1);BeginStep(); }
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
        tablet=GetComponent<BunkerTablet>();target=null;drill=null;
        heading.text="TUTORIAL                                      "+(step+1)+" / "+Steps.Length;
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
        var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=200;
        var scaler=canvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);
        var panel=new GameObject("Tutorial card",typeof(RectTransform),typeof(Image),typeof(CanvasGroup));panel.transform.SetParent(canvasObject.transform,false);
        var rect=panel.GetComponent<RectTransform>();rect.anchorMin=new Vector2(.23f,.80f);rect.anchorMax=new Vector2(.77f,.97f);rect.offsetMin=rect.offsetMax=Vector2.zero;
        panel.GetComponent<Image>().color=new Color(.018f,.024f,.023f,.94f);panel.GetComponent<Image>().raycastTarget=false;
        group=panel.GetComponent<CanvasGroup>();group.alpha=0;group.blocksRaycasts=false;group.interactable=false;
        heading=Label(panel.transform,"",new Vector2(.035f,.78f),new Vector2(.965f,.95f),16,new Color(.63f,.65f,.62f));
        instruction=Label(panel.transform,"",new Vector2(.035f,.49f),new Vector2(.965f,.77f),29,new Color(.95f,.92f,.84f));
        detail=Label(panel.transform,"",new Vector2(.035f,.20f),new Vector2(.965f,.48f),18,new Color(.72f,.73f,.69f));
        skip=Label(panel.transform,"ENTER: SKIP STEP  /  HOLD: SKIP ALL",new Vector2(.035f,.02f),new Vector2(.965f,.19f),13,new Color(.65f,.57f,.50f));
        var rule=new GameObject("Mars red rule",typeof(RectTransform),typeof(Image));rule.transform.SetParent(panel.transform,false);
        var rr=rule.GetComponent<RectTransform>();rr.anchorMin=new Vector2(0,.985f);rr.anchorMax=Vector2.one;rr.offsetMin=rr.offsetMax=Vector2.zero;rule.GetComponent<Image>().color=new Color(.8f,.22f,.10f);rule.GetComponent<Image>().raycastTarget=false;
        markerText=Label(canvasObject.transform,"",Vector2.zero,Vector2.zero,22,new Color(.95f,.29f,.13f));marker=markerText.rectTransform;marker.sizeDelta=new Vector2(360,85);markerText.alignment=TextAlignmentOptions.Center;
    }
    TMP_Text Label(Transform parent,string value,Vector2 min,Vector2 max,float size,Color color)
    {
        var go=new GameObject("Tutorial text",typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);
        var text=go.GetComponent<TextMeshProUGUI>();text.rectTransform.anchorMin=min;text.rectTransform.anchorMax=max;text.rectTransform.offsetMin=text.rectTransform.offsetMax=Vector2.zero;
        text.font=TMP_Settings.defaultFontAsset;text.text=value;text.fontSize=size;text.color=color;text.raycastTarget=false;return text;
    }
    void UpdateMarker()
    {
        bool visible=target!=null&&!switching&&player.playerCamera!=null;marker.gameObject.SetActive(visible);if(!visible)return;
        var camera=player.playerCamera.GetComponent<Camera>();if(camera==null){marker.gameObject.SetActive(false);return;}
        Vector3 screen=camera.WorldToScreenPoint(target.position);
        bool offscreen=screen.z<=0||screen.x<80||screen.x>Screen.width-80||screen.y<70||screen.y>Screen.height-220;
        if(screen.z<0){screen.x=Screen.width-screen.x;screen.y=Screen.height-screen.y;}
        screen.x=Mathf.Clamp(screen.x,100,Screen.width-100);screen.y=Mathf.Clamp(screen.y,80,Screen.height*.76f);
        marker.position=screen;marker.localScale=Vector3.one*(1+.04f*Mathf.Sin(Time.unscaledTime*4));
        markerText.text=(offscreen?"FOLLOW MARKER":"[ + ]")+"\n"+(Steps[step].action==Action.Drill?"DRILL CONTROL":"BUNKER")+" / "+Vector3.Distance(transform.position,target.position).ToString("0")+" m";
    }
    void OnDestroy(){if(canvasObject!=null)Destroy(canvasObject);}
}
