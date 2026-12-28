#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using Unity.Profiling;
using UnityEngine;
using System.Linq;

// Standalone, local only. Compare identical outdoor views and 7 seeded strikes after warm-up.
public sealed class MeteorPerformanceCheck : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-meteorPerf")<0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-fieldCheck")<0) return;
        var root=new GameObject("Meteor performance check");
        DontDestroyOnLoad(root);
        root.AddComponent<MeteorPerformanceCheck>();
    }

    MeteorStrike follow;
    Camera view;
    Vector3 look;
    float timeout;
    void LateUpdate()
    {
        if(view)view.transform.LookAt(follow && follow.IsAirborne ? follow.transform.position : look);
        if(timeout>0 && Time.realtimeSinceStartup>timeout)Application.Quit(2);
    }
    IEnumerator Start()
    {
        Application.runInBackground=true;
        timeout=Time.realtimeSinceStartup+195;
        yield return new WaitForSecondsRealtime(2);
        var dev=FindFirstObjectByType<DevPlay>();
        bool field=Array.IndexOf(Environment.GetCommandLineArgs(),"-fieldCheck")>=0;
        typeof(DevPlay).GetMethod("Launch",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(dev,new object[]{field?"Night1_MultiplayerTest":"Night 7"});
        for(int pass=0;pass<2;pass++)
        {
            yield return new WaitUntil(()=>NightTimeManager.Instance && !NightTransition.BlocksGameplay &&
                NightTimeManager.Instance.CurrentPlayer && NightTimeManager.Instance.CurrentPlayer.PresentationReady);
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
            var clock=NightTimeManager.Instance;
            var actor=clock.CurrentPlayer;
            if(field)
            {
                yield return FieldCheck(clock,actor);
                Application.Quit(); yield break;
            }
            view=actor.playerCamera.GetComponent<Camera>();
            var origin=StoryWorld.Ground(StoryWorld.Home+new Vector3(90,0,90));
            clock.GetComponent<StoryPresentation>().Cross(origin+Vector3.up*2);
            actor.transform.rotation=Quaternion.identity;
            look=StoryWorld.Ground(origin+Vector3.forward*22)+Vector3.up*6;
            yield return new WaitForSecondsRealtime(3);
            Debug.Log($"[MeteorPerf] run {pass+1} {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceName} view={view.transform.position}");
            yield return Measure("quiet",4,null,origin);
            yield return Measure("shower",12,clock,origin);
            yield return Measure("settled",5,null,origin);
            if(pass==1)
            {
                look=origin+Vector3.back*30+Vector3.up*3;
                yield return Measure("away",3,null,origin);
                look=StoryWorld.Ground(origin+Vector3.forward*22)+Vector3.up*6;
                yield return Measure("toward",3,null,origin);
                var contact=StoryWorld.Ground(origin+Vector3.forward*8);
                follow=MeteorStrike.CreateShowerStrike(Resources.Load<GameObject>("BurningMeteor"),clock.transform,contact,clock.WeatherTime+4.5,303);
                look=contact+Vector3.up*2;
                yield return Measure("follow",4.5f,null,origin);
                yield return Measure("impact",3,null,origin);
            }
            view=null;
            foreach(var locker in FindObjectsByType<LockerInteractionNew>(FindObjectsSortMode.None).OrderBy(v=>v.name))
            {
                var p=locker.transform.position;
                var toward=Vector3.ProjectOnPlane(new Vector3(2159,61,1228)-p,Vector3.up).normalized;
                clock.GetComponent<StoryPresentation>().Cross(p+toward*3+Vector3.up*2);
                yield return new WaitForSecondsRealtime(.3f);
                var parent=actor.playerCamera.parent;
                locker.Interact();
                yield return null;
                bool entered=locker.IsPlayerHidden();
                locker.Interact();
                yield return null;
                if(!entered || locker.IsPlayerHidden() || !actor.enabled || actor.playerCamera.parent!=parent)
                {Debug.LogError("[MeteorPerf] Locker test failed "+p);Application.Quit(1);yield break;}
            }
            Debug.Log("[MeteorPerf] solo lockers passed");
            if(pass==0)
            {
                view=null;
                yield return NightTransition.Instance.CompleteOffline("Night 7",false);
                yield return null;
            }
        }
        Debug.Log("[MeteorPerf] PASS");
        Application.Quit();
    }

    IEnumerator FieldCheck(NightTimeManager clock,PlayerController actor)
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        Application.targetFrameRate=60;
        yield return new WaitForSecondsRealtime(1);
        var power=PowerSystem.Instance;
        var source=power.transform.Find("Power status audio").GetComponent<AudioSource>();
        typeof(NightTimeManager).GetField("totalElapsedTime",flags).SetValue(clock,419.5f);
        var data=new float[512];
        float peak=0, until=Time.realtimeSinceStartup+4;
        bool played=false;
        while(Time.realtimeSinceStartup<until)
        {
            if(source.isPlaying)
            {
                played=true;source.GetOutputData(data,0);
                foreach(float value in data)peak=Mathf.Max(peak,Mathf.Abs(value));
            }
            yield return null;
        }
        Debug.Log($"[Field] outage={power.IsPowerOut} clip={power.powerOutSound} playing={played} peak={peak} listener={AudioListener.volume}");
        power.RestorePower();
        var monitor=FindFirstObjectByType<CrewStressMonitor>();
        var face=monitor.GetComponentsInChildren<Canvas>().First(c=>c.transform.position.x>monitor.transform.position.x);
        var lens=new GameObject("Monitor capture").AddComponent<Camera>();
        lens.enabled=false;
        lens.transform.position=face.transform.position-face.transform.forward*6;
        lens.transform.LookAt(face.transform.position);
        lens.fieldOfView=40;
        var rt=RenderTexture.GetTemporary(960,540,24);
        var old=RenderTexture.active;
        lens.targetTexture=rt;
        for(int i=0;i<2;i++)
        {
            if(i==1)typeof(CrewStressMonitor).GetMethod("SetText",flags).Invoke(monitor,new object[]{string.Join("\n",Enumerable.Repeat("WWWWWWWWWWWWWWWWWWWWWWWW  STRESSED 3/3",4))});
            Canvas.ForceUpdateCanvases();
            lens.Render();RenderTexture.active=rt;
            var image=new Texture2D(960,540,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,960,540),0,0);image.Apply();
            System.IO.File.WriteAllBytes("Logs/Monitor"+i+".png",image.EncodeToPNG());Destroy(image);
        }
        RenderTexture.active=old;lens.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Destroy(lens.gameObject);

        // Replay intermittent downhill ground contact with the same animation
        // data a remote player receives, followed by a deliberate jump.
        actor.enabled=false;
        var boots=actor.GetComponent<PlayerSurfaceAudio>();
        int before=boots.StepCount,landings=boots.LandingCount,jumps=boots.JumpCount;
        var animation=typeof(PlayerController).GetField("localAnimation",flags);
        var state=actor.LocalAnimation;
        state.Move=Vector2.up;state.Suppressed=false;state.Takeoff=false;
        var start=actor.transform.position;
        for(int i=0;i<180;i++)
        {
            if(i%18==0){state.JumpSequence++;state.Airborne=true;state.JumpedAt=Time.realtimeSinceStartupAsDouble;state.LandedAt=0;}
            if(i%18==9){state.Airborne=false;state.LandedAt=Time.realtimeSinceStartupAsDouble;}
            actor.transform.position=start+Vector3.forward*Mathf.PingPong(i*.095f,2);
            animation.SetValue(actor,state);
            yield return null;
        }
        Debug.Log($"[Field] steps={boots.StepCount-before} false landings={boots.LandingCount-landings}");
        state.JumpSequence++;state.Takeoff=true;state.Airborne=true;state.LandedAt=0;
        state.JumpedAt=Time.realtimeSinceStartupAsDouble;animation.SetValue(actor,state);
        yield return new WaitForSecondsRealtime(.45f);
        state.LandedAt=Time.realtimeSinceStartupAsDouble;state.Airborne=false;animation.SetValue(actor,state);
        yield return new WaitForSecondsRealtime(.1f);
        Debug.Log($"[Field] intentional jump={boots.JumpCount-jumps} total landings={boots.LandingCount-landings} repaired={!power.IsPowerOut}");
    }

    IEnumerator Measure(string label,float seconds,NightTimeManager clock,Vector3 origin)
    {
        var times=new float[12000];
        int frames=0,spawned=0;
        double spawnMs=0;
        long gc=0,main=0,render=0,gpu=0,draws=0;
        using var alloc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");
        using var cpu=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread");
        using var rt=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Render Thread");
        using var device=ProfilerRecorder.StartNew(ProfilerCategory.Render,"GPU Frame Time");
        using var batches=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
        double start=Time.realtimeSinceStartupAsDouble;
        while(Time.realtimeSinceStartupAsDouble-start<seconds && frames<times.Length)
        {
            if(clock && spawned<7 && Time.realtimeSinceStartupAsDouble-start>=spawned*.85)
            {
                double begin=Time.realtimeSinceStartupAsDouble;
                var p=StoryWorld.Ground(origin+new Vector3((spawned%3-1)*8,0,15+spawned*3));
                MeteorStrike.CreateShowerStrike(Resources.Load<GameObject>("BurningMeteor"),clock.transform,p,clock.WeatherTime+4.5,100+spawned);
                spawnMs+=(Time.realtimeSinceStartupAsDouble-begin)*1000;
                spawned++;
            }
            yield return null;
            times[frames++]=Time.unscaledDeltaTime*1000;
            gc+=alloc.LastValue;main+=cpu.LastValue;render+=rt.LastValue;gpu+=device.LastValue;draws+=batches.LastValue;
        }
        double elapsed=Time.realtimeSinceStartupAsDouble-start;
        Array.Sort(times,0,frames);
        Debug.Log($"[MeteorPerf] {label} fps={frames/elapsed:F1} p95={times[frames*95/100]:F1}ms worst={times[frames-1]:F1}ms main={main/1e6/frames:F1}ms render={render/1e6/frames:F1}ms gpu={gpu/1e6/frames:F1}ms gc={gc/frames}B draws={draws/frames} spawnTotal={spawnMs:F1}ms rocks={FindObjectsByType<MeteorStrike>(FindObjectsSortMode.None).Length} audio={Resources.FindObjectsOfTypeAll<AudioClip>().Length} (zero timing = unavailable)");
    }
}
#endif
