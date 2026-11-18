using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

[ExecuteAlways]
public sealed class MeteorGlow : MonoBehaviour
{
    public Material surfaceMaterial;
    static readonly HashSet<MeteorGlow> active=new HashSet<MeteorGlow>();
    Renderer[] meshes;
    void OnEnable(){meshes=GetComponentsInChildren<Renderer>();active.Add(this);}
    void OnDisable(){active.Remove(this);}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize(){active.Clear();foreach(var meteor in FindObjectsByType<MeteorGlow>(FindObjectsSortMode.None))active.Add(meteor);SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    static void Loaded(Scene scene,LoadSceneMode mode){
        if(!NightTransition.IsNightScene(scene.name))return;
        var prefab=Resources.Load<GameObject>("BurningMeteor");if(prefab==null){Debug.LogWarning("Meteor prefab is not installed.");return;}
        foreach(var root in scene.GetRootGameObjects())foreach(var candidate in root.GetComponentsInChildren<Transform>(true)){
            if(!string.Equals(candidate.name,"Meteor",System.StringComparison.OrdinalIgnoreCase))continue;
            var glow=candidate.GetComponent<MeteorGlow>();if(glow==null)glow=candidate.gameObject.AddComponent<MeteorGlow>();
            glow.surfaceMaterial=prefab.GetComponent<MeteorGlow>().surfaceMaterial;glow.ApplyMaterial();return;
        }
        var instance=Instantiate(prefab);instance.name="Meteor";SceneManager.MoveGameObjectToScene(instance,scene);
    }
    public void ApplyMaterial(){meshes=GetComponentsInChildren<Renderer>();if(surfaceMaterial==null)return;foreach(var mesh in meshes){var materials=mesh.sharedMaterials;for(int i=0;i<materials.Length;i++)materials[i]=surfaceMaterial;mesh.sharedMaterials=materials;}}
    public static void DrawFogException(CommandBuffer commands,Camera camera){
        foreach(var meteor in active){
            if(meteor==null||!meteor.isActiveAndEnabled||meteor.surfaceMaterial==null)continue;
            int pass=meteor.surfaceMaterial.FindPass("FogRestore");if(pass<0)continue;
            if(meteor.meshes==null)meteor.meshes=meteor.GetComponentsInChildren<Renderer>();
            foreach(var renderer in meteor.meshes){
                if(renderer==null||!renderer.enabled||!renderer.gameObject.activeInHierarchy||(camera.cullingMask&(1<<renderer.gameObject.layer))==0)continue;
                for(int i=0;i<renderer.sharedMaterials.Length;i++)commands.DrawRenderer(renderer,meteor.surfaceMaterial,i,pass);
            }
        }
    }
}
