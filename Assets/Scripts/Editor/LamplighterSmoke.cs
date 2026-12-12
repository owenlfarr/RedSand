using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
static class LamplighterSmoke
{
    const string Flag="LamplighterSmoke";
    static double start;
    static LamplighterSmoke() { EditorApplication.delayCall+=Begin; EditorApplication.update+=Check; }
    static void Begin(){
        if (!File.Exists("Temp/LampSmoke.request") || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete("Temp/LampSmoke.request");
        try{
            new NetworkSceneIdentityBuildCheck().OnPreprocessBuild(null);
            var model=Resources.Load<GameObject>("Lamplighter");
            var parts=model.GetComponentsInChildren<Transform>(true);
            if(!parts.Any(p=>p.name=="Lantern") || !parts.Any(p=>p.name=="LampGlass"))throw new Exception("Missing lamp hierarchy");
            SessionState.SetString(Flag+"Scene",AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Night 6.unity");
            SessionState.SetBool(Flag,true); EditorApplication.isPlaying=true;
        }catch(Exception e){File.WriteAllText("Temp/LampSmoke.result",e.ToString());}
    }
    static object Field(object o,string name)=>o.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);
    static void Check(){
        if(!SessionState.GetBool(Flag,false))return;
        if(!EditorApplication.isPlaying){if(SessionState.GetBool(Flag+"Done",false)){
            SessionState.SetBool(Flag,false);SessionState.SetBool(Flag+"Done",false);
            EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(SessionState.GetString(Flag+"Scene",""));}return;}
        if(start==0){
            start=EditorApplication.timeSinceStartup;
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name!="Night 6")
                UnityEngine.SceneManagement.SceneManager.LoadScene("Night 6");
        }
        var l=UnityEngine.Object.FindFirstObjectByType<Lamplighter>();
        if(EditorApplication.timeSinceStartup-start<4 || (!l || NightTransition.BlocksGameplay) && EditorApplication.timeSinceStartup-start<65)return;
        try{
            var player=UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            var body=(GameObject)Field(l,"body");var head=(Transform)Field(l,"head");var roof=(Transform)Field(l,"roof");
            if (!player || !roof || head.position.y-body.transform.position.y<8 || !((Light)Field(l,"lamp")).isActiveAndEnabled)throw new Exception("Missing player, roof, elevation or light");
            var think=typeof(Lamplighter).GetMethod("Think",BindingFlags.NonPublic|BindingFlags.Instance);
            var sheltered=typeof(Lamplighter).GetMethod("Sheltered",BindingFlags.NonPublic|BindingFlags.Instance);
            string diagnostic="";
            for(int i=0;i<20;i++){
                var pos=body.transform.position+Quaternion.Euler(0,(i%5-2)*7,0)*body.transform.forward*(25+i/5*8);
                if(Physics.Raycast(pos+Vector3.up*24,Vector3.down,out var ground,60,~0,QueryTriggerInteraction.Ignore))pos.y=ground.point.y+.9f;
                player.transform.position=pos;Physics.SyncTransforms();
                typeof(Lamplighter).GetField("nextScan",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(l,0f);
                think.Invoke(l,null);
                if((PlayerController)Field(l,"victim"))break;
                diagnostic=" player="+pos+" head="+head.position+" forward="+body.transform.forward+" safe="+sheltered.Invoke(l,new object[]{player})+" hits="+string.Join(",",Physics.RaycastAll(head.position,(pos+Vector3.up-head.position).normalized,Vector3.Distance(pos,head.position)).Select(h=>h.collider.name));
            }
            if(!(PlayerController)Field(l,"victim"))throw new Exception("Exposed lock failed"+diagnostic);
            var show=typeof(Lamplighter).GetMethod("Pose",BindingFlags.NonPublic|BindingFlags.Instance);
            show.Invoke(l,null);
            var camera=player.GetComponentInChildren<Camera>(true);
            var saved=camera.targetTexture;var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(1152,768,24);camera.targetTexture=rt;
            camera.transform.position=body.transform.position+body.transform.right*12+body.transform.forward*7+Vector3.up*1.8f;camera.transform.LookAt(body.transform.position+Vector3.up*5);
            camera.Render();RenderTexture.active=rt;
            var frame=new Texture2D(1152,768,TextureFormat.RGB24,false);
            frame.ReadPixels(new Rect(0,0,1152,768),0,0);frame.Apply();
            File.WriteAllBytes(@"C:\Users\rhode\Documents\Codex\2026-12-10\all-right\Lamplighter-Night6.png",frame.EncodeToPNG());
            camera.targetTexture=saved;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.Destroy(frame);
            var call=typeof(Lamplighter).GetMethod("TryCall",BindingFlags.NonPublic|BindingFlags.Static);
            var bunker=(Collider)Field(l,"bunker");
            if(!(bool)call.Invoke(null,new object[]{l,body.transform.position,null}) || (bool)call.Invoke(null,new object[]{l,bunker.bounds.center,null}))
                throw new Exception("Outdoor pursuit or bunker exemption failed");
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=(head.position+player.transform.position)*.5f;wall.transform.localScale=Vector3.one*6;Physics.SyncTransforms();think.Invoke(l,null);
            if(!(PlayerController)Field(l,"victim") || (float)Field(l,"lostTime")<=0)throw new Exception("Cover memory failed");
            typeof(Lamplighter).GetField("lostTime",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(l,15f);think.Invoke(l,null);
            if((PlayerController)Field(l,"victim"))throw new Exception("Cover release failed");
            typeof(Lamplighter).GetField("victim",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(l,player);
            player.transform.position=roof.position-Vector3.up*3;Physics.SyncTransforms();think.Invoke(l,null);
            if((PlayerController)Field(l,"victim"))throw new Exception("Station release failed");
            typeof(Lamplighter).GetField("victim",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(l,player);
            player.transform.position=bunker.bounds.center;Physics.SyncTransforms();think.Invoke(l,null);
            if((PlayerController)Field(l,"victim"))throw new Exception("Bunker release failed");
            File.WriteAllText("Temp/LampSmoke.result","PASS bunker shelter and enemy exception, outdoor pursuit,  Night 6 loaded, canonical NGO IDs, giant, light, exposed-player acquisition, cover memory and deadline, station release. Height "+(head.position.y-body.transform.position.y));
        }catch(Exception e){File.WriteAllText("Temp/LampSmoke.result",e.ToString());}
        SessionState.SetBool(Flag+"Done",true);EditorApplication.isPlaying=false;
    }
}
