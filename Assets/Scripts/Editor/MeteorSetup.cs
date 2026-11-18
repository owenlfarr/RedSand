#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class MeteorSetup
{
    static MeteorSetup(){EditorApplication.delayCall+=Install;}
    [MenuItem("Tools/Red Sand/Install Burning Meteor")]
    public static void Install(){
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        const string path="Assets/Resources/BurningMeteor.prefab";
        if(AssetDatabase.LoadAssetAtPath<GameObject>(path)!=null)return;
        GameObject source=null;
        foreach(var t in Resources.FindObjectsOfTypeAll<Transform>())if(t.gameObject.scene.IsValid()&&t.gameObject.scene.name=="Night 1"&&t.name=="Meteor"){source=t.gameObject;break;}
        if(source==null)return;
        var shader=Shader.Find("RedSand/Burning Meteor");if(shader==null)throw new System.InvalidOperationException("Meteor shader did not compile.");
        var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Meteor.mat");
        if(material==null){material=new Material(shader);AssetDatabase.CreateAsset(material,"Assets/Materials/Meteor.mat");}
        Undo.RecordObject(material,"Apply meteor fire shader");material.shader=shader;material.renderQueue=-1;
        material.SetColor("_HotColor",new Color(3.5f,2,.15f));material.SetColor("_WarmColor",new Color(2.5f,.38f,.025f));material.SetColor("_CoolColor",new Color(.7f,.025f,.005f));material.SetFloat("_FlowSpeed",.35f);material.SetFloat("_Scale",7);
        EditorUtility.SetDirty(material);
        var glow=source.GetComponent<MeteorGlow>();if(glow==null)glow=Undo.AddComponent<MeteorGlow>(source);
        foreach(var renderer in source.GetComponentsInChildren<Renderer>())Undo.RecordObject(renderer,"Set meteor material");
        glow.surfaceMaterial=material;glow.ApplyMaterial();EditorUtility.SetDirty(glow);
        PrefabUtility.SaveAsPrefabAsset(source,path);AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(source.scene);
        Debug.Log("[Meteor] Captured the authored Meteor as a shared night prefab. Night 1's other unsaved changes have not been saved.");
    }
    [MenuItem("Tools/Red Sand/Validate Meteor Fog Visibility")]
    public static void Validate(){
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/BurningMeteor.prefab");if(prefab==null)return;
        var scene=EditorSceneManager.NewPreviewScene();var previous=RenderTexture.active;
        var target=new RenderTexture(128,128,24,RenderTextureFormat.ARGBHalf);var pixels=new Texture2D(128,128,TextureFormat.RGB24,false);
        try{
            var meteor=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);meteor.transform.position=new Vector3(0,0,120);meteor.transform.localScale=Vector3.one*16;
            foreach(var t in meteor.GetComponentsInChildren<Transform>())t.gameObject.layer=31;
            var eye=new GameObject("Meteor validation camera",typeof(Camera));UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(eye,scene);
            var camera=eye.GetComponent<Camera>();camera.scene=scene;camera.enabled=false;camera.cullingMask=1<<31;camera.farClipPlane=300;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.targetTexture=target;camera.allowHDR=true;
            eye.AddComponent<OpaqueDistanceFog>();camera.Render();RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,128,128),0,0);pixels.Apply();
            Color visible=pixels.GetPixel(64,64);System.IO.Directory.CreateDirectory("Logs");System.IO.File.WriteAllBytes("Logs/MeteorFogCheck.png",pixels.EncodeToPNG());
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(wall,scene);wall.layer=31;wall.transform.position=new Vector3(0,0,80);wall.transform.localScale=new Vector3(40,40,2);
            camera.Render();RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,128,128),0,0);pixels.Apply();Color blocked=pixels.GetPixel(64,64);
            if(visible.r<.3f||blocked.maxColorComponent>.12f)throw new System.InvalidOperationException("Meteor visibility check failed: visible="+visible+" blocked="+blocked);
            Debug.Log("[Meteor] PASS: visible past the opaque fog horizon; nearer geometry still occludes it. Screenshot: Logs/MeteorFogCheck.png");
        }finally{RenderTexture.active=previous;EditorSceneManager.ClosePreviewScene(scene);UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(pixels);}
    }
}
#endif
