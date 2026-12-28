#if DEVELOPMENT_BUILD || UNITY_EDITOR
using UnityEngine;
using System;
using System.Collections;
using System.Reflection;
using System.IO;

// Development-only local Dev Play smoke test. No automatic capture in production.
public sealed class SurveyVisualCheck : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-surveyVisual")<0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-northVisual")<0) return;
        var g=new GameObject("Survey visual check");
        DontDestroyOnLoad(g);g.AddComponent<SurveyVisualCheck>();
    }
    float stop;
    void Update(){if(stop>0 && Time.realtimeSinceStartup>stop) Application.Quit(2);}
    IEnumerator Start()
    {
        stop=Time.realtimeSinceStartup+220;
        Application.runInBackground=true;Application.targetFrameRate=35;QualitySettings.vSyncCount=0;
        Directory.CreateDirectory("Logs/SurveyVisual");
        yield return new WaitForSecondsRealtime(2);
        var dev=FindFirstObjectByType<DevPlay>();
        bool north=Array.IndexOf(Environment.GetCommandLineArgs(),"-northVisual")>=0;
        typeof(DevPlay).GetMethod("Launch",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(dev,new object[]{north?"Night 4":"Night 9"});
        yield return new WaitUntil(()=>NightTimeManager.Instance && !NightTransition.BlocksGameplay &&
            NightTimeManager.Instance.CurrentPlayer && NightTimeManager.Instance.CurrentPlayer.PresentationReady);
        var c=NightTimeManager.Instance;
        if(north){yield return NorthVisual(c);yield break;}
        var actor=c.CurrentPlayer;
        var presentation=c.GetComponent<StoryPresentation>();
        typeof(NightTimeManager).GetField("totalElapsedTime",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(c,185f);
        float start=Time.realtimeSinceStartup;int frames=0;
        while(Time.realtimeSinceStartup-start<7){frames++;yield return null;}
        Debug.Log("[Survey] live threat frames "+frames+" in "+(Time.realtimeSinceStartup-start)+" s");
        c.DevCheckpoint();
        yield return new WaitForSecondsRealtime(1);
        presentation.Cross(c.Record.lid+Vector3.back*5+Vector3.up*1.8f);
        yield return new WaitForSecondsRealtime(.8f);
        c.WalkAction(1);
        yield return new WaitForSecondsRealtime(1);
        Debug.Log("[Survey] entry "+actor.transform.position);
        presentation.Cross(StoryWorld.Wall+new Vector3(0,-.8f,9));
        yield return new WaitForSecondsRealtime(1);
        for(int i=0;i<10;i++){
            yield return new WaitForEndOfFrame();
            actor.transform.rotation=Quaternion.Euler(0,180,0);
            actor.playerCamera.LookAt(StoryWorld.Wall+Vector3.down);
        }
        Debug.Log("[Survey] wall "+actor.transform.position+" phase="+c.Record.phase);
        var camera=actor.playerCamera.GetComponent<Camera>();
        Physics.SyncTransforms();
        foreach(var h in Physics.RaycastAll(camera.transform.position,(StoryWorld.Wall+Vector3.down*2-camera.transform.position).normalized,12))
            Debug.Log("[Survey] center "+h.collider.name+" "+h.point);
        foreach(var h in Physics.RaycastAll(StoryWorld.Wall+Vector3.forward*4,Vector3.down,6))
            Debug.Log("[Survey] ground "+h.collider.name+" "+h.point);
        Capture(camera,"room");
        presentation.Cross(clockRadio(c));
        c.WalkAction(4);
        yield return new WaitUntil(()=>c.Record.phase==NightTimeManager.Broadcast);
        var state=c.Record;
        state.duration=28;
        typeof(NightTimeManager).GetProperty("Record",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(c,state);
        foreach(float f in new[]{.08f,.2f,.37f,.51f,.65f,.82f,.94f})
        {
            yield return new WaitUntil(()=>c.StoryTime>=c.Record.film+c.Record.duration*f);
            yield return new WaitForEndOfFrame();
            var lens=GameObject.Find("Transmission camera").GetComponent<Camera>();
            var canvas=GameObject.Find("Field orders").GetComponent<Canvas>();
            Debug.Log("[Survey] shot "+f+" camera "+lens.transform.position+" enabled="+lens.enabled+" canvas="+canvas.enabled);
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=lens;canvas.planeDistance=.15f;
            Canvas.ForceUpdateCanvases();
            Capture(lens,"film"+Mathf.RoundToInt(f*100));
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        }
        yield return new WaitForSecondsRealtime(1);
        Debug.Log("[Survey] Finished visual check");Application.Quit();
    }
    IEnumerator NorthVisual(NightTimeManager c)
    {
        const BindingFlags fields=BindingFlags.NonPublic|BindingFlags.Instance;
        var console=FindFirstObjectByType<SCameraNightVisionInteraction>();
        c.GetComponent<StoryPresentation>().Cross(console.ConsolePoint.position+Vector3.left*2.4f);
        yield return new WaitForSecondsRealtime(.4f);
        typeof(SCameraNightVisionInteraction).GetField("viewing",fields).SetValue(console,true);
        typeof(NightTimeManager).GetField("hourTimer",fields).SetValue(c,180f);
        typeof(NightTimeManager).GetField("totalElapsedTime",fields).SetValue(c,180f);
        yield return new WaitUntil(()=>c.TrackAge>0);
        var folder=Path.GetFullPath("Logs/SurveyVisual");
        yield return new WaitUntil(()=>c.TrackAge>=30);
        ScreenCapture.CaptureScreenshot(Path.Combine(folder,"North.png"));
        yield return new WaitUntil(()=>c.TrackAge>=HorizonWalker.Duration+1);
        ScreenCapture.CaptureScreenshot(Path.Combine(folder,"Replay.png"));
        yield return new WaitForSecondsRealtime(.5f);
        var recorder=typeof(SCameraNightVisionInteraction).GetMethod("UpdateRecorder",fields);
        var progress=typeof(SCameraNightVisionInteraction).GetField("trackHold",fields);
        recorder.Invoke(console,new object[]{true});
        recorder.Invoke(console,new object[]{false});
        if (c.TrackSaved || (float)progress.GetValue(console)!=0) throw new Exception("Interrupted recording");
        progress.SetValue(console,1.24999f);
        recorder.Invoke(console,new object[]{true});
        yield return new WaitForSecondsRealtime(.4f);
        ScreenCapture.CaptureScreenshot(Path.Combine(folder,"Routed.png"));
        yield return new WaitForSecondsRealtime(1);
        Debug.Log("[North] saved="+c.TrackSaved+" channel="+c.Sector);
        Application.Quit(c.TrackSaved?0:1);
    }
    void Capture(Camera camera,string id)
    {
        var rt=RenderTexture.GetTemporary(960,540,24);
        var previous=camera.targetTexture;var last=RenderTexture.active;
        camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var pixels=new Texture2D(960,540,TextureFormat.RGB24,false);
        pixels.ReadPixels(new Rect(0,0,960,540),0,0);pixels.Apply();
        File.WriteAllBytes("Logs/SurveyVisual/"+id+".png",pixels.EncodeToPNG());
        camera.targetTexture=previous;RenderTexture.active=last;RenderTexture.ReleaseTemporary(rt);Destroy(pixels);
    }
    Vector3 clockRadio(NightTimeManager c)=>c.radio.position+Vector3.right*3;
}
#endif
