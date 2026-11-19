using UnityEngine;
using UnityEngine.SceneManagement;

[ExecuteAlways]
public sealed class MeteorGlow : MonoBehaviour
{
    static readonly System.Collections.Generic.List<Renderer> distantMeshes=new System.Collections.Generic.List<Renderer>();
    static float nextMeshRefresh=-1;
    public static float RequiredViewDistance(Vector3 eye){
        // Also recognize authored spheres by their material, regardless of name.
        if(Time.realtimeSinceStartup>=nextMeshRefresh){
            nextMeshRefresh=Time.realtimeSinceStartup+1;distantMeshes.Clear();
            foreach(var renderer in Resources.FindObjectsOfTypeAll<MeshRenderer>()){
                if(!renderer.gameObject.scene.IsValid()||!renderer.gameObject.scene.isLoaded)continue;
                foreach(var material in renderer.sharedMaterials)
                    if(material!=null&&material.shader!=null&&material.shader.name=="RedSand/Burning Meteor"){distantMeshes.Add(renderer);break;}
            }
        }
        float distance=0;
        foreach(var renderer in distantMeshes){
            if(renderer==null||!renderer.enabled||!renderer.gameObject.activeInHierarchy)continue;
            var bounds=renderer.bounds;distance=Mathf.Max(distance,Vector3.Distance(eye,bounds.center)+bounds.extents.magnitude+10);
        }
        return Mathf.Max(distance, MeteorStrikeEffects.RequiredViewDistance(eye));
    }
    public Material surfaceMaterial;
    public AudioClip flybyClip;
    Renderer[] meshes;
    void OnEnable(){meshes=GetComponentsInChildren<Renderer>();}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    static void Loaded(Scene scene,LoadSceneMode mode){
        nextMeshRefresh=-1;
        if(!NightTransition.IsNightScene(scene.name))return;
        if(!MeteorStrike.SupportsScene(scene.name)){
            foreach(var root in scene.GetRootGameObjects())foreach(var candidate in root.GetComponentsInChildren<Transform>(true)){
                bool hide=string.Equals(candidate.name,"Meteor",System.StringComparison.OrdinalIgnoreCase)||string.Equals(candidate.name,"Meteorite",System.StringComparison.OrdinalIgnoreCase)||candidate.GetComponent<MeteorGlow>()!=null;
                var mesh=candidate.GetComponent<Renderer>();
                if(mesh!=null)foreach(var material in mesh.sharedMaterials)
                    if(material!=null&&material.shader!=null&&material.shader.name=="RedSand/Burning Meteor")hide=true;
                if(hide)candidate.gameObject.SetActive(false);
            }
            return;
        }
        var prefab=Resources.Load<GameObject>("BurningMeteor");if(prefab==null){Debug.LogWarning("Meteor prefab is not installed.");return;}
        foreach(var root in scene.GetRootGameObjects())foreach(var candidate in root.GetComponentsInChildren<Transform>(true)){
            var renderer=candidate.GetComponent<Renderer>();
            bool isMeteor=string.Equals(candidate.name,"Meteor",System.StringComparison.OrdinalIgnoreCase)||candidate.GetComponent<MeteorGlow>()!=null;
            if(renderer!=null)foreach(var material in renderer.sharedMaterials)
                if(material!=null&&material.shader!=null&&material.shader.name=="RedSand/Burning Meteor")isMeteor=true;
            if(!isMeteor)continue;
            var glow=candidate.GetComponent<MeteorGlow>();if(glow==null)glow=candidate.gameObject.AddComponent<MeteorGlow>();
            glow.surfaceMaterial=prefab.GetComponent<MeteorGlow>().surfaceMaterial;glow.flybyClip=prefab.GetComponent<MeteorGlow>().flybyClip;glow.ApplyMaterial();
            if(candidate.GetComponent<MeteorStrike>()==null)candidate.gameObject.AddComponent<MeteorStrike>();return;
        }
        var instance=Instantiate(prefab);instance.name="Meteor";SceneManager.MoveGameObjectToScene(instance,scene);
        if(instance.GetComponent<MeteorStrike>()==null)instance.AddComponent<MeteorStrike>();
    }
    public void ApplyMaterial(){meshes=GetComponentsInChildren<Renderer>();if(surfaceMaterial==null)return;foreach(var mesh in meshes){var materials=mesh.sharedMaterials;for(int i=0;i<materials.Length;i++)materials[i]=surfaceMaterial;mesh.sharedMaterials=materials;}}
}
