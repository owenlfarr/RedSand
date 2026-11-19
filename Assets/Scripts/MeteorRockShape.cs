using System.Collections.Generic;
using UnityEngine;

/// <summary>Deforms a private mesh copy so the flying meteor has a rocky silhouette.</summary>
public sealed class MeteorRockShape : MonoBehaviour
{
    readonly List<MeshFilter> filters = new List<MeshFilter>();
    readonly List<Mesh> originals = new List<Mesh>();
    readonly List<Mesh> shaped = new List<Mesh>();

    public void Initialize()
    {
        if (shaped.Count > 0) return;
        foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
        {
            var source = filter.sharedMesh;
            if (source == null || !source.isReadable) continue;
            var mesh = Instantiate(source);
            mesh.name = "Irregular burning meteor";
            var vertices = source.vertices;
            var center = source.bounds.center;
            for (int i = 0; i < vertices.Length; i++)
            {
                var relative = vertices[i] - center;
                var direction = relative.normalized;
                // Direction-based displacement keeps UV seams and pole duplicates
                // joined, and gives every multiplayer peer the same stable rock.
                float lumps = Mathf.Sin(Vector3.Dot(direction, new Vector3(2.7f, 1.1f, -1.8f)) + .6f) * .12f
                    + Mathf.Sin(Vector3.Dot(direction, new Vector3(-2.1f, 3.8f, .9f)) + .4f) * .085f;
                float roughness = (Mathf.PerlinNoise(direction.x * 3 + 5.2f, direction.y * 3 + 3.7f) - .5f) * .12f;
                float crater = Mathf.Exp(-(1 - Vector3.Dot(direction, new Vector3(.7f, .4f, -.6f).normalized)) * 24) * .19f
                    + Mathf.Exp(-(1 - Vector3.Dot(direction, new Vector3(-.4f, -.8f, .3f).normalized)) * 32) * .12f;
                vertices[i] = center + Vector3.Scale(relative * (1 + lumps + roughness - crater), new Vector3(1.14f, .86f, .97f));
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            filters.Add(filter); originals.Add(source); shaped.Add(mesh);
            filter.sharedMesh = mesh;
        }
    }

    void OnDestroy()
    {
        for (int i = 0; i < shaped.Count; i++)
        {
            if (filters[i] != null && filters[i].sharedMesh == shaped[i]) filters[i].sharedMesh = originals[i];
            if (shaped[i] != null) { if (Application.isPlaying) Destroy(shaped[i]); else DestroyImmediate(shaped[i]); }
        }
    }
}
