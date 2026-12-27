using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

// Night clock owns snapshots so late joiners get the same giant and beam.
public sealed class Lamplighter : MonoBehaviour
{
    const float Range = 78f, Memory = 15f;
    static Lamplighter active;
    NightTimeManager clock;
    GameObject body;
    Transform roof, head;
    Renderer lens;
    Vector3 station, entrance, destination, lastSeen, aim, previousPosition;
    bool hasEntrance;
    Collider bunker;
    readonly List<Material> hideMaterials = new List<Material>();
    PlayerController victim;
    float lostTime, nextScan, nextWaypoint, nextSnapshot, gravity, stride;
    CharacterController motor;
    readonly TerrainRockRoute route = new TerrainRockRoute();
    readonly List<Transform> joints = new List<Transform>();
    readonly List<Quaternion> rest = new List<Quaternion>();
    Quaternion headRest;
    Light lamp;
    AudioSource footfalls, ballast;
    AudioClip step, catchTone;
    bool wasLocked;
    AudioSource SpatialSource(Transform origin, float near, float far)
    {
        var source=origin.gameObject.AddComponent<AudioSource>();
        source.playOnAwake=false; source.spatialBlend=1; source.dopplerLevel=0;
        source.minDistance=near; source.maxDistance=far;
        source.rolloffMode=AudioRolloffMode.Linear;
        return source;
    }
    Camera playerView;
    PlayerController viewer;
    Material lensMaterial, beamMaterial;
    Mesh beamMesh;
    Transform beam;
    bool Online => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

    void Start()
    {
        clock = GetComponent<NightTimeManager>();
        active = this;
        var powerbox = GameObject.Find("Powerbox");
        if (!powerbox) { enabled = false; return; }
        station = powerbox.transform.position;
        var zone=GameObject.FindGameObjectWithTag("Bunker");
        if(zone) bunker=zone.GetComponent<Collider>();
        // The station roof is a rotated cube. Its local Y/Z axes span the floor.
        foreach (var box in FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
            if (box.name == "Cube (14)" && Vector3.Distance(box.transform.position, station) < 8f)
                roof = box.transform;
        foreach (var door in FindObjectsByType<TeleportOnTouch>(FindObjectsSortMode.None))
            if (door.enableFlashlightOnTeleport && door.teleportDestination)
            { entrance = door.teleportDestination.position; hasEntrance = true; break; }
        body = new GameObject("Lamplighter");
        body.transform.SetParent(transform, true);
        var spawn = station + new Vector3(18, 0, 17);
        foreach (var t in Terrain.activeTerrains)
            if (t.terrainData.bounds.Contains(new Vector3(spawn.x-t.transform.position.x, t.terrainData.bounds.center.y, spawn.z-t.transform.position.z)))
            { spawn.y = t.SampleHeight(spawn) + t.transform.position.y + .1f; break; }
        body.transform.position = previousPosition = spawn;
        motor = body.AddComponent<CharacterController>();
        motor.radius = 1.25f; motor.height = 8f; motor.center = Vector3.up * 4.05f;
        motor.minMoveDistance = 0; motor.enabled = false;
        BuildVisual();
        footfalls=SpatialSource(body.transform,4,74);
        ballast=SpatialSource(head,2,46);
        step=Resources.Load<AudioClip>("LamplighterStep");
        catchTone=Resources.Load<AudioClip>("LamplighterCatch");
        ballast.clip=Resources.Load<AudioClip>("LamplighterHum");
        ballast.volume=.15f;ballast.loop=true;ballast.Play();
    }

    void BuildVisual()
    {
        var model = Instantiate(Resources.Load<GameObject>("Lamplighter"), body.transform).transform;
        foreach (var part in model.GetComponentsInChildren<Transform>(true))
        {
            if (part.name == "Lantern") head = part;
            if (part.name == "LampGlass") lens = part.GetComponent<Renderer>();
            if (part.name.StartsWith("Arm") || part.name.StartsWith("Leg"))
            { joints.Add(part); rest.Add(part.localRotation); }
        }
        var hideTexture=Resources.Load<Texture2D>("LamplighterHide");
        var normal=Resources.Load<Texture2D>("LamplighterHideNormal");
        var replacements=new Dictionary<Material,Material>();
        foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>())
        {
            var slots=renderer.sharedMaterials;
            for(int i=0;i<slots.Length;i++)
            {
                var source=slots[i];
                if(!source || !(source.name.Contains("hide") || source.name.Contains("ridges") || source.name.Contains("Scar tissue"))) continue;
                if(!replacements.TryGetValue(source,out var skin))
                {
                    skin=new Material(Resources.Load<Shader>("LamplighterSkin"));
                    skin.mainTexture=hideTexture; skin.SetTexture("_BumpMap",normal);

                    skin.SetFloat("_Glossiness",source.name.Contains("hide")?.31f:.46f);
                    skin.color=source.name.Contains("Scar")?new Color(.92f,.52f,.49f):Color.white;
                    replacements.Add(source,skin);hideMaterials.Add(skin);
                }
                slots[i]=skin;
            }
            renderer.sharedMaterials=slots;
        }
        Vector3 opticalAxis = lens.bounds.center - head.position;
        model.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.ProjectOnPlane(opticalAxis,Vector3.up), Vector3.forward,Vector3.up),Vector3.up) * model.rotation;
        model.localScale *= 1.36f / opticalAxis.magnitude;
        model.position += body.transform.TransformPoint(new Vector3(0,9.6f,1.9f)) - head.position;
        headRest = head.localRotation;
        lensMaterial = new Material(Resources.Load<Shader>("LamplighterLight"));
        lensMaterial.SetColor("_Tint", new Color(1.8f,1.54f,1.02f,1));
        lens.sharedMaterial = lensMaterial;
        lamp = new GameObject("Searchlight").AddComponent<Light>();
        lamp.transform.SetParent(body.transform, true);
        lamp.type = LightType.Spot; lamp.range = Range; lamp.spotAngle = 31; lamp.innerSpotAngle = 19;
        lamp.color = new Color(1,.87f,.65f); lamp.intensity = 14; lamp.shadows = LightShadows.Soft;
        beam = new GameObject("Dust in searchlight").transform; beam.SetParent(lamp.transform,false);
        beamMaterial = new Material(lensMaterial);
        beamMaterial.SetColor("_Tint",new Color(1,.85f,.57f,.055f));
        var verts = new Vector3[66]; var colors = new Color[66]; var tris = new int[192];
        for (int i=0;i<=32;i++)
        {
            float a=i*Mathf.PI/16; var ring=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
            verts[2*i]=ring*.95f; verts[2*i+1]=ring*12+Vector3.forward*55;
            colors[2*i]=Color.white; colors[2*i+1]=new Color(1,1,1,0);
            if(i==32) continue;
            int k=i*6,v=i*2; tris[k]=v;tris[k+1]=v+1;tris[k+2]=v+2;
            tris[k+3]=v+2;tris[k+4]=v+1;tris[k+5]=v+3;
        }
        beamMesh = new Mesh {vertices=verts,triangles=tris,colors=colors};
        beam.gameObject.AddComponent<MeshFilter>().sharedMesh=beamMesh;
        beam.gameObject.AddComponent<MeshRenderer>().sharedMaterial=beamMaterial;
    }

    bool Sheltered(PlayerController p)
    {
        var oxygen=p.GetComponent<OxygenSystem>();
        if (DevPlay.HiddenFromMonsters(p) || !oxygen || oxygen.IsDead() || oxygen.IsInsideBunkerZone()) return true;
        if (!roof) return false;
        var at=roof.InverseTransformPoint(p.transform.position);
        float below=roof.position.y-p.transform.position.y;
        return below>0 && below<7 && Mathf.Abs(at.y)<.5f && Mathf.Abs(at.z)<.5f;
    }

    internal static bool TryCall(Component enemy, Vector3 position, out PlayerController target)
    {
        target=null;
        if (!active || !active.isActiveAndEnabled || !active.victim || active.clock.NightEnded ||
            enemy.gameObject.scene!=active.gameObject.scene || active.Sheltered(active.victim)) return false;
        if (active.hasEntrance && Vector3.Distance(position,active.entrance)<9f) return false;
        if (enemy is ZombieAI z && z.roamDestinationTarget &&
            Vector3.Distance(position,z.roamDestinationTarget.position)<=z.bunkerReachedDistance) return false;
        if(active.bunker && (active.bunker.ClosestPoint(position)-position).sqrMagnitude < .16f) return false;
        target=active.victim;
        return true;
    }

    void Update()
    {
        if (!body || (Online && !clock.IsSpawned)) return;
        if (clock.InEpilogue) { victim=null; body.SetActive(false); return; }
        if (clock.NightEnded || NightTransition.BlocksGameplay) { victim=null; return; }
        if (!Online || clock.IsServer)
        {
            motor.enabled=true;
            Think();
            if (Online && Time.time>=nextSnapshot)
            {
                nextSnapshot=Time.time+.08f;
                clock.LampPosition.Value=body.transform.position;
                clock.LampYaw.Value=body.transform.eulerAngles.y;
                clock.LampAim.Value=aim;
                clock.LampLocked.Value=victim!=null;
            }
        }
        else
        {
            motor.enabled=false;
            if (clock.LampPosition.Value==Vector3.zero) return;
            float t=1-Mathf.Exp(-18*Time.deltaTime);
            body.transform.position=Vector3.Lerp(body.transform.position,clock.LampPosition.Value,t);
            body.transform.rotation=Quaternion.Slerp(body.transform.rotation,Quaternion.Euler(0,clock.LampYaw.Value,0),t);
            aim=clock.LampAim.Value;
        }
        Pose();
    }

    void Think()
    {
        Vector3 eye=head.position;
        if(victim && Sheltered(victim)) victim=null;
        if (!victim && Time.time>=nextScan)
        {
            nextScan=Time.time+.14f;
            float best=Range;
            foreach(var p in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            {
                Vector3 point=p.transform.position+Vector3.up, d=point-eye;
                if (d.magnitude>=best || Vector3.Dot(body.transform.forward,d.normalized)<.83f ||
                    Sheltered(p) || !Yeller.ClearSight(eye,point,body.transform,p.transform)) continue;
                victim=p; best=d.magnitude; lastSeen=point; lostTime=0;
            }
        }
        if(victim)
        {
            var point=victim.transform.position+Vector3.up;
            if(Vector3.Distance(eye,point)<=Range && Yeller.ClearSight(eye,point,body.transform,victim.transform))
            { lastSeen=point;lostTime=0; }
            else if((lostTime+=Time.deltaTime)>=Memory) victim=null;
        }
        if (!victim && (Time.time>=nextWaypoint || Vector3.ProjectOnPlane(destination-body.transform.position,Vector3.up).magnitude<3))
        {
            float a=Random.Range(0,Mathf.PI*2);
            destination=station+new Vector3(Mathf.Sin(a)*36,0,Mathf.Cos(a)*27);
            nextWaypoint=Time.time+14;
        }
        Vector3 goal=victim?lastSeen:destination;
        Vector3 delta=Vector3.ProjectOnPlane(goal-body.transform.position,Vector3.up);
        Vector3 dir=delta.normalized;
        var nav=TerrainRockNavigation.ForScene(gameObject.scene);
        if(nav!=null && nav.Ready) dir=route.Direction(motor,goal,dir);
        if(dir.sqrMagnitude>.01f && delta.magnitude>2)
            body.transform.rotation=Quaternion.RotateTowards(body.transform.rotation,Quaternion.LookRotation(dir),65*Time.deltaTime);
        gravity=motor.isGrounded?-2:Mathf.Max(-35,gravity-24*Time.deltaTime);
        motor.Move(((delta.magnitude>(victim?7:2)?dir*(victim?5:2.8f):Vector3.zero)+Vector3.up*gravity)*Time.deltaTime);
        aim=victim?lastSeen:head.position+body.transform.forward*29-Vector3.up*7;
    }

    void Pose()
    {
        float moved=Vector3.ProjectOnPlane(body.transform.position-previousPosition,Vector3.up).magnitude;
        previousPosition=body.transform.position;
        int previousBeat=Mathf.FloorToInt((stride+Mathf.PI*.5f)/Mathf.PI);
        stride+=Mathf.Min(1,moved)*1.2f;
        int beat=Mathf.FloorToInt((stride+Mathf.PI*.5f)/Mathf.PI);
        if(beat!=previousBeat && moved<2f)
        {
            footfalls.pitch=(beat%2==0)?.88f:1.03f;
            footfalls.PlayOneShot(step,.8f);
        }
        bool locked=Online ? clock.LampLocked.Value : victim!=null;
        if(locked && !wasLocked) ballast.PlayOneShot(catchTone,3f);
        wasLocked=locked;
        ballast.pitch=Mathf.MoveTowards(ballast.pitch,locked?1.25f:1f,Time.deltaTime);
        for(int i=0;i<joints.Count;i++)
        {
            var j=joints[i];j.localRotation=rest[i];
            bool opposite=j.name.StartsWith("ArmL") || j.name.StartsWith("LegR");
            float wave=Mathf.Sin(stride+(opposite?Mathf.PI:0));
            float angle=j.name.EndsWith("Shin")?Mathf.Max(0,wave)*19:wave*14;
            j.rotation=Quaternion.AngleAxis(angle,body.transform.right)*j.rotation;
        }
        if (!playerView || !playerView.isActiveAndEnabled)
        {
            playerView=Camera.main;
            viewer=playerView ? playerView.GetComponentInParent<PlayerController>() : null;
        }
        float dust=viewer ? clock.DustDensity(viewer) : 0f;
        lensMaterial.SetFloat("_Dust",dust);
        beamMaterial.SetFloat("_Dust",dust);
        head.localRotation=headRest;
        Vector3 direction=(aim-head.position).normalized;
        if(direction.sqrMagnitude<.1f) direction=body.transform.forward;
        head.rotation=Quaternion.FromToRotation((lens.bounds.center-head.position).normalized,direction)*head.rotation;
        lamp.transform.SetPositionAndRotation(lens.bounds.center+direction*.08f,Quaternion.LookRotation(direction));
        float reach=Physics.Raycast(lamp.transform.position,direction,out var hit,55,~0,QueryTriggerInteraction.Ignore)?Mathf.Max(.5f,hit.distance):55;
        beam.localScale=new Vector3(reach/55,reach/55,reach/55);
    }

    void OnDestroy()
    {
        if(active==this)active=null;
        foreach(var material in hideMaterials)Destroy(material);
        if(beamMesh)Destroy(beamMesh);
        if(lensMaterial)Destroy(lensMaterial);
        if(beamMaterial)Destroy(beamMaterial);
    }
}

