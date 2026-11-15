using UnityEngine;

// Player movement audio is intentionally disabled. Keep the component/API so
// existing prefabs and development fixtures retain valid references.
[RequireComponent(typeof(PlayerController))]
[DisallowMultipleComponent]
public sealed class PlayerSurfaceAudio : MonoBehaviour
{
    public const float WalkStepDistance=1.7f,RunStepDistance=2.4f;
    public int StepCount=>0;
    public int JumpCount=>0;
    public int LandingCount=>0;
    public bool LastWasBunker=>false;
    public AudioSource BunkerSource=>null;
    public AudioSource SurfaceSource=>null;
    void Awake(){SilenceExistingBootSources();}
    void OnEnable(){SilenceExistingBootSources();}
    void SilenceExistingBootSources(){
        foreach(var source in GetComponentsInChildren<AudioSource>(true)){
            if(source.gameObject.name!="Bunker boot sounds"&&source.gameObject.name!="Surface boot sounds")continue;
            source.Stop();source.playOnAwake=false;source.enabled=false;
        }
    }
}
