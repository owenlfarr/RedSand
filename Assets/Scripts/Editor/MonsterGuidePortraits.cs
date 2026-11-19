#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Actual model portraits, generated once in Edit Mode and included in standalone builds.
[InitializeOnLoad]
public sealed class MonsterGuidePortraits : IPreprocessBuildWithReport
{
    const string Folder="Assets/Resources/MonsterGuide";
    public int callbackOrder=>0;
    static MonsterGuidePortraits(){EditorApplication.delayCall+=Ensure;}
    public void OnPreprocessBuild(BuildReport report){Generate(false);}
    static void Ensure(){if(EditorApplication.isPlayingOrWillChangePlaymode)return;try{Generate(false);}catch(Exception e){Debug.LogError("[Monster Guide] Portrait generation failed: "+e);}}
    [MenuItem("Tools/Red Sand/Rebuild Monster Guide Portraits")]
    public static void Rebuild(){Generate(true);}
    static void Generate(bool force){
        Directory.CreateDirectory(Folder);
        // Yeller's illustration stays alongside the rendered model portraits.
        string[] ids={"Predator","Eye","Watcher","Crawler","Whisper","Burrow"};
        string[] prefabs={null,"EyeMonster","PowerStationWatcher","BlindLungeMonster","WhisperMonster","BurrowMonster"};
        Scene preview=default;
        try{
            for(int i=0;i<ids.Length;i++){
                string path=Folder+"/"+ids[i]+".png";if(!force&&File.Exists(path))continue;
                GameObject source;
                if(i==0){
                    if(!preview.IsValid())preview=EditorSceneManager.OpenPreviewScene("Assets/Scenes/Night 1.unity");
                    source=null;
                    foreach(var root in preview.GetRootGameObjects()){
                        var component=root.GetComponentInChildren<ZombieAI>(true);
                        if(component!=null){source=component.gameObject;break;}
                    }
                }else source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/"+prefabs[i]+".prefab");
                if(source!=null&&source.TryGetComponent<SandStalker>(out var stalker))source=stalker.visual;
                if(source==null)throw new InvalidOperationException("Missing monster model: "+ids[i]);
                Render(source,ids[i],path);
            }
        }finally{if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);}
        AssetDatabase.Refresh();
    }
    static void Render(GameObject source,string id,string path){
        var utility=new PreviewRenderUtility();var model=new GameObject("Portrait geometry");
        var poseRoot=new GameObject("Portrait pose source");poseRoot.SetActive(false);
        var baked=new System.Collections.Generic.List<Mesh>();
        try{
            utility.AddSingleGO(poseRoot);
            var posed=UnityEngine.Object.Instantiate(source,poseRoot.transform,false);
            foreach(var animator in posed.GetComponentsInChildren<Animator>(true)){
                var controller=animator.runtimeAnimatorController;
                if(controller==null)continue;
                AnimationClip clip=Array.Find(controller.animationClips,c=>c.name.IndexOf("lunge",StringComparison.OrdinalIgnoreCase)>=0)
                    ?? Array.Find(controller.animationClips,c=>c.name.IndexOf("attack",StringComparison.OrdinalIgnoreCase)>=0)
                    ?? Array.Find(controller.animationClips,c=>c.name.IndexOf("run",StringComparison.OrdinalIgnoreCase)>=0);
                bool stalkerPose=id=="Whisper"||id=="Burrow";
                if(stalkerPose&&clip==null&&controller.animationClips.Length>0)clip=controller.animationClips[0];
                if(clip!=null)clip.SampleAnimation(animator.gameObject,clip.length*(id=="Burrow"?.18f:.36f));
            }
            foreach(var renderer in posed.GetComponentsInChildren<Renderer>(true)){
                if(!renderer.enabled || renderer.forceRenderingOff)continue;
                Mesh mesh=null;
                if(renderer is SkinnedMeshRenderer skin){mesh=new Mesh();skin.BakeMesh(mesh);baked.Add(mesh);}
                else if(renderer is MeshRenderer){var filter=renderer.GetComponent<MeshFilter>();if(filter!=null)mesh=filter.sharedMesh;}
                if(mesh==null)continue;
                var part=new GameObject(renderer.name,typeof(MeshFilter),typeof(MeshRenderer));part.transform.SetParent(model.transform,false);
                part.transform.position=posed.transform.InverseTransformPoint(renderer.transform.position);
                part.transform.rotation=Quaternion.Inverse(posed.transform.rotation)*renderer.transform.rotation;
                part.transform.localScale=renderer.transform.lossyScale/posed.transform.lossyScale.x;
                part.GetComponent<MeshFilter>().sharedMesh=mesh;part.GetComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
            }
            var meshes=model.GetComponentsInChildren<Renderer>();if(meshes.Length==0)throw new InvalidOperationException("No preview geometry on "+source.name);
            Bounds bounds=meshes[0].bounds;foreach(var renderer in meshes)bounds.Encapsulate(renderer.bounds);
            utility.AddSingleGO(model);utility.cameraFieldOfView=36;
            utility.camera.backgroundColor=new Color(.019f,.009f,.013f);utility.camera.clearFlags=CameraClearFlags.SolidColor;
            bool low=id=="Crawler"||id=="Burrow";
            float side=id=="Watcher"||id=="Burrow"?-.42f:.43f;
            Vector3 focus=bounds.center+Vector3.up*bounds.extents.y*(low?.04f:.22f);
            float extent=Mathf.Max(bounds.extents.y,bounds.extents.x/.8f,bounds.extents.z*.72f,.05f);
            if(id=="Whisper")focus-=Vector3.up*extent*.09f;
            float framing=id=="Whisper"?1.24f:1.14f;
            float distance=extent/Mathf.Tan(18*Mathf.Deg2Rad)*framing;
            utility.camera.transform.position=focus+new Vector3(side,low?.20f:-.17f,1).normalized*distance;
            utility.camera.transform.LookAt(focus);utility.camera.transform.Rotate(0,0,side*14);
            utility.camera.nearClipPlane=Mathf.Max(.001f,distance*.02f);utility.camera.farClipPlane=distance+extent*8;
            if(id=="Burrow")FitBurrowPortrait(utility.camera,meshes);
            utility.lights[0].intensity=1.65f;utility.lights[0].color=new Color(.67f,.79f,1);utility.lights[0].transform.rotation=Quaternion.Euler(42,-37,0);
            utility.lights[1].intensity=2.1f;utility.lights[1].color=new Color(1,.20f,.075f);utility.lights[1].transform.rotation=Quaternion.Euler(325,150,0);
            utility.ambientColor=new Color(.17f,.17f,.21f);
            utility.BeginStaticPreview(new Rect(0,0,800,1000));utility.camera.Render();var image=utility.EndStaticPreview();
            File.WriteAllBytes(path,image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(path);var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Default;importer.mipmapEnabled=false;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
        }finally{utility.Cleanup();if(model!=null)UnityEngine.Object.DestroyImmediate(model);if(poseRoot!=null)UnityEngine.Object.DestroyImmediate(poseRoot);foreach(var mesh in baked)UnityEngine.Object.DestroyImmediate(mesh);}
    }

    static void FitBurrowPortrait(Camera camera, Renderer[] meshes)
    {
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        foreach (var renderer in meshes)
        {
            var toCamera = camera.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
            foreach (var vertex in renderer.GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                Vector2 point = toCamera.MultiplyPoint3x4(vertex);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
        }

        Vector2 center = (min + max) * .5f;
        Vector2 halfSize = (max - min) * .5f;
        camera.transform.position += camera.transform.right * center.x + camera.transform.up * center.y;
        camera.orthographic = true;
        camera.orthographicSize = 1.12f * Mathf.Max(halfSize.y, halfSize.x / .8f);
    }
}
#endif
