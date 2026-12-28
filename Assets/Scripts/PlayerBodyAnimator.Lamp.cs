using UnityEngine;

public partial class PlayerBodyAnimator
{
    Transform lampMount;
    Light helmetSpot;
    Renderer lens;
    Material lensGlass;
    bool glowing;

    void BindLamp()
    {
        var head=lookBones[4];
        if (!head || lampMount && lampMount.parent==head) return;
        foreach (var source in GetComponentsInChildren<Light>(true))
            if (source.type==LightType.Spot) { helmetSpot=source; break; }
        if (!helmetSpot) return;
        if (lampMount) Destroy(lampMount.gameObject);
        lampMount=new GameObject("Helmet flashlight").transform;
        lampMount.SetParent(head,false);
        // Bip001 Head has local -X toward the crown, +Y toward the visor.
        lampMount.localPosition=new Vector3(-.156f,.015f,-.204f);
        lampMount.localRotation=Quaternion.LookRotation(Vector3.up,Vector3.left);
        lampMount.localScale=Vector3.one*.77f;
        var body=visualRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
        Color rubber=new Color(.075f,.085f,.09f);
        Color titanium=new Color(.46f,.47f,.43f);
        Renderer Part(string label,Vector3 center,Vector3 size,Color paint,bool tube=true)
        {
            var part=GameObject.CreatePrimitive(tube?PrimitiveType.Cylinder:PrimitiveType.Cube);
            part.name=label;
            part.GetComponent<Collider>().enabled=false;
            part.layer=body?body.gameObject.layer:head.gameObject.layer;
            part.transform.SetParent(lampMount,false);
            part.transform.localPosition=center;
            part.transform.localScale=size;
            if (tube) part.transform.localRotation=Quaternion.Euler(90,0,0);
            var mesh=part.GetComponent<Renderer>();
            var block=new MaterialPropertyBlock();
            block.SetColor("_Color",paint);
            mesh.SetPropertyBlock(block);
            return mesh;
        }
        Part("Helmet saddle",new Vector3(-.051f,0,-.008f),new Vector3(.096f,.092f,.126f),rubber,false);
        Part("Rail clip",new Vector3(-.028f,0,-.012f),new Vector3(.048f,.069f,.09f),titanium,false);
        Part("Battery barrel",Vector3.zero,new Vector3(.082f,.091f,.082f),rubber);
        Part("Rear cap",Vector3.back*.087f,new Vector3(.089f,.014f,.089f),titanium);
        Part("Safety band",Vector3.forward*.046f,new Vector3(.089f,.009f,.089f),new Color(1,.32f,.04f));
        Part("Reflector",Vector3.forward*.083f,new Vector3(.109f,.027f,.109f),titanium);
        Part("Shroud",Vector3.forward*.108f,new Vector3(.115f,.012f,.115f),rubber);
        lens=Part("Lens",Vector3.forward*.12f,new Vector3(.091f,.002f,.091f),new Color(.25f,.34f,.38f));
        GetComponent<FirstPersonHeadVisibility>()?.SetHelmetParts(lampMount.GetComponentsInChildren<MeshRenderer>());
        lens.SetPropertyBlock(null);
        if (!lensGlass)
        {
            lensGlass=new Material(lens.sharedMaterial);
            lensGlass.color=new Color(.25f,.34f,.38f);
            lensGlass.EnableKeyword("_EMISSION");
        }
        lens.sharedMaterial=lensGlass;
        glowing=!helmetSpot.isActiveAndEnabled;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    internal bool LampAligned { get; private set; }
#endif
    void AimLamp()
    {
        if (!lampMount || !helmetSpot) return;
        // Keep the original light and replicated switch. Aim along the sight
        // line so animation bob never steers the owner's flashlight controls.
        var aim=transform.rotation*Quaternion.Euler(player.GetCameraPitch(),0,0);
        helmetSpot.transform.SetPositionAndRotation(lampMount.TransformPoint(0,0,.124f),aim);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Observe the animated skeleton after the pose is applied, before Update restores it.
        LampAligned=helmetSpot.isActiveAndEnabled &&
            Vector3.Distance(lampMount.TransformPoint(0,0,.124f),helmetSpot.transform.position)<.01f;
#endif
        if (glowing==helmetSpot.isActiveAndEnabled) return;
        glowing=helmetSpot.isActiveAndEnabled;
        lensGlass.SetColor("_EmissionColor",glowing?new Color(4.2f,4.5f,5f):Color.black);
    }

    void OnDestroy() { if (lensGlass) Destroy(lensGlass); }
}
