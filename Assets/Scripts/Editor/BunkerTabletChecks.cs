#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
public static class BunkerTabletChecks
{
    static int checks;
    static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static object Call(BunkerTablet tablet,string method) => typeof(BunkerTablet).GetMethod(method,Flags).Invoke(tablet,null);
    static T Get<T>(BunkerTablet tablet,string field) => (T)typeof(BunkerTablet).GetField(field,Flags).GetValue(tablet);
    static void Set(BunkerTablet tablet,string field,object value) => typeof(BunkerTablet).GetField(field,Flags).SetValue(tablet,value);
    static void Check(bool okay,string message) {if(!okay)throw new Exception(message);checks++;}
    public static void Run()
    {
        Directory.CreateDirectory("Logs");
        var actors=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/NetworkRealPlayer.prefab");
        var actor=UnityEngine.Object.Instantiate(prefab);
        var player=actor.GetComponent<PlayerController>();
        var tablet=actor.AddComponent<BunkerTablet>(); Call(tablet,"Awake");
        Check(player.playerCamera!=null,"real prefab camera assigned");
        Call(tablet,"BuildView"); Set(tablet,"slide",1f); Call(tablet,"UpdateViewPose");
        var view=Get<GameObject>(tablet,"view");
        Check((view.transform.lossyScale-Vector3.one).sqrMagnitude<.00001f,"camera and body scale cannot stretch tablet");
        var body=view.transform.Find("Solid casing");
        Check(Mathf.Abs(body.lossyScale.x-body.lossyScale.y)<.0001f,"physical casing remains square");
        var arrow=Get<RectTransform>(tablet,"arrow");
        Check(arrow.anchorMin==arrow.anchorMax && arrow.sizeDelta==new Vector2(120,120),"fixed square arrow layout");
        foreach(string name in new[]{"Night1_MultiplayerTest","Night 1","Night 2","Night 3","Night 4","Night 5"})
        {
            var level=EditorSceneManager.OpenScene("Assets/Scenes/"+name+".unity",OpenSceneMode.Additive);
            var scenePlayers=level.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<PlayerController>(true)).ToArray();
            Check(scenePlayers.Length>0,name+": authored player uses shared locator installer");
            Check(scenePlayers.Any(p=>p.playerCamera!=null),name+": authored player camera available");
            SceneManager.SetActiveScene(level); Call(tablet,"ResolveWaypoint");
            Check(tablet.bunkerArrowWaypoint!=null && tablet.bunkerArrowWaypoint.gameObject.scene==level,name+": resolve target when player belongs to another scene");
            Set(tablet,"readyAt",Time.time-1f);
            Check((bool)Call(tablet,"TryScan")&&Get<bool>(tablet,"hasMapBounds"),name+": locator uses this night's terrain bounds");
            if(name=="Night1_MultiplayerTest")Check(tablet.bunkerArrowWaypoint.name=="Bunker Arrow Waypoint","prefer authored entrance waypoint");
            EditorSceneManager.CloseScene(level,true);
        }
        SceneManager.SetActiveScene(actors);
        var terrainData=new TerrainData { heightmapResolution=33, size=new Vector3(4000,50,2000) };
        var terrain=Terrain.CreateTerrainGameObject(terrainData);
        var mapOrigin=new Vector3(-250,-10,300);
        terrain.transform.position=mapOrigin;
        var waypoint=new GameObject("Bunker Arrow Waypoint");tablet.bunkerArrowWaypoint=waypoint.transform;
        Set(tablet,"readyAt",Time.time-1f);Check((bool)Call(tablet,"TryScan"),"scan starts");
        Check(Mathf.Abs(Get<float>(tablet,"scanEnds")-Time.time-3)<.01f,"scan lasts three seconds");
        Check(!(bool)Call(tablet,"TryScan"),"cooldown blocks repeated scan");
        var coordinates=Get<TextMeshProUGUI>(tablet,"coordinates");
        foreach(var sample in new[]{
            (mapOrigin,"X 0   Y 0"),
            (mapOrigin+new Vector3(1000,999,1500),"X 2500   Y 7500"),
            (mapOrigin+new Vector3(4000,0,2000),"X 10000   Y 10000"),
            (mapOrigin+new Vector3(-100,0,2100),"X 0   Y 10000")})
        {
            actor.transform.position=sample.Item1;
            Call(tablet,"UpdateSignal");
            Check(coordinates.gameObject.activeSelf&&coordinates.text==sample.Item2,"live terrain coordinate "+sample.Item2);
        }
        actor.transform.position=mapOrigin+new Vector3(2000,15,1000);
        foreach(float angle in new[]{0f,90f,180f,270f})
        {
            player.playerCamera.rotation=Quaternion.Euler(0,0,0);
            waypoint.transform.position=actor.transform.position+Quaternion.Euler(0,angle,0)*Vector3.forward*20;
            Call(tablet,"UpdateSignal");
            Check(Mathf.Abs(Mathf.DeltaAngle(arrow.localEulerAngles.z,-angle))<.01f,"bearing "+angle);
        }
        player.playerCamera.rotation=Quaternion.Euler(0,90,0);Call(tablet,"UpdateSignal");
        Check(Mathf.Abs(Mathf.DeltaAngle(arrow.localEulerAngles.z,180))<.01f,"bearing responds to camera turn");
        Set(tablet,"scanEnds",Time.time-1f);Call(tablet,"UpdateSignal");
        Check(!arrow.gameObject.activeSelf && !coordinates.gameObject.activeSelf && Get<TextMeshProUGUI>(tablet,"status").text.StartsWith("RECHARGING"),"scan and coordinates expire into cooldown");
        Set(tablet,"readyAt",Time.time-1f);Call(tablet,"UpdateSignal");
        Check(Get<TextMeshProUGUI>(tablet,"status").text=="LEFT CLICK TO SCAN","scan becomes ready again");
        // Render the actual scaled-prefab camera view for visual verification.
        foreach(var r in actor.GetComponentsInChildren<Renderer>(true))r.enabled=false;
        player.playerCamera.rotation=Quaternion.identity;Call(tablet,"UpdateViewPose");
        Set(tablet,"scanEnds",Time.time+3);waypoint.transform.position=actor.transform.position+Vector3.forward*20;Call(tablet,"UpdateSignal");
        var camera=player.playerCamera.GetComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.12f,.12f,.14f);
        var rt=new RenderTexture(1280,720,24);camera.targetTexture=rt;Canvas.ForceUpdateCanvases();camera.Render();
        var previous=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(1280,720,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();File.WriteAllBytes("Logs/BunkerTabletFixed.png",image.EncodeToPNG());RenderTexture.active=previous;camera.targetTexture=null;
        File.WriteAllText("Logs/BunkerTabletChecks.txt","PASS "+checks+" assertions: square layout, all-night waypoint and terrain lookup, scan/cooldown, live map coordinates and camera-relative bearings.");
    }
}
#endif
