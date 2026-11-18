using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Draw a red expanded silhouette on the local view only. Original materials are untouched.
public sealed class TutorialTargetOutline : MonoBehaviour
{
    public Camera ViewCamera;
    Transform target;
    Material material;
    readonly List<MeshFilter> meshes=new List<MeshFilter>();
    public void SetTarget(Transform value)
    {
        if(target==value)return;
        target=value;meshes.Clear();if(target==null)return;
        meshes.AddRange(target.GetComponentsInChildren<MeshFilter>());
        if(meshes.Count==0&&target.parent!=null){
            var own=target.parent.GetComponentInParent<MeshFilter>();if(own!=null)meshes.Add(own);
        }
    }
    void LateUpdate()
    {
        if(target==null||ViewCamera==null)return;
        if(material==null){var shader=Resources.Load<Shader>("TutorialOutline");if(shader==null)return;material=new Material(shader);}
        material.SetColor("_Color",new Color(1,.10f,.035f,.75f+.2f*Mathf.Sin(Time.unscaledTime*4)));
        foreach(var filter in meshes){
            if(filter==null||filter.sharedMesh==null||!filter.gameObject.activeInHierarchy)continue;
            var renderer=filter.GetComponent<MeshRenderer>();if(renderer==null||!renderer.enabled)continue;
            for(int i=0;i<filter.sharedMesh.subMeshCount;i++)
                Graphics.DrawMesh(filter.sharedMesh,filter.transform.localToWorldMatrix,material,filter.gameObject.layer,ViewCamera,i,null,false,false,false);
        }
    }
    void OnDestroy(){if(material!=null)Destroy(material);}
}

public sealed class TutorialDirectionArrow : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();Color32 red=new Color(1,.16f,.055f,1);
        vh.AddVert(new Vector3(0,21),red,Vector2.zero);vh.AddVert(new Vector3(-14,0),red,Vector2.zero);vh.AddVert(new Vector3(14,0),red,Vector2.zero);vh.AddTriangle(0,1,2);
        vh.AddVert(new Vector3(-4,1),red,Vector2.zero);vh.AddVert(new Vector3(4,1),red,Vector2.zero);vh.AddVert(new Vector3(4,-18),red,Vector2.zero);vh.AddVert(new Vector3(-4,-18),red,Vector2.zero);vh.AddTriangle(3,4,5);vh.AddTriangle(5,6,3);
    }
}
