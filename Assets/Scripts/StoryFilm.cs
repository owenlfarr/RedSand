using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class StoryFilm : MonoBehaviour
{
    NightTimeManager clock;
    Camera frame;
    Light dawn;
    AudioSource transmission;
    TextMeshProUGUI caption;
    Image fade;
    Material orbit;
    RawImage sky;
    Vector3 radio;
    bool started;
    internal void Begin(NightTimeManager story,PlayerController player,Camera view,TextMeshProUGUI title,Image shade)
    {
        clock=story; caption=title;fade=shade;radio=story.radio.position;
        foreach(var label in story.radio.GetComponentsInChildren<TMP_Text>())
            if(label.name=="Label")label.enabled=false;
        var lens=new GameObject("Transmission camera");
        lens.transform.SetParent(transform,false);
        frame=lens.AddComponent<Camera>();
        frame.CopyFrom(view);
        frame.targetTexture=null;frame.cullingMask=Physics.DefaultRaycastLayers;
        dawn=new GameObject("First light").AddComponent<Light>();
        dawn.transform.SetParent(transform,false);dawn.transform.rotation=Quaternion.Euler(24,134,0);
        dawn.type=LightType.Directional;dawn.color=new Color(1,.67f,.44f);dawn.intensity=1.2f;dawn.enabled=false;
        frame.nearClipPlane=.08f;frame.farClipPlane=5000;
        frame.depth=view.depth+5;frame.fieldOfView=56;frame.enabled=false;
        transmission=lens.AddComponent<AudioSource>();
        transmission.clip=Resources.Load<AudioClip>("FinalBroadcast");
        transmission.spatialBlend=0;transmission.playOnAwake=false;
        sky=new GameObject("Outbound",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
        var rect=sky.rectTransform;rect.SetParent(title.transform.parent,false);rect.SetAsFirstSibling();
        rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
        sky.raycastTarget=false;sky.enabled=false;
        orbit=new Material(Resources.Load<Shader>("SurveyOrbit"));sky.material=orbit;
        foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if(canvas.renderMode!=RenderMode.WorldSpace && canvas!=title.canvas && canvas.sortingOrder<1100)canvas.enabled=false;
        foreach(var crew in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            foreach(var mesh in crew.GetComponentsInChildren<Renderer>())mesh.forceRenderingOff=true;
    }

    void LateUpdate()
    {
        if(!clock || !frame || NightTransition.BlocksGameplay)return;
        var shot=clock.Record;
        float elapsed=(float)(clock.StoryTime-shot.film);
        if(elapsed<0){fade.color=new Color(0,0,0,Mathf.Clamp01(1+elapsed));return;}
        if(!started)
        {
            started=true;
            if(transmission.clip && elapsed<transmission.clip.length){
                transmission.time=elapsed;transmission.Play();
            }
            if(!DevPlay.Active) {PlayerPrefs.SetInt("RedSand.CampaignComplete",1);PlayerPrefs.Save();}
        }
        float u=elapsed/Mathf.Max(.1f,shot.duration);
        if (u>=1)
        {
            frame.enabled=false;sky.enabled=false;fade.color=Color.black;
            caption.text="R E D   S A N D\n<size=55%>END OF TRANSMISSION</size>";return;
        }
        dawn.enabled=u>=.42f && u<.72f;
        frame.enabled=u<.72f;sky.enabled=!frame.enabled;
        caption.text="";
        if (u<.12f) Shot(u/.12f,radio+new Vector3(2.6f,0,0),radio+new Vector3(7,1.1f,2),radio);
        else if(u<.42f)
        {
            bool dark=u>=.28f;
            Vector3 d=dark?StoryWorld.Down:Vector3.zero;
            Shot(dark?(u-.28f)/.14f:(u-.12f)/.16f,
                new Vector3(2144,60.6f,dark?1224:1231)+d,new Vector3(2141,60.3f,dark?1219:1223)+d,
                new Vector3(2142,60.3f,1212)+d);
        }
        else if(u<.58f) Shot((u-.42f)/.16f,shot.lid+new Vector3(-9,5,-4),shot.lid+new Vector3(-4,10,10),shot.lid+Vector3.up*.5f);
        else if(u<.72f)
        {
            var site=StoryWorld.Ground(clock.SurveyPoint);
            Shot((u-.58f)/.14f,site+new Vector3(0,17,-24),Vector3.Lerp(StoryWorld.Home,shot.lid,.5f)+new Vector3(-80,810,-180),
                Vector3.Lerp(site,(StoryWorld.Home+shot.lid)*.5f,(u-.58f)/.14f));
        }
        else
        {
            float z=(u-.72f)/.28f;
            caption.rectTransform.anchorMin=caption.rectTransform.anchorMax=new Vector2(.5f,.125f);
            orbit.SetFloat("_Travel",z);
            if(z>.24f)caption.text=z<.58f?"<size=75%>DESTINATION RECORD    /    MARS     [ FALSE ]</size>\nACTUAL DISTANCE    5×   DECLARED RANGE":
                "<size=75%>GOVERNMENT TRANSPORT RECORD    /    PRELAUNCH</size>\nRETURN FLIGHT    /    NEVER AUTHORIZED";
            fade.color=new Color(0,0,0,Mathf.Max(1-z*16,(z-.92f)*12.5f));
        }
    }
    void Shot(float f,Vector3 a,Vector3 b,Vector3 focus)
    {
        frame.transform.position=Vector3.Lerp(a,b,Mathf.SmoothStep(0,1,f));frame.transform.LookAt(focus);
        fade.color=new Color(0,0,0,Mathf.Clamp01(1-Mathf.Min(f,1-f)*12));
    }
    void OnDestroy(){if(orbit)Destroy(orbit);}
}
