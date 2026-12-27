using System.Collections.Generic;
using UnityEngine;
using TMPro;

// The lower copy is a shell of scene meshes, never a second set of NGO
// entities, terminals, triggers or active lights.
internal sealed class StoryWorld : MonoBehaviour
{
    internal static readonly Vector3 Home=new Vector3(2186.35f,77.46f,1217.28f);
    internal static readonly Vector3 Down=Vector3.down*170;
    internal static readonly Vector3 Entry=new Vector3(2189.78f,60.64f,1223.72f)+Down;
    internal static readonly Vector3 Exit=new Vector3(2189,60,1232)+Down;
    internal static readonly Vector3 Wall=new Vector3(2142,61,1211)+Down;
    internal static bool AtCorner(Vector3 p,float margin=0) =>
        p.y<-94 && p.x<2149+margin && p.x>2121-margin && p.z<1223+margin && p.z>1208-margin;
    internal static Vector3 Ground(Vector3 p) => NightTimeManager.WeatherGround(p,Terrain.activeTerrains);
    internal static Vector3 FindLid()
    {
        for(int i=0;i<64;i++)
        {
            float a=i*2.4f;
            var p=Ground(Home+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*510);
            if (Mathf.Abs(Ground(p+Vector3.back*6).y-p.y)>1.6f ||
                Mathf.Abs(Ground(p+Vector3.right*4).y-p.y)>1.6f) continue;
            if (!Physics.CheckSphere(p+Vector3.up*4.4f,4,-1,QueryTriggerInteraction.Ignore)) return p;
        }
        return Ground(Home+Vector3.right*510);
    }

    readonly List<Object> owned=new List<Object>();
    Material rust, black, tissue, chalk, sand;
    Transform root;
    void Awake()
    {
        root=new GameObject("Survey detail").transform;
        root.SetParent(transform,false);
        rust=Surface(new Color(.38f,.13f,.045f));
        tissue=Surface(new Color(.23f,.036f,.021f));
        black=Surface(new Color(.036f,.03f,.029f));
        chalk=Surface(new Color(.66f,.51f,.32f));
        sand=Surface(new Color(.44f,.20f,.105f));
    }
    void OnDestroy(){foreach(var item in owned)if(item)Destroy(item);}
    Material Surface(Color c)
    {
        var m=new Material(Shader.Find("Standard")){color=c};m.SetFloat("_Glossiness",.17f);owned.Add(m);return m;
    }
    GameObject Part(Vector3 p,Vector3 scale,Material mat,PrimitiveType type=PrimitiveType.Cube,bool solid=false)
    {
        var g=GameObject.CreatePrimitive(type);var t=g.transform;t.SetParent(root,false);
        t.position=p;t.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=mat;
        if(!solid)g.GetComponent<Collider>().enabled=false;
        return g;
    }
    void Rod(Vector3 a,Vector3 b,float r,Material mat)
    {
        var g=Part((a+b)/2,new Vector3(r,Vector3.Distance(a,b)/2,r),mat,PrimitiveType.Cylinder);
        g.transform.up=b-a;
    }
    internal Light Lamp(Vector3 p,Color color,float power,float range)
    {
        var light=new GameObject("Service light").AddComponent<Light>();
        light.transform.SetParent(root,false);light.transform.position=p;
        light.range=range;light.color=color;light.intensity=power;
        return light;
    }

    internal void Clues(NightTimeManager clock)
    {
        int seed=clock.Record.seed;
        var options=new List<int>{2,3,4,5,6,7,8};
        var roll=new System.Random(seed);
        bool active=false;
        for(int i=0;i<3;i++)
        {
            int slot=roll.Next(options.Count);
            if(clock.Chapter==options[slot])active=true;
            options.RemoveAt(slot);
        }
        if (!active) return;
        var radio=clock.radio.position+Vector3.right*.54f;
        switch(clock.Chapter)
        {
            case 2:
                for(int i=-3;i<=3;i++)
                    Part(radio+new Vector3(0,-1.1f,i*.32f),Vector3.one*.16f,i<1?rust:black,PrimitiveType.Sphere);
                break;
            case 3:
                var drill=FindFirstObjectByType<DrillSystem>();
                if(drill && drill.drillButton)
                    for(int i=0;i<16;i++)Part(drill.drillButton.position+new Vector3(.22f*Mathf.Cos(i*.393f),.1f,.22f*Mathf.Sin(i*.393f)),Vector3.one*.068f,rust,PrimitiveType.Sphere);
                break;
            case 4:
                // A second, dimmer disc is briefly visible in the giant's sky.
                var moon=Part(Home+new Vector3(170,445,770),Vector3.one*45,sand,PrimitiveType.Sphere);
                moon.name="Occultation";skyClue=moon;moon.SetActive(false);
                break;
            case 5:
                for(int i=0;i<7;i++)Part(radio+new Vector3(0,-.7f,.05f*i),new Vector3(.04f,.13f,.014f),chalk);
                break;
            case 6:
                var box=PowerSystem.Instance.powerBoxTransform;
                for(int i=0;i<4;i++)Part(box.position+new Vector3(0,i*.075f-.8f,0),new Vector3(2.1f,.06f,1.5f-i*.21f),rust);
                break;
            case 7:
                for(int i=0;i<22;i++)Part(Ground(clock.SurveyPoint+Vector3.right*i*1.5f)+Vector3.up*.015f,new Vector3(1.51f,.06f,.73f),sand);
                break;
            case 8:
                var p=Ground(Home+new Vector3(-43,0,-41));
                for(int i=0;i<3;i++)Part(p+Vector3.right*i*1.3f,new Vector3(.18f,4,.18f),black);
                break;
        }
    }
    internal GameObject skyClue;
    internal void Build(Vector3 lid,PlayerController actor)
    {
        var room=new Bounds(new Vector3(2161,61,1226),new Vector3(92,12,50));
        foreach(var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if(!r.enabled || !r.TryGetComponent<MeshFilter>(out var src) || !src.sharedMesh ||
               r.GetComponentInParent<PlayerController>() || r.GetComponentInParent<Canvas>())continue;
            var t=r.transform;
            bool hatch=(r.bounds.center-Home).sqrMagnitude<12;
            if (!hatch && !room.Contains(r.bounds.center))continue;
            if (!hatch && t.root.name!="_Level" && r.bounds.center.x<2152 && r.bounds.center.z<1224) continue;
            var dst=new GameObject(t.name);
            dst.transform.SetParent(root,false);
            dst.transform.SetPositionAndRotation(t.position+(hatch?lid-Home+Vector3.up*.25f:Down),t.rotation);
            dst.transform.localScale=t.lossyScale;
            dst.AddComponent<MeshFilter>().sharedMesh=src.sharedMesh;
            var mesh=dst.AddComponent<MeshRenderer>();mesh.sharedMaterials=r.sharedMaterials;
            if(hatch || r.bounds.size.magnitude<.55f || r.bounds.size.magnitude>60)continue;
            if (t.root.name=="_Level" || r.GetComponent<Collider>())
                dst.AddComponent<MeshCollider>().sharedMesh=src.sharedMesh;
        }
        // Solid safety slab and perimeter close gaps in the original modular collision.
        Part(new Vector3(2161,57.81f,1226)+Down,new Vector3(92,.4f,50),black,PrimitiveType.Cube,true);
        foreach(int side in new[]{-1,1}){
            Part(new Vector3(2161+45*side,61,1226)+Down,new Vector3(1,8,50),black,PrimitiveType.Cube,true);
            Part(new Vector3(2161,61,1226+24*side)+Down,new Vector3(92,8,1),black,PrimitiveType.Cube,true);
        }
        // Keep the lower doorway open, add a return ladder.
        for(int i=0;i<12;i++)Rod(Exit+new Vector3(-1,i*.5f-1,1),Exit+new Vector3(1,i*.5f-1,1),.1f,rust);
        for(int i=-1;i<=1;i+=2)Rod(Exit+new Vector3(i,-2,1),Exit+new Vector3(i,5,1),.13f,rust);
        for(int i=0;i<33;i++){
            float a=i*2.39996f;
            Part(lid+new Vector3(Mathf.Sin(a)*3,-.06f,Mathf.Cos(a)*3),new Vector3(1.8f,.34f+(i%5)*.06f,1.5f),sand,PrimitiveType.Sphere);
        }
        // Raised oxidized rim, inset seams and a manual pull on the abandoned hatch.
        for(int side=-1;side<=1;side+=2)
        {
            Part(lid+new Vector3(2.27f*side,.64f,0),new Vector3(.15f,.16f,4.6f),rust);
            Part(lid+new Vector3(0,.64f,2.27f*side),new Vector3(4.6f,.16f,.15f),rust);
            Rod(lid+new Vector3(-.6f,.6f,side*.45f),lid+new Vector3(-.6f,1.02f,side*.45f),.14f,black);
        }
        Part(lid+new Vector3(0,.59f,0),new Vector3(4.5f,.11f,4.5f),rust);
        Part(lid+new Vector3(0,.66f,0),new Vector3(4.23f,.05f,4.23f),sand);
        Rod(lid+new Vector3(-.6f,1.02f,-.46f),lid+new Vector3(-.6f,1.02f,.46f),.15f,black);
        Part(Wall,new Vector3(11,6,.18f),black,PrimitiveType.Cube,true);
        var lettering=new GameObject("Handwriting").AddComponent<TextMeshPro>();
        lettering.transform.SetParent(root,false);
        lettering.transform.SetPositionAndRotation(Wall+new Vector3(0,.95f,.13f),Quaternion.Euler(0,180,-3));
        lettering.rectTransform.sizeDelta=new Vector2(10,3);
        lettering.alignment=TextAlignmentOptions.Center;lettering.fontSize=9;
        lettering.fontStyle=FontStyles.Bold|FontStyles.Italic;
        lettering.color=new Color(.83f,.23f,.11f);lettering.text="THEY NEVER CAME";
        lettering.ForceMeshUpdate();
        var info=lettering.textInfo;
        for(int i=0;i<info.characterCount;i++){
            var c=info.characterInfo[i]; if(!c.isVisible)continue;
            var v=info.meshInfo[c.materialReferenceIndex].vertices;
            for(int j=0;j<4;j++)v[c.vertexIndex+j].y+=Mathf.Sin(i*21+j*.9f)*.08f;
        }
        lettering.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
        for(int i=0;i<19;i++){
            float length=.18f+.65f*Mathf.Abs(Mathf.Sin(i*3.8f));
            Part(Wall+new Vector3(i*.39f-3.6f,.7f-length/2,.127f),new Vector3(.015f,length,.009f),tissue);
        }
        Lamp(Wall+new Vector3(0,1,3),new Color(1,.29f,.18f),1.1f,10);
        Lamp(Wall+new Vector3(-3,1,5),new Color(.50f,.71f,.95f),4,11);
        Lamp(Wall+new Vector3(3,1,4),new Color(.97f,.52f,.34f),3.4f,10);
        Lamp(Exit+Vector3.up*2,new Color(.6f,.24f,.12f),1.5f,10);
        Lamp(Wall+new Vector3(2,1,17),new Color(.56f,.22f,.11f),1.1f,12);
        Bodies(actor);
    }

    void Bodies(PlayerController actor)
    {
        // Bake the production astronaut once. All seven remains share the suit geometry.
        var model=new GameObject("Survey crew 01");model.transform.SetParent(root,false);
        foreach(var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if(!skin.sharedMesh || skin.sharedMesh.vertexCount<120 || skin.GetComponentInParent<Camera>())continue;
            var mesh=new Mesh();skin.BakeMesh(mesh,true);owned.Add(mesh);
            var part=new GameObject("Pressure suit");part.transform.SetParent(model.transform,false);
            part.transform.localPosition=actor.transform.InverseTransformPoint(skin.transform.position);
            part.transform.localRotation=Quaternion.Inverse(actor.transform.rotation)*skin.transform.rotation;
            part.AddComponent<MeshFilter>().sharedMesh=mesh;part.AddComponent<MeshRenderer>().sharedMaterials=skin.sharedMaterials;
        }
        model.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        var bounds=new Bounds();
        foreach(var r in model.GetComponentsInChildren<Renderer>())bounds.Encapsulate(r.bounds);
        #if DEVELOPMENT_BUILD
        Debug.Log("[Survey] baked suit "+bounds+" parts="+model.transform.childCount);
        #endif
        var suits=new GameObject[7];suits[0]=model;
        for(int i=1;i<7;i++) suits[i]=Instantiate(model,root);
        for(int i=0;i<7;i++)
        {
            var suit=suits[i].transform;suit.name="Survey crew 0"+(i+1);
            var pos=Wall+new Vector3((i%4-1.5f)*2.1f+(i/4)*1.1f,-2.03f,1.7f+(i/4)*3.2f+.4f*Mathf.Sin(i));
            var q=Quaternion.Euler(86+i%3*7,-35+i*47,180);
            if(i==1||i==3){q=Quaternion.Euler(-34,i*16,-12);pos.y+=.48f;}
            float ratio=2.4f/Mathf.Max(1,bounds.size.y);
            suit.localScale=Vector3.one*ratio;
            suit.SetPositionAndRotation(pos-q*(bounds.center*ratio),q);
            var neck=pos+q*Vector3.up*.86f;
            if(model.transform.childCount==0)
            {
                Part(pos,new Vector3(.85f,1.42f,.65f),chalk,PrimitiveType.Capsule).transform.rotation=q;
                Part(neck,Vector3.one*.74f,chalk,PrimitiveType.Sphere);
            }
            for(int j=0;j<5+i;j++){
                Vector3 a=Vector3.up*.08f+new Vector3(Mathf.Sin(i+j*2.3f),.55f+.33f*Mathf.Cos(j),Mathf.Cos(j*2.3f));
                var start=Vector3.Lerp(neck,pos,.08f*j);
                var k=start+a*(.18f+.06f*(j%3));
                Part(k,Vector3.one*(.21f+.06f*(j%4)),j%3==0?black:tissue,PrimitiveType.Sphere);
                var end=k+a*.33f+Vector3.up*.19f;
                Rod(k,end,.098f,tissue);Rod(end,end+a*.17f+Vector3.left*.22f,.036f,black);
            }
        }
    }
}
