using Unity.Netcode;
using UnityEngine;

public partial class NightTimeManager
{
    // The host publishes one route and start time; late joiners see the current pose.
    internal readonly NetworkVariable<double> HorizonBegins = new NetworkVariable<double>(-1);
    internal readonly NetworkVariable<Vector3> HorizonFrom = new NetworkVariable<Vector3>();
    internal readonly NetworkVariable<Vector3> HorizonTo = new NetworkVariable<Vector3>();
    internal readonly NetworkVariable<Vector3> HorizonObserver = new NetworkVariable<Vector3>();
}

// Presentation only: no enemy AI, colliders, damage, or gameplay noise reports.
public sealed class HorizonWalker : MonoBehaviour
{
    public const float Duration = 180f, StepInterval = 5f, Height = 1600f;
    const float TriggerDelay = 90f;
    static HorizonWalker active;
    NightTimeManager clock;
    double offlineBegins = -1, presentedBegins = -1;
    Vector3 from, to;
    Vector3 observer;
    readonly float[] routeHeights = new float[33];
    float elapsedGameplay;
    Transform body;
    Transform model;
    Transform head;
    Quaternion headOrientation;
    readonly Transform[] gaitBones = new Transform[6];
    readonly Quaternion[] restRotations = new Quaternion[6];
    readonly Vector3[] swingAxes = new Vector3[6];
    Material material;
    readonly System.Collections.Generic.List<Material> surfaceMaterials = new();
    AudioSource steps;
    AudioLowPassFilter lowPass;
    int lastStep = -1;
    bool hasPresented;
    bool Online => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    double Now => Online ? NetworkManager.Singleton.ServerTime.Time : Time.unscaledTimeAsDouble;
    double Begins => Online ? clock.HorizonBegins.Value : offlineBegins;

    void Awake() { clock=GetComponent<NightTimeManager>(); active=this; }
    void Update()
    {
        if(Online && !clock.IsSpawned)return;
        if(clock.NightEnded){if(body!=null)body.gameObject.SetActive(false);return;}
        if(!Online || clock.IsServer)
        {
            if(!NightTransition.BlocksGameplay)elapsedGameplay+=Time.deltaTime;
            if(Begins<0 && elapsedGameplay>=TriggerDelay && SomeoneOutside()) Begin();
        }
        double begins=Begins;
        if(begins<0)return;
        if(Online){from=clock.HorizonFrom.Value;to=clock.HorizonTo.Value;observer=clock.HorizonObserver.Value;}
        float age=(float)(Now-begins);
        if(age<0)return;
        if(age>=Duration){if(body!=null)body.gameObject.SetActive(false);return;}
        if(body==null)Build();
        if(body==null)return;
        body.gameObject.SetActive(true);
        if(presentedBegins!=begins){presentedBegins=begins;hasPresented=false;lastStep=-1;PrepareRoute();}
        body.position=Vector3.Lerp(from,to,age/Duration);
        float sample=age/Duration*(routeHeights.Length-1);
        int segment=Mathf.Min(Mathf.FloorToInt(sample),routeHeights.Length-2);
        var position=body.position;
        position.y=Mathf.Lerp(routeHeights[segment],routeHeights[segment+1],sample-segment);
        body.position=position;
        body.rotation=Quaternion.LookRotation(to-from,Vector3.up);
        float fade=Mathf.SmoothStep(0,1,age/8)*Mathf.SmoothStep(0,1,(Duration-age)/12);
        foreach(var surface in surfaceMaterials){
            surface.SetFloat("_Visibility",fade);
            surface.SetFloat("_HazeBottom",body.position.y+Height*.39f);
            surface.SetFloat("_HazeTop",body.position.y+Height*.51f);
        }
        Pose(age);
        LookAround(age);
        int beat=Mathf.FloorToInt(age/StepInterval);
        // Do not replay old impacts when joining or returning from loading.
        if(!NightTransition.BlocksGameplay && beat!=lastStep && (hasPresented || age-beat*StepInterval<.2f))
        {
            var player=LocalPlayer();
            bool inside=player!=null && player.GetComponent<OxygenSystem>()?.IsInsideBunkerZone()==true;
            lowPass.cutoffFrequency=inside?450:1900;
            steps.volume=(inside?.65f:1f)*fade;
            if(steps.clip!=null)steps.Play();
            if(player!=null && player.GetComponent<OxygenSystem>()?.IsDead()!=true)
                player.ShakeFromThunder((inside?.95f:1.65f)*fade);
        }
        lastStep=beat;hasPresented=true;
    }
    bool SomeoneOutside()
    {
        foreach(var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
        {
            if(Online && !player.IsSpawned)continue;
            var life=player.GetComponent<OxygenSystem>();
            if(life!=null&&!life.IsDead()&&!life.IsInsideBunkerZone())return true;
        }
        return false;
    }
    PlayerController LocalPlayer() => Online ? NetworkManager.Singleton.LocalClient?.PlayerObject?.GetComponent<PlayerController>() : FindFirstObjectByType<PlayerController>();
    void Begin()
    {
        if(!BunkerTablet.TryGetMapBounds(gameObject.scene,out var min,out var max))return;
        // Keep the feet just behind the ridge. A fixed -500 offset buries the
        // entire model below terrain, where depth testing correctly hides it.
        float y=0;
        for(int i=0;i<=20;i++)y=Mathf.Max(y,NightTimeManager.WeatherGround(new Vector3(Mathf.Lerp(min.x,max.x,i/20f),0,max.y-2)).y);
        from=new Vector3(Mathf.Lerp(min.x,max.x,.28f),y,max.y+180);
        to=new Vector3(Mathf.Lerp(min.x,max.x,.72f),from.y,from.z);
        observer=new Vector3((min.x+max.x)*.5f,y,(min.y+max.y)*.5f);
        foreach(var exit in FindObjectsByType<TeleportOnTouch>(FindObjectsSortMode.None))
            if(exit.gameObject.scene==gameObject.scene && exit.enableFlashlightOnTeleport && exit.teleportDestination!=null)
            {observer=exit.teleportDestination.position+Vector3.up*1.7f;break;}
        double time=Now+1;
        if(Online){clock.HorizonFrom.Value=from;clock.HorizonTo.Value=to;clock.HorizonObserver.Value=observer;clock.HorizonBegins.Value=time;}
        else offlineBegins=time;
    }
    void PrepareRoute()
    {
        // Fixed bunker sightline, never the moving player camera: all peers see
        // the same world-space route. Position the waist at the visible ridge.
        for(int i=0;i<routeHeights.Length;i++)
        {
            Vector3 target=Vector3.Lerp(from,to,i/(float)(routeHeights.Length-1));
            float distance=Vector2.Distance(new Vector2(observer.x,observer.z),new Vector2(target.x,target.z));
            float ridge=target.y;
            for(int j=1;j<=64;j++)
            {
                float fraction=j/64f;
                if(distance*fraction<80)continue;
                Vector3 point=Vector3.Lerp(observer,target,fraction);
                var ground=NightTimeManager.WeatherGround(point);
                ridge=Mathf.Max(ridge,observer.y+(ground.y-observer.y)/fraction);
            }
            routeHeights[i]=ridge-Height*.47f;
        }
    }
    public static bool ReplayForDev()
    {
        if(!DevPlay.Active || active==null || active.Online)return false;
        active.Begin();return active.offlineBegins>=0;
    }
    public static float RequiredViewDistance(Vector3 view)
    {
        if(active==null||active.body==null||!active.body.gameObject.activeInHierarchy)return 0;
        return Vector3.Distance(view,active.body.position)+Height*2;
    }
    Transform Bone(string name)
    {
        foreach(var bone in model.GetComponentsInChildren<Transform>(true)) if(bone.name==name)return bone;
        return null;
    }
    void Build()
    {
        var shader=Resources.Load<Shader>("HorizonWalker");
        var prefab=Resources.Load<GameObject>("HorizonOrc");
        if(shader==null||!shader.isSupported||prefab==null){enabled=false;Debug.LogError("Horizon walker model or shader unavailable.");return;}
        body=new GameObject("Distant horizon walker (harmless)").transform;
        body.SetParent(transform,false);
        model=Instantiate(prefab,body,false).transform;
        model.name="monster_non_anim_orc";
        model.localPosition=Vector3.zero;model.localRotation=Quaternion.identity;
        foreach(var animator in model.GetComponentsInChildren<Animator>(true))animator.enabled=false;
        foreach(var collider in model.GetComponentsInChildren<Collider>(true)){collider.enabled=false;Destroy(collider);}
        var renderers=model.GetComponentsInChildren<Renderer>(true);
        if(renderers.Length==0){enabled=false;Destroy(body.gameObject);body=null;return;}
        model.localScale=Vector3.one;
        var bounds=renderers[0].bounds;
        foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        // Preserve the requested model scale while normalizing the presentation
        // parent to a horizon-sized creature, independent of imported FBX units.
        body.localScale=Vector3.one*(Height/(8f*Mathf.Max(.01f,bounds.size.y)));
        model.localScale=new Vector3(8f,8f,8f);
        bounds=renderers[0].bounds;
        foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        model.position-=new Vector3(bounds.center.x-body.position.x,bounds.min.y-body.position.y,bounds.center.z-body.position.z);
        material=new Material(shader);
        foreach(var renderer in renderers)
        {
            var slots=renderer.sharedMaterials;
            for(int i=0;i<slots.Length;i++)
            {
                var original=slots[i];
                var surface=new Material(material);
                if(original!=null && original.HasProperty("_MainTex")) {
                    surface.mainTexture=original.mainTexture;
                    surface.mainTextureScale=original.mainTextureScale;surface.mainTextureOffset=original.mainTextureOffset;
                }
                surfaceMaterials.Add(surface);slots[i]=surface;
            }
            renderer.sharedMaterials=slots;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            if(renderer is SkinnedMeshRenderer skin)skin.updateWhenOffscreen=true;
        }
        // The non-animated orc ships in a reference pose. Relax its arms first,
        // then drive the existing skeleton with a slow alternating walking gait.
        for(int side=0;side<2;side++)
        {
            string suffix=side==0?".L":".R";
            var arm=Bone("upper_arm"+suffix);var elbow=Bone("forearm"+suffix);
            if(arm!=null&&elbow!=null)
                arm.rotation=Quaternion.FromToRotation(elbow.position-arm.position,model.TransformDirection(new Vector3(side==0?.18f:-.18f,-1,.08f)))*arm.rotation;
        }
        string[] names={"thigh.L","thigh.R","shin.L","shin.R","upper_arm.L","upper_arm.R"};
        for(int i=0;i<names.Length;i++)
        {
            var bone=gaitBones[i]=Bone(names[i]);if(bone==null)continue;
            restRotations[i]=bone.localRotation;
            swingAxes[i]=bone.parent.InverseTransformDirection(model.right).normalized;
        }
        head=Bone("spine.006");
        if(head!=null)
        {
            // This rig's head bone has a different forward axis from the model.
            headOrientation=Quaternion.Inverse(model.rotation)*head.rotation;
            var eyes=Bone("Eyes");
            if(eyes!=null && !eyes.IsChildOf(head))eyes.SetParent(head,true);
        }
        var audio=new GameObject("Distant footfalls");audio.transform.SetParent(body,false);
        steps=audio.AddComponent<AudioSource>();steps.playOnAwake=false;steps.spatialBlend=.35f;steps.dopplerLevel=0;steps.minDistance=800;steps.maxDistance=15000;steps.rolloffMode=AudioRolloffMode.Linear;
        steps.clip=Resources.Load<AudioClip>("HorizonFootstep");lowPass=audio.AddComponent<AudioLowPassFilter>();
    }
    void Pose(float age)
    {
        float cycle=age*Mathf.PI/StepInterval;
        model.localRotation = Quaternion.Euler(Mathf.Sin(cycle * 2f) * 1.8f, 0f, Mathf.Sin(cycle) * 2.4f);
        for(int i=0;i<gaitBones.Length;i++)
        {
            if(gaitBones[i]==null)continue;
            float phase=cycle+(i%2==0?0:Mathf.PI);
            float angle=i<2?Mathf.Sin(phase)*16f:i<4?Mathf.Max(0,Mathf.Sin(phase))*22f:-Mathf.Sin(phase)*9f;
            gaitBones[i].localRotation=Quaternion.AngleAxis(angle,swingAxes[i])*restRotations[i];
        }
    }
    void LookAround(float age)
    {
        if(head==null)return;
        // Derive each glance from the shared event time. No local-player target
        // or frame-dependent interpolation, including for late joiners.
        const float cycleSeconds=26f, turnSeconds=3.5f;
        int cycle=Mathf.FloorToInt(age/cycleSeconds);
        long stamp=System.BitConverter.DoubleToInt64Bits(Begins);
        var random=new System.Random(unchecked((int)(stamp^(stamp>>32))^cycle*7919));
        float starts=10f+(float)random.NextDouble()*4f;
        float hold=2f+(float)random.NextDouble()*2f;
        float yaw=(random.Next(2)==0?-1:1)*(25f+(float)random.NextDouble()*35f);
        float pitch=-8f+(float)random.NextDouble()*22f;
        float phase=age-cycle*cycleSeconds-starts;
        float amount=Mathf.SmoothStep(0,1,Mathf.Clamp01(phase/turnSeconds))
            *(1-Mathf.SmoothStep(0,1,Mathf.Clamp01((phase-turnSeconds-hold)/turnSeconds)));
        head.rotation=model.rotation*Quaternion.Euler(pitch*amount,yaw*amount,0)*headOrientation;
    }
    void OnDestroy(){if(active==this)active=null;if(material!=null)Destroy(material);foreach(var surface in surfaceMaterials)if(surface!=null)Destroy(surface);}
}
