using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Final camera-depth fog: distant pixels contain no recoverable scene detail.</summary>
[RequireComponent(typeof(Camera))]
[DisallowMultipleComponent]
public sealed class OpaqueDistanceFog : MonoBehaviour
{
    [SerializeField, Min(0f)] private float fogStart = 35f;
    [SerializeField, Min(1f)] private float fogEnd = 70f;
    private Material material;
    private Shader meteorMaskShader;
    private Camera maskCamera;
    private Camera view;
    private float authoredFarClip;

    private void OnEnable()
    {
        view = GetComponent<Camera>();
        if (SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        authoredFarClip=view.farClipPlane;
        view.depthTextureMode |= DepthTextureMode.Depth;
        Shader shader = Resources.Load<Shader>("OpaqueDistanceFog");
        if (shader != null && shader.isSupported)
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        else
            Debug.LogError("Opaque distance fog shader is missing or unsupported.", this);
        meteorMaskShader=Resources.Load<Shader>("MeteorFogMask");
    }

    private void OnPreCull(){
        if(view==null||!NightTransition.IsNightScene(SceneManager.GetActiveScene().name))return;
        // The meteor's full bounds must survive geometry clipping before fog runs.
        // The original 150m plane otherwise slices it like an invisible wall.
        view.farClipPlane=Mathf.Max(authoredFarClip,Mathf.Max(MeteorGlow.RequiredViewDistance(view.transform.position),HorizonWalker.RequiredViewDistance(view.transform.position)));
    }

    // The visibility mask is geometric camera space. Fog must run before lens
    // distortion/DOF/motion blur warp the color image; otherwise the unwarped
    // mask clips a differently positioned, post-processed meteor silhouette.
    [ImageEffectOpaque]
    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        float dust = NightTimeManager.Instance != null
            ? NightTimeManager.Instance.DustDensity(view.GetComponentInParent<PlayerController>()) : 0f;
        RenderFog(source, destination, dust);
    }

    internal void RenderFog(RenderTexture source, RenderTexture destination, float dust)
    {
        string scene = SceneManager.GetActiveScene().name;
        bool nativeFog = NightTransition.IsNightScene(scene);
        if (material == null || (!nativeFog && dust <= 0f))
        {
            Graphics.Blit(source, destination);
            return;
        }
        bool lateNight = nativeFog && RadarWearRules.NightNumber(scene) >= 3;
        float start = Mathf.Lerp(lateNight ? 20f : fogStart, 7f, dust);
        material.SetFloat("_FogStart", start);
        material.SetFloat("_FogEnd", Mathf.Max(start + 1f, Mathf.Lerp(lateNight ? 80f : fogEnd, 33f, dust)));
        material.SetColor("_FogColor", Color.black);
        material.SetFloat("_DustDensity", dust);
        // Burning rocks and particles now draw after opaque fog with the original
        // depth buffer. Only the Walker needs a second scene pass at runtime.
        // The edit-mode preview invokes this effect after the complete camera.
        if (HorizonWalker.RequiredViewDistance(view.transform.position) <= 0 &&
            (Application.isPlaying || MeteorGlow.RequiredViewDistance(view.transform.position) <= 0))
        {
            material.SetTexture("_MeteorTex", Texture2D.blackTexture);
            Graphics.Blit(source,destination,material);
            return;
        }
        int samples=view.allowMSAA?Mathf.Max(1,view.targetTexture!=null?view.targetTexture.antiAliasing:QualitySettings.antiAliasing):1;
        var meteor=RenderTexture.GetTemporary(source.width,source.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,samples);
        try{
            if(maskCamera==null){var helper=new GameObject("Meteor visibility camera"){hideFlags=HideFlags.HideAndDontSave};maskCamera=helper.AddComponent<Camera>();maskCamera.enabled=false;}
            maskCamera.CopyFrom(view);maskCamera.enabled=false;maskCamera.transform.SetPositionAndRotation(view.transform.position,view.transform.rotation);
            if(view.scene.IsValid())maskCamera.scene=view.scene;
            maskCamera.targetTexture=meteor;maskCamera.rect=new Rect(0,0,1,1);maskCamera.clearFlags=CameraClearFlags.SolidColor;maskCamera.backgroundColor=Color.clear;maskCamera.depthTextureMode=DepthTextureMode.None;maskCamera.allowHDR=false;maskCamera.allowMSAA=view.allowMSAA;
            if(meteorMaskShader!=null)maskCamera.RenderWithShader(meteorMaskShader,"RenderType");
            else {var previous=RenderTexture.active;RenderTexture.active=meteor;GL.Clear(true,true,Color.clear);RenderTexture.active=previous;}
            material.SetTexture("_MeteorTex",meteor);Graphics.Blit(source,destination,material);
        }finally{if(maskCamera!=null)maskCamera.targetTexture=null;RenderTexture.ReleaseTemporary(meteor);}
    }

    private void OnDisable()
    {
        if(view!=null)view.farClipPlane=authoredFarClip;
        if (material != null) {if(Application.isPlaying)Destroy(material);else DestroyImmediate(material);}
        material = null;
        if(maskCamera!=null){if(Application.isPlaying)Destroy(maskCamera.gameObject);else DestroyImmediate(maskCamera.gameObject);}maskCamera=null;
    }
}
