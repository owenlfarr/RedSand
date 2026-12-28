using UnityEngine;

public sealed partial class DrillSystem
{
    Transform fieldStand, cradle;
    float extension;
    static readonly Color Graphite = new Color(.115f,.135f,.145f);
    static readonly Color Alloy = new Color(.44f,.48f,.48f);
    static readonly Color SafetyOrange = new Color(.93f,.34f,.055f);

    void SetFieldStand(DrillRelocationSnapshot state)
    {
        if (!fieldStand || !fieldStand.gameObject.activeSelf)
        {
            if (fieldStand) Destroy(fieldStand.gameObject);
            fieldStand=new GameObject("Portable core drill").transform;
            fieldStand.SetPositionAndRotation(state.Position,Quaternion.Euler(0,state.Yaw,0));
            fieldStand.SetParent(transform,true);
            cradle=new GameObject("Lift carriage").transform;
            cradle.SetParent(fieldStand,false);
            extension=0;
            BuildStand(state);
        }
        if (extension>=1) return;
        extension=Mathf.MoveTowards(extension,1,Time.deltaTime*2.3f);
        float lift=Mathf.SmoothStep(0,1,extension);
        cradle.localPosition=Vector3.up*(.66f+.34f*lift);
        portableBody.localScale=portableScale*.52f;
        portableBody.SetPositionAndRotation(cradle.TransformPoint(0,.72f,0),
            fieldStand.rotation*Quaternion.Euler(Mathf.Lerp(-25,-7,lift),180,0)*portableRotation);
        // The original rotary assembly is a child of the wall display.
        // Keep its drive vertical when the operator screen tilts back.
        if (drillBit && drillBit.parent.parent!=fieldStand)
        {
            var mount=drillBit.parent;
            mount.SetParent(fieldStand,false);
            mount.localRotation=Quaternion.identity;
            mount.localScale=Vector3.one;
            mount.localPosition=Vector3.up*.42f;
        }
    }

    void BuildStand(DrillRelocationSnapshot state)
    {
        Transform Part(Transform parent,string label,Vector3 center,Vector3 size,Color paint,bool round=false)
            => CreateDrillPart(round ? PrimitiveType.Cylinder : PrimitiveType.Cube,label,parent,center,size,paint);
        void Rod(string label,Vector3 start,Vector3 end,float width,Color paint)
        {
            var delta=end-start;
            var rod=Part(fieldStand,label,(start+end)*.5f,new Vector3(width,delta.magnitude*.5f,width),paint,true);
            rod.localRotation=Quaternion.FromToRotation(Vector3.up,delta);
        }

        Part(fieldStand,"Gearbox",new Vector3(0,.58f,0),new Vector3(.86f,.27f,.52f),Graphite);
        Part(fieldStand,"Chuck",new Vector3(0,.445f,0),new Vector3(.39f,.08f,.39f),Alloy,true);
        Part(fieldStand,"Lock ring",new Vector3(0,.51f,0),new Vector3(.45f,.035f,.45f),SafetyOrange,true);
        Part(cradle,"Monitor rail",Vector3.zero,new Vector3(2.12f,.115f,.53f),Graphite);
        foreach (int side in new[]{-1,1})
        {
            float x=.33f*side;
            Part(fieldStand,"Lift sleeve",new Vector3(x,.67f,0),new Vector3(.21f,.13f,.21f),SafetyOrange,true);
            Part(cradle,"Sliding post",new Vector3(x,-.16f,0),new Vector3(.136f,.18f,.136f),Alloy,true);
            Part(cradle,"Rail cap",new Vector3(.95f*side,0,0),new Vector3(.19f,.13f,.54f),SafetyOrange);
            Part(cradle,"Grab bar",new Vector3(1.12f*side,.73f,.05f),new Vector3(.07f,.73f,.075f),Alloy);
            foreach(float height in new[]{.36f,1.1f})
                Part(cradle,"Grip socket",new Vector3(1.03f*side,height,.05f),new Vector3(.23f,.09f,.12f),Graphite);

            foreach(int depth in new[]{-1,1})
            {
                var pivot=new Vector3(.35f*side,.62f,.16f*depth);
                var pad=new Vector3(.89f*side,0,.55f*depth);
                if (GroundAt(fieldStand.TransformPoint(pad),null,out var ground))
                    pad.y=ground.y-state.Position.y;
                Part(fieldStand,"Ground shoe",pad,new Vector3(.31f,.085f,.31f),Graphite,true);
                var hinge=pad+Vector3.up*.08f;
                var joint=Vector3.Lerp(pivot,hinge,.54f);
                Rod("Outrigger",pivot,joint,.145f,Graphite);
                Rod("Telescoping leg",joint,hinge,.092f,Alloy);
                Rod("Lock collar",joint,Vector3.Lerp(joint,hinge,.2f),.155f,SafetyOrange);
                Part(fieldStand,"Foot pivot",hinge,new Vector3(.16f,.058f,.16f),Alloy,true);
            }
        }
    }
}
