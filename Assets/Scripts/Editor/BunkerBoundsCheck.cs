using UnityEditor.SceneManagement;
using UnityEngine;
using System.Linq;

public static class BunkerBoundsCheck
{
    public static void Run()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/Night 2.unity");
        var roots=scene.GetRootGameObjects();
        var zone=roots.Single(g=>g.name=="BunkerZone").GetComponent<BoxCollider>();
        var ground=roots.SelectMany(g=>g.GetComponentsInChildren<Terrain>()).Single();
        Physics.SyncTransforms();
        var bounds=zone.bounds;
        var lowest=new Vector3(0,float.MaxValue,0);
        var floors=roots.SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>()).Where(m=>m.name.StartsWith("Floor_") && m.bounds.center.y>56 && m.bounds.center.y<63 && bounds.SqrDistance(m.bounds.center)<500).ToArray();
        var rooms=new Bounds(new Vector3(2159,60,1228),Vector3.zero);
        foreach(var f in floors)rooms.Encapsulate(f.bounds);
        Debug.Log($"[BunkerBounds] {floors.Length} floor meshes {rooms.min} to {rooms.max}");
        int hits=0;
        var exposed=new Bounds();

        for(float x=bounds.min.x-1;x<=bounds.max.x+1;x+=.25f)
        for(float z=bounds.min.z-1;z<=bounds.max.z+1;z+=.25f)
        {
            var p=new Vector3(x,0,z);
            p.y=ground.SampleHeight(p)+ground.transform.position.y;
            if(p.y<lowest.y) lowest=p;
            if(bounds.SqrDistance(p)<=1) {if(hits++==0)exposed=new Bounds(p,Vector3.zero);else exposed.Encapsulate(p);}
        }
        Debug.Log($"[BunkerBounds] zone {bounds.min} to {bounds.max}, minimum surface {lowest}, exposed terrain samples {hits} at {exposed.min} to {exposed.max}");
        if(hits>0 || floors.Length==0 || !bounds.Contains(rooms.min) || !bounds.Contains(rooms.max) || !bounds.Contains(new Vector3(2159,61.43f,1227.82f)) || !bounds.Contains(new Vector3(2189,60,1224)))
            throw new System.Exception("Bunker volume must include spawn and entry, and exclude the surface");
    }
}
