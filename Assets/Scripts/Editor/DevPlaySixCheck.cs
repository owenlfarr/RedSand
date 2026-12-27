using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[InitializeOnLoad]
public static class DevPlaySixCheck
{
    const string Stage = "DevPlaySixCheck.stage";
    static DevPlaySixCheck() { EditorApplication.update += Tick; }
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        SessionState.SetInt(Stage,1);
        SessionState.SetFloat(Stage+"timeout",(float)EditorApplication.timeSinceStartup+150);
        EditorApplication.isPlaying=true;
    }
    static void Tick()
    {
        int stage=SessionState.GetInt(Stage,0);
        if(stage==0)return;
        try
        {
            if(EditorApplication.timeSinceStartup>SessionState.GetFloat(Stage+"timeout",0))throw new TimeoutException();
            if(!EditorApplication.isPlaying)return;
            if(stage==1)
            {
                var menu=GameObject.Find("Dev launch");
                if(!menu)return;
                var buttons=menu.GetComponentsInChildren<Button>(true);
                buttons.Single(b=>b.name=="").onClick.Invoke();
                for(int n=1;n<=9;n++)
                    if (!buttons.Single(b=>b.name=="NIGHT "+n).gameObject.activeInHierarchy)
                        throw new Exception("Missing Dev Play choice "+n);
                var six=buttons.Single(b=>b.name=="NIGHT 6");
                if(!six.gameObject.activeInHierarchy)throw new Exception("Dropdown closed");
                SessionState.SetInt(Stage,2);six.onClick.Invoke();
            }
            else if(SceneManager.GetActiveScene().name=="Night 6" && DevPlay.Active &&
                NightTimeManager.Instance && NightTimeManager.Instance.nextSceneName=="Night 7" &&
                UnityEngine.Object.FindFirstObjectByType<SolarFlareSystem>() && GameObject.Find("Developer tools")==null &&
                UnityEngine.Object.FindFirstObjectByType<PlayerController>())
            {SessionState.SetInt(Stage,0);Debug.Log("PASS nine Dev Play choices and Night 6 player with solar array");EditorApplication.Exit(0);}
        }
        catch(Exception e){SessionState.SetInt(Stage,0);Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
