#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;
using System;
using System.Collections;
using System.Reflection;
using System.IO;

// Feed snapshots between PlayerController and PlayerBodyAnimator. Capture the
// actual camera and the fully skinned astronaut from an observer's viewpoint.
[DefaultExecutionOrder(50)]
public sealed class AstronautLookCheck : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-lookCheck")<0)return;
        var root=new GameObject("Astronaut look probe");
        DontDestroyOnLoad(root);
        root.AddComponent<AstronautLookCheck>();
    }
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly FieldInfo Pitch=typeof(PlayerController).GetField("verticalRotation",Private);
    static readonly FieldInfo AnimationState=typeof(PlayerController).GetField("localAnimation",Private);
    PlayerController player;
    PlayerAnimationSnapshot state;
    Camera side;
    float timeout;
    void LateUpdate()
    {
        if(player)AnimationState.SetValue(player,state);
        if(Time.realtimeSinceStartup>timeout) Application.Quit(2);
    }
    IEnumerator Start()
    {
        timeout=Time.realtimeSinceStartup+150;
        Application.runInBackground=true;
        yield return new WaitForSecondsRealtime(2);
        var dev=FindFirstObjectByType<DevPlay>();
        typeof(DevPlay).GetMethod("Launch",Private).Invoke(dev,new object[]{"Night 7"});
        yield return new WaitUntil(()=>NightTimeManager.Instance && !NightTransition.BlocksGameplay &&
            NightTimeManager.Instance.CurrentPlayer && NightTimeManager.Instance.CurrentPlayer.PresentationReady);
        player=NightTimeManager.Instance.CurrentPlayer;
        var body=player.GetComponent<PlayerBodyAnimator>();
        var deck=GameObject.CreatePrimitive(PrimitiveType.Cube);
        deck.transform.localScale=new Vector3(24,1,24);
        deck.transform.position=StoryWorld.Home+Vector3.up*160;
        NightTimeManager.Instance.GetComponent<StoryPresentation>().Cross(deck.transform.position+Vector3.up*2.4f);
        player.transform.rotation=Quaternion.identity;
        var key=new GameObject("Test key").AddComponent<Light>();
        key.type=LightType.Directional;key.transform.rotation=Quaternion.Euler(35,-130,0);
        var fill=new GameObject("Test fill").AddComponent<Light>();
        fill.type=LightType.Directional;fill.intensity=.55f;fill.transform.rotation=Quaternion.Euler(10,25,0);
        side=new GameObject("Observer").AddComponent<Camera>();
        side.enabled=false;side.fieldOfView=52;side.clearFlags=CameraClearFlags.SolidColor;
        side.backgroundColor=new Color(.2f,.22f,.24f);
        yield return new WaitForSecondsRealtime(1);
        var target=player.transform.position+Vector3.up*.55f;
        side.transform.position=target+new Vector3(5.5f,.3f,2.2f);
        side.transform.LookAt(target);
        foreach(string pose in new[]{"idle","up","down","strafe","run","jump","dance","reset"})
        {
            float pitch=pose=="idle"||pose=="reset"?0:pose=="up"?-65:pose=="strafe"?10:78;
            player.GetComponent<OxygenSystem>().SetFlashlightEnabled(pose!="idle");
            Pitch.SetValue(player,pitch);
            state=new PlayerAnimationSnapshot{
                Move=pose=="strafe"?Vector2.right:pose=="run"?Vector2.up:Vector2.zero,
                Sprint=pose=="run",Airborne=pose=="jump",Takeoff=pose=="jump",
                JumpSequence=pose=="jump"?1u:0u,JumpedAt=Time.realtimeSinceStartupAsDouble
            };
            if(pose=="dance")body.PlayDanceFromNetwork();
            if(pose=="reset")body.bodyAnimator.Play("Base Layer.Locomotion");
            yield return new WaitForSecondsRealtime(pose=="jump"?.42f:.75f);
            yield return new WaitForEndOfFrame();
            Capture(side,pose);
            if(pose=="down"||pose=="run")Capture(player.playerCamera.GetComponent<Camera>(),pose+"-owner");
            Debug.Log($"[Look] {pose} pitch={player.GetCameraPitch()} bend={typeof(PlayerBodyAnimator).GetField("bend",Private).GetValue(body)} jump={body.IsPlayingJump}");
        }
        var clock=NightTimeManager.Instance;
        var drill=FindFirstObjectByType<DrillSystem>();
        var site=StoryWorld.Ground(StoryWorld.Home+new Vector3(60,0,60));
        var point=StoryWorld.Ground(site+Vector3.back*4);
        clock.GetComponent<StoryPresentation>().Cross(point+Vector3.back*3+Vector3.up*2);
        if (!drill.RequireMeteoriteDrilling(site,2)) throw new Exception("No survey drill");
        var sample=drill.CurrentRelocation;
        var apply=typeof(DrillSystem).GetMethod("CommitRelocation",Private);
        sample.Stage=DrillRelocationStage.Carried;sample.Carrier=0;
        apply.Invoke(drill,new object[]{sample});
        yield return new WaitForSecondsRealtime(.3f);
        sample.Stage=DrillRelocationStage.Deployed;sample.Position=point;sample.Carrier=ulong.MaxValue;
        apply.Invoke(drill,new object[]{sample});
        yield return new WaitForSecondsRealtime(1);
        side.fieldOfView=43;
        side.transform.position=point+new Vector3(1.5f,1.8f,-4.1f);
        side.transform.LookAt(point+Vector3.up*1.25f);
        Capture(side,"drill");
        var stand=(Transform)typeof(DrillSystem).GetField("fieldStand",Private).GetValue(drill);
        int feet=0;
        foreach(Transform part in stand)
            if(part.name=="Ground shoe")
            {
                feet++;
                if(Mathf.Abs(part.position.y-StoryWorld.Ground(part.position).y)>.1f) throw new Exception("Floating foot");
            }
        if(feet!=4) throw new Exception("Incomplete frame");
        Debug.Log("[Look] PASS drill feet and deployment");
        clock.Choose(true);
        yield return new WaitForSecondsRealtime(1);
        typeof(NightTimeManager).GetField("nextResponse",Private).SetValue(clock,1f);
        yield return new WaitForSecondsRealtime(1);
        if(!clock.InvestigatingField) throw new Exception("Field search did not start");
        Debug.Log("[Look] PASS survey search on deployment");
        int wins=0;
        for(int i=0;i<100;i++) if(BlindLungeMonster.SearchSucceeds(i/100f)) wins++;
        if(wins!=25 || BlindLungeMonster.SearchSucceeds(.25f)) throw new Exception("Rock probability");
        Debug.Log("[Look] PASS 25 percent rock band");
        side.transform.position=point+Vector3.up*4;
        side.transform.rotation=Quaternion.Euler(-18,0,0);
        side.farClipPlane=150;
        var weather=new NightWeatherPresentation(clock.transform);
        var storm=new WeatherSnapshot { Kind=NightWeather.StaticStorm, Seed=416,
            Start=point+Vector3.forward*64, End=point+Vector3.forward*64, StartsAt=0, EndsAt=42 };
        var noise=new System.Random(storm.Seed);
        for (int i=0;i<4;i++) noise.NextDouble();
        weather.DrawFrame(storm,.54+noise.NextDouble()*.85,side,true);
        Capture(side,"lightning");
        weather.Dispose();
        Application.Quit();
    }
    internal static void Capture(Camera camera,string pose)
    {
        var rt=RenderTexture.GetTemporary(640,420,24);
        var previous=camera.targetTexture;
        var active=RenderTexture.active;
        camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var texture=new Texture2D(640,420,TextureFormat.RGB24,false);
        texture.ReadPixels(new Rect(0,0,640,420),0,0);texture.Apply();
        File.WriteAllBytes("Logs/Look-"+pose+".png",texture.EncodeToPNG());
        camera.targetTexture=previous;RenderTexture.active=active;RenderTexture.ReleaseTemporary(rt);Destroy(texture);
    }
}
#endif
