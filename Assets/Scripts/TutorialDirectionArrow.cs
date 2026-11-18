using UnityEngine;
using UnityEngine.UI;

// A dedicated component file lets Unity reliably import the runtime arrow graphic.
public sealed class TutorialDirectionArrow : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();Color32 red=new Color(1,.22f,.08f,1);
        vh.AddVert(new Vector3(0,32),red,Vector2.zero);vh.AddVert(new Vector3(-22,2),red,Vector2.zero);vh.AddVert(new Vector3(22,2),red,Vector2.zero);vh.AddTriangle(0,1,2);
        vh.AddVert(new Vector3(-7,3),red,Vector2.zero);vh.AddVert(new Vector3(7,3),red,Vector2.zero);vh.AddVert(new Vector3(7,-30),red,Vector2.zero);vh.AddVert(new Vector3(-7,-30),red,Vector2.zero);vh.AddTriangle(3,4,5);vh.AddTriangle(5,6,3);
    }
}
