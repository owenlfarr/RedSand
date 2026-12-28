using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class StoryPresentation : MonoBehaviour
{
    NightTimeManager clock;
    StoryWorld world;
    Canvas overlay;
    TextMeshProUGUI task,marker,title;
    Image shade;
    PlayerController actor;
    bool ready,prepared,seen,filmStarted;
    float shock=-100,hold,ack,swap=-100;
    Vector3 target;
    StoryFilm movie;
    AudioClip sting;
    Camera view;

    internal void Bind(NightTimeManager manager)
    {
        clock=manager;
        world=gameObject.AddComponent<StoryWorld>();
        overlay=new GameObject("Field orders",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler)).GetComponent<Canvas>();
        overlay.transform.SetParent(transform,false);
        overlay.renderMode=RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder=1100;
        var scaler=overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1920,1080);
        scaler.matchWidthOrHeight=.5f;
        shade=new GameObject("Exposure",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
        var rt=shade.rectTransform;rt.SetParent(overlay.transform,false);
        rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.offsetMin=rt.offsetMax=Vector2.zero;
        shade.color=Color.clear;shade.raycastTarget=false;
        task=Label("Assignment",new Vector2(.5f,.825f),19);
        marker=Label("Bearing",new Vector2(.5f,.5f),23);
        title=Label("Record",new Vector2(.5f,.23f),28);
        overlay.enabled=false;
    }
    TextMeshProUGUI Label(string id,Vector2 anchor,int size)
    {
        var text=new GameObject(id,typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        var r=text.rectTransform;r.SetParent(overlay.transform,false);
        r.anchorMin=r.anchorMax=anchor;r.anchoredPosition=Vector2.zero;r.sizeDelta=new Vector2(1050,115);
        text.alignment=TextAlignmentOptions.Center;text.fontSize=size;text.characterSpacing=3;
        text.color=new Color(1,.86f,.68f);text.raycastTarget=false;
        text.outlineWidth=.22f;text.outlineColor=new Color32(14,9,6,255);
        return text;
    }
    void Update()
    {
        if(!clock || !clock.Story || !overlay)return;
        if (clock.Record.seed!=0 && !ready && !NightTransition.BlocksGameplay)
        {
            ready=true;world.Clues(clock);
            if(clock.HasLight && clock.Chapter>=8)world.Lamp(PowerSystem.Instance.powerBoxTransform.position+Vector3.up*4,new Color(1,.8f,.55f),6,21);
        }
        if (!ready || NightTransition.BlocksGameplay) {overlay.enabled=false;return;}
        var record=clock.Record;
        actor=clock.CurrentPlayer;
        if(!actor || !actor.playerCamera) {overlay.enabled=false;return;}
        if (!view || view.transform!=actor.playerCamera) view=actor.playerCamera.GetComponent<Camera>();
        if(!view)return;
        bool playing=actor.PresentationReady && !actor.GetComponent<OxygenSystem>().IsDead() && !DevPlay.MenuOpen && !PlayerSettingsUI.IsGameMenuOpen;
        overlay.enabled=playing || record.phase==NightTimeManager.Broadcast;
        if(!overlay.enabled)return;
        marker.text="";
        if (clock.InEpilogue) {Walk(record);return;}
        if (world.skyClue)world.skyClue.SetActive(clock.ShiftSeconds>=180 && clock.ShiftSeconds<240);
        task.text=clock.WorkOrder;
        string choice=clock.Choice;
        if(choice.Length>0){
            task.text+="\n<size=85%>"+choice+"</size>";
            if(Input.GetKeyDown(KeyCode.J)||Input.GetKeyDown(KeyCode.K))clock.Choose(Input.GetKeyDown(KeyCode.K));
        }
        if(clock.Chapter==7 && clock.Flag(8) && !clock.Flag(1)) Beacon(clock.SurveyPoint,"SURVEY");
        if(clock.Chapter==4 && clock.ShiftSeconds>=240 && !clock.Flag(1))
            task.text+="\nARCHIVE   /   "+(clock.Westbound?"E  →  W":"W  →  E");
    }
    void Beacon(Vector3 point,string name)
    {
        var screen=view.WorldToViewportPoint(point+Vector3.up*2);
        if(screen.z<0){screen.x=screen.x>.5f?0:1;screen.y=.5f;}
        string direction=screen.x<.08f?"<  ":screen.x>.92f?">  ":"";
        var rt=marker.rectTransform;
        rt.anchorMin=rt.anchorMax=new Vector2(Mathf.Clamp(screen.x,.15f,.85f),Mathf.Clamp(screen.y,.18f,.76f));
        marker.text=direction+name+"\n"+Mathf.RoundToInt(Vector3.Distance(actor.transform.position,point))+" m";
    }

    internal void Cross(Vector3 p)
    {
        actor=clock.CurrentPlayer;
        target=p;swap=Time.unscaledTime;
        if(actor)
        {
            var motor=actor.GetComponent<CharacterController>();
            bool enabledBefore=motor && motor.enabled;
            if(enabledBefore)motor.enabled=false;
            actor.transform.position=target;
            if(actor.IsSpawned && actor.TryGetComponent<Networking.OwnerNetworkTransform>(out var net))
                net.Teleport(target,actor.transform.rotation,actor.transform.localScale);
            if(enabledBefore)motor.enabled=true;
            actor.GetComponent<OxygenSystem>().SetFlashlightEnabled(true);
        }
    }
    void Walk(NightTimeManager.Shift s)
    {
        if(!prepared)
        {
            prepared=true;
            world.Build(s.lid,actor);
            world.Lamp(clock.radio.position+Vector3.right*1.2f,new Color(1,.2f,.06f),2,5);
            foreach(var station in FindObjectsByType<RadioBroadcastStation>(FindObjectsSortMode.None))station.enabled=false;
            if(!actor.GetComponent<OxygenSystem>().IsInsideBunkerZone())actor.GetComponent<OxygenSystem>().SetFlashlightEnabled(true);
        }
        if(s.phase==NightTimeManager.Broadcast)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            if(!filmStarted){
                filmStarted=true;
                movie=gameObject.AddComponent<StoryFilm>();
                movie.Begin(clock,actor,view,title,shade);
            }
            task.text="";return;
        }
        Vector3 p=actor.transform.position;
        bool below=p.y< -90;
        bool back=s.phase==NightTimeManager.Return;
        float since=Time.unscaledTime-swap;
        task.text=below?"":back?"RETURN TO STATION":"REPORT TO CHECKPOINT";
        if(below)
        {
            if(!seen && StoryWorld.AtCorner(p))
            {
                seen=true;shock=Time.unscaledTime;
                if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null){
                    sting=Shock();
                    var sound=gameObject.AddComponent<AudioSource>();sound.spatialBlend=0;sound.PlayOneShot(sting,.74f);
                }
            }
            if(seen && !back && StoryWorld.AtCorner(p,1) && Time.unscaledTime>=ack)
            {ack=Time.unscaledTime+.5f;clock.WalkAction(3);}
            if(Vector3.Distance(p,StoryWorld.Exit)<6 && since>1)
            {
                task.text="[E]   CLIMB OUT";
                if(Input.GetKeyDown(KeyCode.E))clock.WalkAction(2);
            }
            else if(seen && Time.unscaledTime-shock>6)Beacon(StoryWorld.Exit,"LADDER");
        }
        else if(!back || Vector3.Distance(p,s.lid)<9)
        {
            if(Vector3.Distance(p,s.lid)<7 && since>1){
                task.text="[E]   OPEN HATCH";
                if(Input.GetKeyDown(KeyCode.E))clock.WalkAction(1);
            }
            else Beacon(s.lid,"CHECKPOINT");
        }
        else if(!actor.GetComponent<OxygenSystem>().IsInsideBunkerZone())Beacon(StoryWorld.Home,"HOME");
        else if(Vector3.Distance(p,clock.radio.position)>5.8f)Beacon(clock.radio.position,"RECEIVER");
        else
        {
            hold=Input.GetKey(KeyCode.E)?hold+Time.unscaledDeltaTime:0;
            task.text="HOLD E   /   START FINAL BROADCAST FOR CREW    "+Mathf.FloorToInt(Mathf.Min(1,hold/3)*100)+"%";
            if(hold>3){hold=0;clock.WalkAction(4);}
        }
        if(Vector3.Distance(p,clock.radio.position)>5.8f)hold=0;
        float age=Time.unscaledTime-shock;
        shade.color=since<.6f?new Color(0,0,0,1-since/.6f):
            new Color(.64f,.01f,0,.23f*Mathf.SmoothStep(1,0,age/5));
    }
    static AudioClip Shock()
    {
        const int rate=32000;
        float[] samples=new float[rate*5];
        var rng=new System.Random(74);
        float rumble=0,phase=0;
        for(int i=0;i<samples.Length;i++){
            float t=i/(float)rate;
            phase+=(53+45*Mathf.Exp(-t*2)+3*Mathf.Sin(t*9))*6.283f/rate;
            rumble=Mathf.Lerp(rumble,(float)rng.NextDouble()*2-1,.09f);
            samples[i]=Mathf.Clamp((.38f*Mathf.Sin(phase)+.2f*Mathf.Sin(phase*1.07f)+.17f*Mathf.Sin(phase*7.81f+rumble)+rumble*.82f)
                *Mathf.Min(1,t*38)*Mathf.Exp(-t*.8f),-.85f,.85f);
        }
        var clip=AudioClip.Create("Hull resonance",samples.Length,1,rate,false);clip.SetData(samples,0);return clip;
    }
    void OnDestroy(){if(sting)Destroy(sting);}
}
