using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class CoinAndMeteorChecks
{
    public static void Run()
    {
        int checks=0;
        void Check(bool value,string label){if(!value)throw new Exception(label);checks++;}
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        var type=typeof(NightTimeManager).Assembly.GetType("CoinStage");
        var plasma=typeof(NightTimeManager).GetMethod("PlasmaAfterCoin",flags);
        int Apply(int n,string stage)=>(int)plasma.Invoke(null,new[]{(object)n,Enum.Parse(type,stage)});
        foreach(int n in new[]{0,1,3,100,int.MaxValue/2,int.MaxValue})
        {
            Check(Apply(n,"Astronaut")==Math.Min(int.MaxValue,n*2L),"Double plasma without overflow");
            Check(Apply(n,"Planet")==n/2,"Halve odd plasma safely");
            foreach(string stage in new[]{"Skipped","Skull","Dawn","Inactive","Voting"})
                Check(Apply(n,stage)==n,"Non-resource outcome preserves plasma");
        }
        var roll=typeof(NightTimeManager).GetMethod("RollCoinOutcome",flags);
        var saved=UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(872);
            int astronaut=0,planet=0;
            for(int i=0;i<10000;i++)
            {
                string result=roll.Invoke(null,new object[]{i%100}).ToString();
                Check((result=="Skull")== (i%100==0),"Skull only on one of 100 input rolls");
                if(result=="Astronaut")astronaut++;else if(result=="Planet")planet++;
            }
            Check(astronaut>4500&&planet>4500,"Both normal outcomes reachable and balanced");
        }
        finally{UnityEngine.Random.state=saved;}
        var look=new MeteorLookAssist();look.Begin();float yaw=0,pitch=0;
        Check(!look.TryGuide(Vector2.zero,false,Vector3.right,ref yaw,ref pitch,80,.016f),"Indoor camera unchanged");
        Check(look.TryGuide(Vector2.zero,true,new Vector3(1,1,1),ref yaw,ref pitch,80,.016f),"Outdoor camera tracks");
        Check(yaw>0&&pitch<0&&pitch>=-80,"Correct bounded camera direction");
        Check(!look.TryGuide(Vector2.right,true,Vector3.forward,ref yaw,ref pitch,80,.016f)&&look.Cancelled,"Mouse immediately cancels");
        Check(!look.TryGuide(Vector2.zero,true,Vector3.forward,ref yaw,ref pitch,80,.016f),"Cancellation persists");
        look.Begin();Check(look.TryGuide(Vector2.zero,true,Vector3.right,ref yaw,ref pitch,80,.016f),"New flight resets tracking");
        Check(!look.TryGuide(Vector2.zero,false,Vector3.right,ref yaw,ref pitch,80,.016f)&&look.Cancelled,"Entering bunker cancels tracking");
        Directory.CreateDirectory("Logs");File.WriteAllText("Logs/CoinAndMeteorChecks.txt",checks+" assertions passed. Coin arithmetic/outcomes and local meteor look cancellation. Live multiplayer UI not exercised.");
        Debug.Log("Coin and meteor checks passed: "+checks);
    }
}
