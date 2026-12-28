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
    public const float Duration = 60f, StepInterval = 5f, Height = 1600f;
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
    Quaternion headRest;
    Quaternion modelRest;
    Renderer lens;
    Transform beam;
    Light searchlight;
    Mesh beamMesh;
    Material beamMaterial, lensMaterial;
    Vector2 mapMin, mapMax;
    readonly Transform[] gaitBones = new Transform[8];
    readonly Quaternion[] restRotations = new Quaternion[8];
    readonly Vector3[] swingAxes = new Vector3[8];
    Material material;
    readonly System.Collections.Generic.List<Material> surfaceMaterials = new();
    AudioSource steps;
    AudioLowPassFilter lowPass;
    int lastStep = -1;
    bool hasPresented;
    bool Online => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    double Now => Online ? NetworkManager.Singleton.ServerTime.Time : Time.unscaledTimeAsDouble;
    double Begins => Online ? clock.HorizonBegins.Value : offlineBegins;

    // Live and recorded traces use the same replicated start time and endpoints.
    internal float TrackAge => Begins<0 ? -1f : (float)(Now-Begins);
    internal Vector3 TrackCenter => (from+to)*.5f+Vector3.up*(Height*.38f);
    void Awake() { clock=GetComponent<NightTimeManager>(); active=this; }
    void Update()
    {
        if(Online && !clock.IsSpawned)return;
        if(clock.NightEnded){if(body!=null)body.gameObject.SetActive(false);if(beam!=null)beam.gameObject.SetActive(false);return;}
        if(!Online || clock.IsServer)
        {
            if(!NightTransition.BlocksGameplay)elapsedGameplay+=Time.deltaTime;
            if(Begins<0 && (clock.Story ? clock.ShiftSeconds>=180 : elapsedGameplay>=TriggerDelay && SomeoneOutside())) Begin();
        }
        double begins=Begins;
        if(begins<0)return;
        if(Online){from=clock.HorizonFrom.Value;to=clock.HorizonTo.Value;observer=clock.HorizonObserver.Value;}
        float age=(float)(Now-begins);
        if(age<0)return;
        if(age>=Duration){if(body!=null)body.gameObject.SetActive(false);if(beam!=null)beam.gameObject.SetActive(false);return;}
        if(body==null)Build();
        if(body==null)return;
        body.gameObject.SetActive(true);
        if(beam!=null)beam.gameObject.SetActive(true);
        if(presentedBegins!=begins){presentedBegins=begins;hasPresented=false;lastStep=-1;PrepareRoute();}
        body.position=Vector3.Lerp(from,to,age/Duration);
        float sample=age/Duration*(routeHeights.Length-1);
        int segment=Mathf.Min(Mathf.FloorToInt(sample),routeHeights.Length-2);
        var position=body.position;
        position.y=Mathf.Lerp(routeHeights[segment],routeHeights[segment+1],sample-segment);
        body.position=position;
        body.rotation=Quaternion.LookRotation((to-from).normalized+Vector3.ProjectOnPlane(observer-body.position,Vector3.up).normalized*.65f,Vector3.up);
        float fade=Mathf.SmoothStep(0,1,age/8)*Mathf.SmoothStep(0,1,(Duration-age)/12);
        foreach(var surface in surfaceMaterials){
            surface.SetFloat("_Visibility",fade);
            surface.SetFloat("_HazeBottom",body.position.y+Height*.39f);
            surface.SetFloat("_HazeTop",body.position.y+Height*.51f);
        }
        Pose(age);
        SweepLight(age,fade);
        int beat=Mathf.FloorToInt(age/StepInterval);
        // Do not replay old impacts when joining or returning from loading.
        if(!NightTransition.BlocksGameplay && beat!=lastStep && (hasPresented || age-beat*StepInterval<.2f))
        {
            var player=LocalPlayer();
            bool inside=player!=null && player.GetComponent<OxygenSystem>()?.IsInsideBunkerZone()==true;
            lowPass.cutoffFrequency=inside?450:1900;
            steps.volume=fade;
            if(steps.clip!=null)steps.PlayOneShot(steps.clip,clock.Chapter==4 ? 1.65f : (inside?.65f:1f));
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
        mapMin=min;mapMax=max;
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
        if(clock.Story && clock.Westbound) (from,to)=(to,from);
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
        if(!DevPlay.WorldToolsAllowed || active==null || (active.Online && !active.clock.IsSpawned))return false;
        active.Begin();return active.Begins>=0;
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
        var prefab=Resources.Load<GameObject>("Lamplighter");
        if(shader==null||!shader.isSupported||prefab==null){enabled=false;Debug.LogError("Horizon walker model or shader unavailable.");return;}
        body=new GameObject("Distant horizon walker (harmless)").transform;
        body.SetParent(transform,false);
        model=Instantiate(prefab,body,false).transform;
        model.name="Horizon Giant";
        model.localPosition=Vector3.zero;
        foreach(var animator in model.GetComponentsInChildren<Animator>(true))animator.enabled=false;
        foreach(var collider in model.GetComponentsInChildren<Collider>(true)){collider.enabled=false;Destroy(collider);}
        var renderers=model.GetComponentsInChildren<Renderer>(true);
        if(renderers.Length==0){enabled=false;Destroy(body.gameObject);body=null;return;}
        head=Bone("Lantern");
        var lensTransform=Bone("LampGlass");
        if(head==null || lensTransform==null || (lens=lensTransform.GetComponent<Renderer>())==null)
        { Debug.LogError("Horizon spotlight model is missing its lantern.");Destroy(body.gameObject);body=null;enabled=false;return; }
        Vector3 opticalAxis=lens.bounds.center-head.position;
        // Recover the anatomical frame even when the FBX root has an axis conversion.
        Vector3 shoulders=Bone("ArmR").position-Bone("ArmL").position;
        Vector3 up=Vector3.Cross(opticalAxis,shoulders).normalized;
        if(Vector3.Dot(up,head.position-Bone("LegLShin").position)<0) up=-up;
        model.rotation=Quaternion.Inverse(Quaternion.LookRotation(opticalAxis,up))*model.rotation;
        modelRest=model.localRotation;
        Vector3 importedScale=model.localScale;
        var bounds=renderers[0].bounds;
        foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
        // Preserve the requested model scale while normalizing the presentation
        // parent to a horizon-sized creature, independent of imported FBX units.
        body.localScale=Vector3.one*(Height/(8f*Mathf.Max(.01f,bounds.size.y)));
        model.localScale=importedScale*8f;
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
                if(original!=null && (original.name.Contains("hide") || original.name.Contains("ridges") || original.name.Contains("Scar tissue")))
                    surface.mainTexture=Resources.Load<Texture2D>("LamplighterHide");
                else if(original!=null && original.HasProperty("_MainTex"))
                    surface.mainTexture=original.mainTexture;
                surfaceMaterials.Add(surface);slots[i]=surface;
            }
            renderer.sharedMaterials=slots;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            if(renderer is SkinnedMeshRenderer skin)skin.updateWhenOffscreen=true;
        }
        string[] names={"ArmL","ArmR","ArmLShin","ArmRShin","LegL","LegR","LegLShin","LegRShin"};
        for(int i=0;i<names.Length;i++)
        {
            var bone=gaitBones[i]=Bone(names[i]);if(bone==null)continue;
            restRotations[i]=bone.localRotation;
            swingAxes[i]=bone.parent.InverseTransformDirection(body.right).normalized;
        }
        headRest=head.localRotation;
        lensMaterial=new Material(material);
        surfaceMaterials.Add(lensMaterial);
        lens.sharedMaterial=lensMaterial;
        beamMaterial=new Material(Resources.Load<Shader>("HorizonSearchlight"));
        beam=new GameObject("Horizon searchlight beam").transform;
        beam.SetParent(transform,false);
        var vertices=new Vector3[66];var colors=new Color[66];var triangles=new int[192];
        for(int i=0;i<=32;i++)
        {
            float angle=i*Mathf.PI/16;
            var ring=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
            vertices[2*i]=ring*.025f; vertices[2*i+1]=ring*.22f+Vector3.forward;
            colors[2*i]=Color.white;colors[2*i+1]=new Color(1,1,1,.25f);
            if(i==32)continue;
            int k=i*6,v=i*2;
            triangles[k]=v;triangles[k+1]=v+1;triangles[k+2]=v+2;
            triangles[k+3]=v+2;triangles[k+4]=v+1;triangles[k+5]=v+3;
        }
        beamMesh=new Mesh{vertices=vertices,triangles=triangles,colors=colors};
        beam.gameObject.AddComponent<MeshFilter>().sharedMesh=beamMesh;
        beam.gameObject.AddComponent<MeshRenderer>().sharedMaterial=beamMaterial;
        searchlight=beam.gameObject.AddComponent<Light>();
        searchlight.type=LightType.Spot;searchlight.spotAngle=25;searchlight.innerSpotAngle=17;
        searchlight.color=new Color(1,.82f,.58f);searchlight.intensity=10;
        searchlight.renderMode=LightRenderMode.Auto;
        searchlight.shadows=LightShadows.None;
        var audio=new GameObject("Distant footfalls");audio.transform.SetParent(body,false);
        steps=audio.AddComponent<AudioSource>();steps.playOnAwake=false;steps.priority=18;steps.spatialBlend=clock.Chapter==4 ? .1f : .35f;steps.dopplerLevel=0;steps.minDistance=800;steps.maxDistance=15000;steps.rolloffMode=AudioRolloffMode.Linear;
        steps.clip=Resources.Load<AudioClip>("HorizonFootstep");lowPass=audio.AddComponent<AudioLowPassFilter>();
    }
    void Pose(float age)
    {
        float cycle=age*Mathf.PI/StepInterval+Mathf.PI*.5f;
        model.localRotation=Quaternion.Euler(Mathf.Sin(cycle*2)*.6f,0,Mathf.Sin(cycle)*1.2f)*modelRest;
        for(int i=0;i<gaitBones.Length;i++)
        {
            if(gaitBones[i]==null)continue;
            float phase=cycle+((i==0||i==2||i==5||i==7)?Mathf.PI:0);
            float angle=(i==2||i==3||i==6||i==7)?Mathf.Max(0,Mathf.Sin(phase))*19:Mathf.Sin(phase)*14;
            gaitBones[i].localRotation=Quaternion.AngleAxis(angle,swingAxes[i])*restRotations[i];
        }
    }
    void SweepLight(float age,float fade)
    {
        if(head==null || lens==null || beam==null)return;
        // A shared event time produces the same map sweep for every player.
        if(mapMin==mapMax) BunkerTablet.TryGetMapBounds(gameObject.scene,out mapMin,out mapMax);
        float x=Mathf.Lerp(mapMin.x,mapMax.x,.5f+.32f*Mathf.Sin(age*.11f));
        float z=Mathf.Lerp(mapMin.y,mapMax.y,.44f+.20f*Mathf.Sin(age*.07f+1));
        Vector3 target=NightTimeManager.WeatherGround(new Vector3(x,0,z));
        head.localRotation=headRest;
        Vector3 direction=(target-head.position).normalized;
        Vector3 forward=(lens.bounds.center-head.position).normalized;
        if(direction.sqrMagnitude<.01f || forward.sqrMagnitude<.01f)return;
        head.rotation=Quaternion.FromToRotation(forward,direction)*head.rotation;
        Vector3 start=lens.bounds.center;
        float length=Vector3.Distance(start,target);
        beam.SetPositionAndRotation(start,Quaternion.LookRotation(direction));
        beam.localScale=Vector3.one*length;
        searchlight.range=length*2.5f;
        searchlight.intensity=1.3f*fade;
        lensMaterial.SetColor("_LampEmission",new Color(.38f,.32f,.22f));
        beamMaterial.SetColor("_Tint",new Color(.8f,.78f,.68f,.009f*fade));
    }
    void OnDestroy(){if(active==this)active=null;if(material!=null)Destroy(material);foreach(var surface in surfaceMaterials)if(surface!=null)Destroy(surface);if(beamMaterial!=null)Destroy(beamMaterial);if(beamMesh!=null)Destroy(beamMesh);}
}
