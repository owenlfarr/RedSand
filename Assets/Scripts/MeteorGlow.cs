using UnityEngine;
using UnityEngine.SceneManagement;

[ExecuteAlways]
public sealed class MeteorGlow : MonoBehaviour
{
    public Material surfaceMaterial;
    Renderer[] meshes;
    void OnEnable(){meshes=GetComponentsInChildren<Renderer>();}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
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
}
