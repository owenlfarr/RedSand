using UnityEngine;
using UnityEngine.SceneManagement;

[ExecuteAlways]
public sealed class MeteorGlow : MonoBehaviour
{
    // Authored meteors are bound in Loaded. Shower prefabs register as they spawn.
    static readonly System.Collections.Generic.HashSet<MeteorGlow> active = new();
    public static float RequiredViewDistance(Vector3 eye)
    {
        float distance = MeteorStrikeEffects.RequiredViewDistance(eye);
        foreach (var glow in active)
        {
            foreach (var renderer in glow.meshes)
            {
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var bounds = renderer.bounds;
                distance = Mathf.Max(distance,Vector3.Distance(eye,bounds.center)+bounds.extents.magnitude+10);
            }
        }
        return distance;
    }
    public Material surfaceMaterial;
    public AudioClip flybyClip;
    Renderer[] meshes;
    void OnEnable()
    {
        meshes=GetComponentsInChildren<MeshRenderer>(true);
        active.Add(this);
    }
    void OnDisable() => active.Remove(this);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Initialize(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);}
    static void Loaded(Scene scene,LoadSceneMode mode){
        if (scene.name=="Night 7") MeteorStrike.PrepareAudio();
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
    public void ApplyMaterial(){meshes=GetComponentsInChildren<MeshRenderer>(true);if(surfaceMaterial==null)return;foreach(var mesh in meshes){var materials=mesh.sharedMaterials;for(int i=0;i<materials.Length;i++)materials[i]=surfaceMaterial;mesh.sharedMaterials=materials;}}
}
