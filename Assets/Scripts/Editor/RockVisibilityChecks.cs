using System;
using System.IO;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RockVisibilityChecks
{
    public static void Run()
    {
        var report=new StringBuilder();
        foreach(string path in Directory.GetFiles("Assets/Scenes","Night*.unity"))
        {
            var scene=EditorSceneManager.OpenScene(path);
            var rocks=TerrainRockCollisions.Install(scene);
            var meshes=rocks.GetComponentsInChildren<MeshRenderer>();
            if(rocks.RockCount==0||meshes.Length==0)throw new Exception(path+": no visible painted rocks");
            int tested=0;
            foreach(var mesh in meshes)
            {
                if(mesh.GetComponent<MeshFilter>()?.sharedMesh==null)throw new Exception(path+": missing mesh");
                foreach(var material in mesh.sharedMaterials)
                    if(material==null||material.shader==null)throw new Exception(path+": missing rock material/shader");
                rocks.RefreshVisibility(mesh.bounds.center);
                if(!mesh.enabled)throw new Exception(path+": nearby rock hidden");
                var collider=mesh.GetComponent<MeshCollider>();
                if(collider==null||!collider.enabled||collider.isTrigger)throw new Exception(path+": missing solid collider");
                rocks.RefreshVisibility(mesh.bounds.center+Vector3.one*100000);
                if(mesh.enabled||!collider.enabled)throw new Exception(path+": distance culling affects collision");
                if(++tested>=8)break;
            }
            if(TerrainRockCollisions.Install(scene)!=rocks)throw new Exception(path+": duplicate installation");
            report.AppendLine(scene.name+": "+rocks.RockCount+" rocks, "+meshes.Length+" meshes; "+tested+" visibility/material/collision samples passed.");
        }
        Directory.CreateDirectory("Logs");File.WriteAllText("Logs/RockVisibilityChecks.txt",report.ToString());
        Debug.Log(report.ToString());
    }
}
