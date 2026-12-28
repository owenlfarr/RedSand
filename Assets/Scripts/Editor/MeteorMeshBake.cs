using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Bake once in the editor. Preserve the source FBX, pivot, material and UV seams.
// No geometry processing or dependency on the high resolution mesh in the player.
public static class MeteorMeshBake
{
    public static void Bake()
    {
        const string path = "Assets/Resources/Meteorite.prefab";
        const string meshPath = "Assets/Materials/MeteoriteSurface.asset";
        var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/OlegWER/High-Poly_Asteroid/FBX/fbx.fbx");
        var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            var filters=root.GetComponentsInChildren<MeshFilter>(true);
            var original=source.GetComponentsInChildren<MeshFilter>(true);
            if(filters.Length!=1 || original.Length!=1) throw new Exception($"Expected one meteor mesh, found {filters.Length} and {original.Length}");
            var src=original[0].sharedMesh;
            var mesh=Reduce(src);
            Debug.Log($"[MeteorBake] {src.vertexCount} vertices, {src.GetIndexCount(0)/3} triangles -> {mesh.vertexCount} vertices, {mesh.GetIndexCount(0)/3} triangles, bounds {src.bounds} -> {mesh.bounds}");
            if(mesh.vertexCount<500 || mesh.vertexCount>60000 || mesh.GetIndexCount(0)>src.GetIndexCount(0)/4) throw new Exception("Unexpected reduction");
            var saved=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if(saved) { EditorUtility.CopySerialized(mesh,saved); UnityEngine.Object.DestroyImmediate(mesh); }
            else { saved=mesh; AssetDatabase.CreateAsset(saved,meshPath); }
            if(PrefabUtility.IsPartOfPrefabInstance(root))
                PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            filters[0].sharedMesh=saved;
            foreach(var collider in root.GetComponentsInChildren<MeshCollider>(true))
                if(collider.sharedMesh==src) collider.sharedMesh=saved;
            PrefabUtility.SaveAsPrefabAsset(root,path,out var success);
            if(!success)throw new Exception("Saving gameplay meteor failed");
            AssetDatabase.SaveAssets();
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    sealed class Cell
    {
        public Vector3 sum;
        public int count;
        public readonly List<int> splits=new();
    }
    public static void BakeFragment()
    {
        const string path="Assets/Resources/MeteoriteFragment.asset";
        var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/OlegWER/High-Poly_Asteroid/FBX/fbx.fbx");
        var mesh=Reduce(source.GetComponentInChildren<MeshFilter>().sharedMesh,22);
        mesh.name="MeteoriteFragment";
        var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old) {EditorUtility.CopySerialized(mesh,old);UnityEngine.Object.DestroyImmediate(mesh);mesh=old;}
        else AssetDatabase.CreateAsset(mesh,path);
        AssetDatabase.SaveAssets();
        Debug.Log($"[MeteorBake] fragment {mesh.vertexCount} vertices, {mesh.GetIndexCount(0)/3} triangles");
    }
    static Mesh Reduce(Mesh input,float resolution=64)
    {
        if(input.subMeshCount!=1)throw new Exception("Unexpected material count");
        var positions=input.vertices;
        var tex=input.uv;
        var bounds=input.bounds;
        float step=Mathf.Max(bounds.size.x,bounds.size.y,bounds.size.z)/resolution;
        var cells=new Dictionary<Vector3Int,Cell>();
        var remap=new int[positions.Length];
        var uv=new List<Vector2>();
        var counts=new List<int>();
        var normals=input.normals;
        var smooth=new List<Vector3>();
        for(int i=0;i<positions.Length;i++)
        {
            var key=Vector3Int.FloorToInt((positions[i]-bounds.min)/step);
            if(!cells.TryGetValue(key,out var cell))cells.Add(key,cell=new Cell());
            cell.sum+=positions[i];cell.count++;
            int idx=-1;
            foreach(int candidate in cell.splits)
                if((uv[candidate]-tex[i]).sqrMagnitude<.0016f){idx=candidate;break;}
            if(idx<0)
            {
                idx=uv.Count;cell.splits.Add(idx);
                uv.Add(tex[i]);counts.Add(1);smooth.Add(normals[i]);
            }
            else
            {
                counts[idx]++;uv[idx]+=(tex[i]-uv[idx])/counts[idx];smooth[idx]+=normals[i];
            }
            remap[i]=idx;
        }
        var v=new Vector3[uv.Count];
        foreach(var cell in cells.Values)
            foreach(int idx in cell.splits){v[idx]=cell.sum/cell.count;smooth[idx]=smooth[idx].normalized;}
        var triangles=input.triangles;
        var kept=new List<int>();
        for(int t=0;t<triangles.Length;t+=3)
        {
            int a=remap[triangles[t]],b=remap[triangles[t+1]],c=remap[triangles[t+2]];
            if(v[a]==v[b] || v[a]==v[c] || v[b]==v[c])continue;
            kept.Add(a);kept.Add(b);kept.Add(c);
        }
        var output=new Mesh{name="MeteoriteSurface",indexFormat=v.Length>65535?IndexFormat.UInt32:IndexFormat.UInt16};
        output.vertices=v;output.SetUVs(0,uv);output.SetNormals(smooth);output.SetTriangles(kept,0);
        output.RecalculateTangents();output.Optimize();
        return output;
    }
}
