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
        var resolved=new RenderTexture(128,128,0,RenderTextureFormat.ARGBHalf);
        bool useFog=false,forceFlip=false;OpaqueDistanceFog fog=null;
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        // Edit-mode Camera.Render does not run ordinary MonoBehaviour image effects.
        // Invoke the real post-process explicitly, rather than testing two raw images.
        System.Func<Camera,Color[]> capture=camera=>{
            camera.Render();if(useFog){
                typeof(OpaqueDistanceFog).GetMethod("OnRenderImage",flags).Invoke(fog,new object[]{target,resolved});
                if(forceFlip){
                    var effect=(Material)typeof(OpaqueDistanceFog).GetField("material",flags).GetValue(fog);
                    // Exercise Unity's negative source-texel orientation flag explicitly.
                    // Preserve the already generated mask while drawing the final pass.
                    effect.SetTexture("_MainTex",target);effect.SetVector("_MainTex_TexelSize",new Vector4(1f/128,-1f/128,128,128));
                    RenderTexture.active=resolved;GL.PushMatrix();GL.LoadOrtho();effect.SetPass(0);GL.Begin(GL.QUADS);
                    GL.TexCoord2(0,0);GL.Vertex3(0,0,0);GL.TexCoord2(1,0);GL.Vertex3(1,0,0);GL.TexCoord2(1,1);GL.Vertex3(1,1,0);GL.TexCoord2(0,1);GL.Vertex3(0,1,0);GL.End();GL.PopMatrix();
                }
            }else Graphics.Blit(target,resolved);
            RenderTexture.active=resolved;pixels.ReadPixels(new Rect(0,0,128,128),0,0);pixels.Apply();return pixels.GetPixels();
        };
        try{
            var meteor=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);meteor.transform.position=new Vector3(0,0,120);meteor.transform.localScale=Vector3.one*16;
            foreach(var t in meteor.GetComponentsInChildren<Transform>())t.gameObject.layer=31;
            var eye=new GameObject("Meteor validation camera",typeof(Camera));UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(eye,scene);
            var parent=new GameObject("Scaled astronaut camera parent");UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(parent,scene);eye.transform.SetParent(parent.transform,false);
            var camera=eye.GetComponent<Camera>();camera.scene=scene;camera.enabled=false;camera.cullingMask=1<<31;camera.farClipPlane=300;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.targetTexture=target;camera.allowHDR=true;
            fog=eye.AddComponent<OpaqueDistanceFog>();fog.enabled=false;typeof(OpaqueDistanceFog).GetMethod("OnEnable",flags).Invoke(fog,null);
            var partial=GameObject.CreatePrimitive(PrimitiveType.Cube);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(partial,scene);partial.layer=31;partial.transform.position=new Vector3(0,12,105);partial.transform.localScale=new Vector3(40,24,2);
            var black=new Material(Shader.Find("Unlit/Color"));black.color=Color.black;partial.GetComponent<Renderer>().sharedMaterial=black;
            for(int sample=0;sample<24;sample++){
                forceFlip=sample>=16;
                parent.transform.localScale=sample>=8?new Vector3(1.4f,.65f,1.2f):Vector3.one;
                parent.transform.rotation=sample>=8?Quaternion.Euler(10,35,0):Quaternion.identity;
                int angle=sample%2;partial.SetActive(sample%4>=2);
                int aa=sample%8>=4?4:1;if(target.antiAliasing!=aa){target.Release();target.antiAliasing=aa;target.Create();}camera.allowMSAA=aa>1;
                camera.transform.position=new Vector3(angle*11,angle*4,-angle*6);camera.transform.LookAt(new Vector3(20,-18,120));
                useFog=false;var reference=capture(camera);
                useFog=true;var result=capture(camera);
                int expected=0,missing=0,extra=0;
                for(int p=0;p<reference.Length;p++){
                    bool original=reference[p].r>.3f&&reference[p].g>.03f;bool restored=result[p].r>.3f&&result[p].g>.03f;
                    if(original)expected++;if(original&&!restored)missing++;if(!original&&restored)extra++;
                }
                if(expected<5||missing>Mathf.Max(3,expected*.05f)||extra>3)throw new System.InvalidOperationException("Meteor mask alignment failed, sample "+sample+": expected="+expected+" missing="+missing+" extra="+extra);
                System.IO.Directory.CreateDirectory("Logs");System.IO.File.WriteAllBytes("Logs/MeteorFogCheck.png",pixels.EncodeToPNG());
            }
            partial.SetActive(false);UnityEngine.Object.DestroyImmediate(black);
            camera.transform.position=Vector3.zero;camera.transform.rotation=Quaternion.identity;
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(wall,scene);wall.layer=31;wall.transform.position=new Vector3(0,0,80);wall.transform.localScale=new Vector3(40,40,2);
            capture(camera);Color blocked=pixels.GetPixel(64,64);
            if(blocked.maxColorComponent>.12f)throw new System.InvalidOperationException("Meteor occlusion failed: "+blocked);
            wall.SetActive(false);parent.transform.localScale=Vector3.one;parent.transform.rotation=Quaternion.identity;
            camera.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            meteor.transform.position=new Vector3(0,0,1000);meteor.transform.localScale=Vector3.one*150;
            camera.farClipPlane=150;useFog=false;var clipped=capture(camera);int clippedCount=0;foreach(var pixel in clipped)if(pixel.r>.3f&&pixel.g>.03f)clippedCount++;
            typeof(OpaqueDistanceFog).GetMethod("OnPreCull",flags).Invoke(fog,null);
            useFog=true;var distant=capture(camera);int distantCount=0;foreach(var pixel in distant)if(pixel.r>.3f&&pixel.g>.03f)distantCount++;
            if(clippedCount!=0||distantCount<20||camera.farClipPlane<1075)throw new System.InvalidOperationException("Meteor far-clip regression failed: before="+clippedCount+" after="+distantCount+" plane="+camera.farClipPlane);
            Debug.Log("[Meteor] PASS: meteor clipped at 150m is fully visible at 1000m after extending camera bounds; fog horizon is unchanged.");
            Debug.Log("[Meteor] PASS: 24 silhouette checks (camera poses, scaled/rotated parents, partial obstruction, MSAA and source orientation) and full occlusion.");
        }finally{if(fog!=null)typeof(OpaqueDistanceFog).GetMethod("OnDisable",flags).Invoke(fog,null);RenderTexture.active=previous;EditorSceneManager.ClosePreviewScene(scene);UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(resolved);UnityEngine.Object.DestroyImmediate(pixels);}
    }
}
#endif
