using System.Collections.Generic;
using UnityEngine;

// Renders a victim-local copy of the attacking model into the existing scare overlay.
internal sealed class JumpscareModelView
{
    readonly GameObject stage;
    readonly Transform pose;
    readonly Camera camera;
    readonly float distance;
    readonly List<Mesh> bakedMeshes = new();
    readonly List<Material> ownedMaterials = new();
    public RenderTexture Output { get; }

    internal static JumpscareModelView Create(Transform source, bool apparition)
    {
        if (!apparition && (source == null || source.GetComponentsInChildren<Renderer>().Length == 0)) return null;
        var view = new JumpscareModelView(source, apparition);
        if (view.distance > 0f) return view;
        view.Release();
        return null;
    }

    JumpscareModelView(Transform source, bool apparition)
    {
        stage = new GameObject("Local jumpscare model stage");
        stage.transform.position = new Vector3(0, -12000, 0);
        pose = new GameObject("Attacker").transform;
        pose.SetParent(stage.transform, false);
        Bounds bounds = default;
        bool hasBounds = false;

        if (apparition)
        {
            BuildApparition();
            bounds = new Bounds(stage.transform.position + Vector3.up * .92f, new Vector3(1.7f, 2.05f, .8f));
            hasBounds = true;
        }
        foreach (var renderer in apparition ? System.Array.Empty<Renderer>() : source.GetComponentsInChildren<Renderer>())
        {
            Mesh mesh;
            Vector3 scale = renderer.transform.lossyScale;
            if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
            {
                mesh = new Mesh();
                skin.BakeMesh(mesh);
                bakedMeshes.Add(mesh);
            }
            else if (renderer is MeshRenderer && renderer.TryGetComponent<MeshFilter>(out var filter))
                mesh = filter.sharedMesh;
            else continue;
            if (mesh == null) continue;

            var part = new GameObject(renderer.name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = 31 };
            part.transform.SetParent(pose, false);
            part.transform.localPosition = Quaternion.Inverse(source.rotation) * (renderer.transform.position - source.position);
            part.transform.localRotation = Quaternion.Inverse(source.rotation) * renderer.transform.rotation;
            part.transform.localScale = scale;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var copy = part.GetComponent<MeshRenderer>();
            copy.sharedMaterials = renderer.sharedMaterials;
            copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (hasBounds) bounds.Encapsulate(copy.bounds);
            else { bounds = copy.bounds; hasBounds = true; }
        }
        if (!hasBounds || bounds.size.y < .01f) return;

        float height = bounds.size.y;
        var aim = bounds.center + Vector3.up * (height * .28f);
        distance = Mathf.Max(height * .86f, bounds.size.z * 1.4f);
        camera = new GameObject("Scare render camera").AddComponent<Camera>();
        camera.transform.SetParent(stage.transform);
        camera.transform.position = aim + Vector3.forward * distance;
        camera.transform.rotation = Quaternion.LookRotation(Vector3.back);
        camera.enabled = false;
        camera.cullingMask = 1 << 31;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.nearClipPlane = .02f;
        camera.farClipPlane = distance * 4f;
        camera.fieldOfView = 49f;
        Output = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
        camera.targetTexture = Output;

        var light = new GameObject("Scare key").AddComponent<Light>();
        light.transform.SetParent(camera.transform, false);
        light.type = LightType.Spot;
        light.range = distance * 4f;
        light.spotAngle = 72f;
        light.cullingMask = camera.cullingMask;
        light.color = new Color(1f, .77f, .66f);
        light.intensity = 3.3f;
    }

    void BuildApparition()
    {
        var shell = new Material(Shader.Find("Standard")) { color = new Color(.12f,.025f,.023f) };
        var eyes = new Material(shell) { color = new Color(.9f,.16f,.06f) };
        eyes.EnableKeyword("_EMISSION");
        eyes.SetColor("_EmissionColor", new Color(1.3f,.28f,.08f));
        ownedMaterials.Add(shell);
        ownedMaterials.Add(eyes);
        Part("Torso", new Vector3(0,.79f,0), new Vector3(1.18f,1.48f,.67f), 0f, shell);
        Part("Head", new Vector3(0,1.58f,.1f), new Vector3(.67f,.77f,.64f), 0f, shell);
        for (int side = -1; side <= 1; side += 2)
        {
            Part("Arm", new Vector3(.64f*side,.83f,.21f), new Vector3(.32f,1.47f,.37f), side * 24f, shell);
            Part("Eye", new Vector3(.14f*side,1.65f,.40f), new Vector3(.12f,.07f,.07f), side * 14f, eyes);
        }
    }

    void Part(string label, Vector3 position, Vector3 scale, float tilt, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        part.name = label;
        part.layer = 31;
        part.GetComponent<Collider>().enabled = false;
        part.GetComponent<Renderer>().sharedMaterial = material;
        part.transform.SetParent(pose, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.transform.localRotation = Quaternion.Euler(0,0,tilt);
    }

    public void Render(float age)
    {
        var previous = RenderTexture.active;
        try
        {
            float charge = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age * 4f));
            pose.localPosition = new Vector3(Mathf.Sin(age * 31f) * distance * .021f, 0, distance * .48f * charge);
            pose.localRotation = Quaternion.Euler(Mathf.Sin(age * 22f) * 8f * charge, Mathf.Cos(age * 16f) * 8f, 0);
            camera.Render();
        }
        finally { RenderTexture.active = previous; }
    }

    public void Release()
    {
        if (camera != null) camera.targetTexture = null;
        if (Output != null) Object.Destroy(Output);
        foreach (var mesh in bakedMeshes) Object.Destroy(mesh);
        foreach (var material in ownedMaterials) Object.Destroy(material);
        Object.Destroy(stage);
    }
}
