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
        string[] ids={"Predator","Surveyor","Eye","Watcher","Crawler","Whisper","Burrow","Yeller"};
        string[] prefabs={null,null,"EyeMonster","PowerStationWatcher","BlindLungeMonster","WhisperMonster","BurrowMonster","Yeller"};
        Scene preview=default;
        try{
            for(int i=0;i<ids.Length;i++){
                string path=Folder+"/"+ids[i]+".png";if(!force&&File.Exists(path))continue;
                GameObject source;
                if(i<2){
                    if(!preview.IsValid())preview=EditorSceneManager.OpenPreviewScene("Assets/Scenes/Night 1.unity");
                    source=null;
                    foreach(var root in preview.GetRootGameObjects()){
                        Component component=i==0?(Component)root.GetComponentInChildren<ZombieAI>(true):root.GetComponentInChildren<SurveyorMonster>(true);
                        if(component!=null){source=component.gameObject;break;}
                    }
                }else source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/"+prefabs[i]+".prefab");
                if(source==null)throw new InvalidOperationException("Missing monster model: "+ids[i]);
                if(source.GetComponentsInChildren<Renderer>(true).Length==0){
                    // The Surveyor is an invisible Locator contact, not a rendered creature.
                    var surveyor=source.GetComponent<SurveyorMonster>();
                    if(surveyor!=null&&surveyor.surveyorJumpscareImage!=null)CopyImage(surveyor.surveyorJumpscareImage,path);
                    continue;
                }
                Render(source,path);
            }
        }finally{if(preview.IsValid())EditorSceneManager.ClosePreviewScene(preview);}
        AssetDatabase.Refresh();
    }
    static void CopyImage(Texture image,string path){
        var previous=RenderTexture.active;var rt=RenderTexture.GetTemporary(640,800,0);
        Texture2D copy=null;try{Graphics.Blit(image,rt);RenderTexture.active=rt;copy=new Texture2D(640,800,TextureFormat.RGB24,false);copy.ReadPixels(new Rect(0,0,640,800),0,0);copy.Apply();File.WriteAllBytes(path,copy.EncodeToPNG());}
        finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);if(copy!=null)UnityEngine.Object.DestroyImmediate(copy);}
        AssetDatabase.ImportAsset(path);
    }
    static void Render(GameObject source,string path){
        var utility=new PreviewRenderUtility();var model=new GameObject("Portrait geometry");
        var baked=new System.Collections.Generic.List<Mesh>();
        try{
            // Copy geometry only. Never instantiate an enemy brain, audio, collider, or network object.
            foreach(var renderer in source.GetComponentsInChildren<Renderer>(true)){
                Mesh mesh=null;
                if(renderer is SkinnedMeshRenderer skin){mesh=new Mesh();skin.BakeMesh(mesh);baked.Add(mesh);}
                else if(renderer is MeshRenderer){var filter=renderer.GetComponent<MeshFilter>();if(filter!=null)mesh=filter.sharedMesh;}
                if(mesh==null)continue;
                var part=new GameObject(renderer.name,typeof(MeshFilter),typeof(MeshRenderer));part.transform.SetParent(model.transform,false);
                part.transform.position=source.transform.InverseTransformPoint(renderer.transform.position);
                part.transform.rotation=Quaternion.Inverse(source.transform.rotation)*renderer.transform.rotation;
                part.transform.localScale=renderer.transform.lossyScale/source.transform.lossyScale.x;
                part.GetComponent<MeshFilter>().sharedMesh=mesh;part.GetComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
            }
            var meshes=model.GetComponentsInChildren<Renderer>();if(meshes.Length==0)throw new InvalidOperationException("No preview geometry on "+source.name);
            Bounds bounds=meshes[0].bounds;foreach(var renderer in meshes)bounds.Encapsulate(renderer.bounds);
            utility.AddSingleGO(model);utility.cameraFieldOfView=32;
            utility.camera.backgroundColor=new Color(.025f,.037f,.035f);utility.camera.clearFlags=CameraClearFlags.SolidColor;
            float radius=Mathf.Max(bounds.extents.magnitude,.25f);float distance=radius/Mathf.Sin(16*Mathf.Deg2Rad)*1.15f;
            utility.camera.transform.position=bounds.center+new Vector3(.22f,.08f,1).normalized*distance;
            utility.camera.transform.LookAt(bounds.center);utility.camera.nearClipPlane=.01f;utility.camera.farClipPlane=distance+radius*4;
            utility.lights[0].intensity=1.4f;utility.lights[0].transform.rotation=Quaternion.Euler(35,25,0);
            utility.lights[1].intensity=1;utility.lights[1].color=new Color(1,.35f,.16f);utility.lights[1].transform.rotation=Quaternion.Euler(320,220,0);
            utility.ambientColor=new Color(.3f,.3f,.3f);
            utility.BeginStaticPreview(new Rect(0,0,640,800));utility.camera.Render();var image=utility.EndStaticPreview();
            File.WriteAllBytes(path,image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);
            AssetDatabase.ImportAsset(path);var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Default;importer.mipmapEnabled=false;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
        }finally{utility.Cleanup();if(model!=null)UnityEngine.Object.DestroyImmediate(model);foreach(var mesh in baked)UnityEngine.Object.DestroyImmediate(mesh);}
    }
}
#endif
