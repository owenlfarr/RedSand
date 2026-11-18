using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

/// <summary>Final camera-depth fog: distant pixels contain no recoverable scene detail.</summary>
[RequireComponent(typeof(Camera))]
[DisallowMultipleComponent]
public sealed class OpaqueDistanceFog : MonoBehaviour
{
    [SerializeField, Min(0f)] private float fogStart = 35f;
    [SerializeField, Min(1f)] private float fogEnd = 70f;
    private Material material;
    private Material meteorMask;
    private Camera view;

    private void OnEnable()
    {
        view = GetComponent<Camera>();
        view.depthTextureMode |= DepthTextureMode.Depth;
        Shader shader = Resources.Load<Shader>("OpaqueDistanceFog");
        if (shader != null && shader.isSupported)
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        else
            Debug.LogError("Opaque distance fog shader is missing or unsupported.", this);
        var maskShader=Resources.Load<Shader>("MeteorFogMask");
        if(maskShader!=null&&maskShader.isSupported)meteorMask=new Material(maskShader){hideFlags=HideFlags.HideAndDontSave};
    }

    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        string scene = SceneManager.GetActiveScene().name;
        if (material == null || (scene != "Night1_MultiplayerTest" && scene != "Night 2" && scene != "Night 1"))
        {
            Graphics.Blit(source, destination);
            return;
        }
        material.SetFloat("_FogStart", fogStart);
        material.SetFloat("_FogEnd", Mathf.Max(fogStart + 1f, fogEnd));
        // Pure black must remain the same for geometry and sky, with no gray haze.
        material.SetColor("_FogColor", Color.black);
        var meteor=RenderTexture.GetTemporary(source.width,source.height,0,RenderTextureFormat.ARGBHalf);
        var commands=new CommandBuffer {name="Meteor fog exception"};
        try{
            commands.SetRenderTarget(meteor);commands.ClearRenderTarget(false,true,Color.clear);
            // OnRenderImage runs after blits may have changed Unity's implicit
            // matrices. Supply explicit camera matrices to the mask vertex pass.
            commands.SetGlobalMatrix("_MeteorViewProjection",GL.GetGPUProjectionMatrix(view.projectionMatrix,true)*view.worldToCameraMatrix);
            commands.SetGlobalMatrix("_MeteorWorldToView",view.worldToCameraMatrix);
            commands.SetGlobalVector("_MeteorTargetSize",new Vector4(source.width,source.height,0,0));
            if(meteorMask!=null)MeteorGlow.DrawFogException(commands,view,meteorMask);Graphics.ExecuteCommandBuffer(commands);
            material.SetTexture("_MeteorTex",meteor);Graphics.Blit(source,destination,material);
        }finally{commands.Release();RenderTexture.ReleaseTemporary(meteor);}
    }

    private void OnDisable()
    {
        if (material != null) {if(Application.isPlaying)Destroy(material);else DestroyImmediate(material);}
        material = null;
        if(meteorMask!=null){if(Application.isPlaying)Destroy(meteorMask);else DestroyImmediate(meteorMask);}meteorMask=null;
    }
}
