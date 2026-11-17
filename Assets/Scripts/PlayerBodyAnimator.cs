using UnityEngine;
using Unity.Netcode;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Each observer evaluates the same atomic snapshot against the synchronized clock.
[RequireComponent(typeof(PlayerController))]
[DefaultExecutionOrder(100)]
public class PlayerBodyAnimator : MonoBehaviour
{
    public Animator bodyAnimator;
    public float animationDampTime=.1f;
    [Header("Emote")]
    [SerializeField] AnimationClip danceAnimation;
    [Tooltip("Visual heading into sideways movement; strafe clips still supply the lateral footwork.")]
    [Range(0,45)] public float strafeTurnAngle=30f;
    public float modelTurnSpeed=240f;
    Transform visualRoot;Quaternion visualRestRotation;float visualYaw;
    void CacheVisualRoot(){
        if(bodyAnimator==null||bodyAnimator.transform==transform)return;
        if(visualRoot==bodyAnimator.transform)return;
        visualRoot=bodyAnimator.transform;visualRestRotation=visualRoot.localRotation;visualYaw=0;
    }
    void TurnModel(Vector2 move,bool suppressed){
        CacheVisualRoot();if(visualRoot==null)return;
        // Move remains camera-relative so diagonal input retains the matching strafe blend.
        // Rotate only the visual child: mouse heading, camera and network root stay independent.
        float target=suppressed?0:move.x*strafeTurnAngle;
        visualYaw=Mathf.MoveTowardsAngle(visualYaw,target,modelTurnSpeed*Time.deltaTime);
        visualRoot.localRotation=Quaternion.AngleAxis(visualYaw,Vector3.up)*visualRestRotation;
    }
    void OnDisable(){if(visualRoot!=null)visualRoot.localRotation=visualRestRotation;visualYaw=0;StopDance();}
    static readonly int X=Animator.StringToHash("velocityX"),Z=Animator.StringToHash("velocityZ"),Gait=Animator.StringToHash("gait"),JumpTime=Animator.StringToHash("jumpTime");
    static readonly int Locomotion=Animator.StringToHash("Base Layer.Locomotion"),Jump=Animator.StringToHash("Base Layer.Jump");
    PlayerController player;NetworkPlayerMovementState movement;
    float jumpLength=2.3666667f;bool jumping,initialized;RuntimeAnimatorController configured;
    PlayableGraph danceGraph;float danceElapsed;
    public bool IsPlayingJump=>jumping;
    public float JumpPhase {get;private set;}
    void Awake(){player=GetComponent<PlayerController>();movement=GetComponent<NetworkPlayerMovementState>();}
    void OnEnable(){initialized=false;jumping=false;}
    void LateUpdate(){
        if(bodyAnimator==null||!bodyAnimator.enabled||!bodyAnimator.gameObject.activeInHierarchy)return;
        if (Input.GetKeyDown(KeyCode.Alpha4) && IsLocalCharacter())
        {
            if (player != null && player.IsSpawned) player.RequestDanceServerRpc();
            else PlayDance();
        }
        if (danceGraph.IsValid())
        {
            danceElapsed += Time.deltaTime;
            if (danceAnimation == null || danceElapsed >= danceAnimation.length)
            {
                StopDance();
            }
            else
            {
                return;
            }
        }
        if(configured!=bodyAnimator.runtimeAnimatorController){configured=bodyAnimator.runtimeAnimatorController;initialized=false;jumping=false;if(configured!=null)foreach(var clip in configured.animationClips)if(clip.name=="AstronautJump"){jumpLength=clip.length;break;}}
        if(!bodyAnimator.HasState(0,Locomotion)||!bodyAnimator.HasState(0,Jump))return;
        var state=movement!=null&&movement.IsSpawned?movement.Animation.Value:player.LocalAnimation;
        if((movement!=null&&movement.IsSpawned&&!movement.MovementEnabled.Value)||NightTransition.BlocksGameplay||GetComponent<OxygenSystem>()?.IsDead()==true)state.Suppressed=true;
        Vector2 move=state.Suppressed?Vector2.zero:Vector2.ClampMagnitude(state.Move,1);
        bodyAnimator.applyRootMotion=false;
        bodyAnimator.SetFloat(X,move.x,animationDampTime,Time.deltaTime);bodyAnimator.SetFloat(Z,move.y,animationDampTime,Time.deltaTime);
        bodyAnimator.SetFloat(Gait,state.Sprint&&move.sqrMagnitude>.001f?1:0,animationDampTime,Time.deltaTime);
        bool online=NetworkManager.Singleton!=null&&NetworkManager.Singleton.IsListening;
        double now=online?NetworkManager.Singleton.ServerTime.Time:Time.realtimeSinceStartupAsDouble;
        bool jump=AstronautJumpTiming.Sample(state,now,jumpLength,out float phase);JumpPhase=phase;
        bodyAnimator.SetFloat(JumpTime,Mathf.Clamp01(phase));
        if(!initialized){bodyAnimator.Play(jump?Jump:Locomotion,0,jump?phase:0);initialized=true;}
        else if(jump!=jumping)bodyAnimator.CrossFadeInFixedTime(jump?Jump:Locomotion,jump?.06f:.1f,0);
        TurnModel(move,state.Suppressed);
        jumping=jump;
    }
    bool IsLocalCharacter()=>player==null||!player.IsSpawned||player.IsOwner;
    public void PlayDanceFromNetwork(){PlayDance();}
    void PlayDance(){
        if(danceAnimation==null||danceAnimation.length<=0)return;
        StopDance();
        danceGraph=PlayableGraph.Create("PlayerDance");
        danceGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var playable=AnimationClipPlayable.Create(danceGraph,danceAnimation);
        playable.SetApplyFootIK(true);
        var output=AnimationPlayableOutput.Create(danceGraph,"Dance",bodyAnimator);
        output.SetSourcePlayable(playable);
        danceElapsed=0;
        initialized=false;
        danceGraph.Play();
    }
    void StopDance(){
        if(danceGraph.IsValid())danceGraph.Destroy();
        danceElapsed=0;
        initialized=false;
    }
}
