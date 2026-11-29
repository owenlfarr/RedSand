#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

// Runs against the actual weather rules and wire format, without changing saved scenes.
public static class WeatherFunctionChecks
{
    public static void Run()
    {
        int count=0;
        void Check(bool ok,string message){if(!ok)throw new Exception(message);count++;}
        var randomState=UnityEngine.Random.state;
        try
        {
            float previous=0;
            for(int night=1;night<=20;night++)
            {
                float chance=NightTimeManager.HourlyWeatherChance(night);
                Check(chance>=previous&&chance<=.4f,"Weather probability must increase and stay capped");previous=chance;
            }
            foreach(NightWeather kind in Enum.GetValues(typeof(NightWeather)))
            {
                var state=new WeatherSnapshot{Kind=kind,Start=new Vector3(100,20,200),End=new Vector3(240,40,340),StormFocus=new Vector3(150,25,270),StartsAt=1000,EndsAt=1042,Seed=1901,SampleTaken=true};
                Check(state.Center(990)==state.Start,"Warning retains start position");
                Check(state.Center(1000)==state.Start,"Start boundary");
                Check(Vector3.Distance(state.Center(1021),(state.Start+state.End)*.5f)<.001f,"Midpoint interpolation");
                Check(state.Center(1042)==state.End&&state.Center(1100)==state.End,"End position clamped");
                using(var writer=new FastBufferWriter(256,Allocator.Temp))
                {
                    writer.WriteNetworkSerializable(state);
                    using(var reader=new FastBufferReader(writer,Allocator.Temp))
                    {
                        reader.ReadNetworkSerializable(out WeatherSnapshot received);
                        Check(received.Equals(state),"Every weather snapshot field survives network serialization");
                    }
                }
            }
            // Main now resolves terrain contact on the host and replicates each impact.
            for(int index=0;index<7;index++)
            {
                var impact=new ShowerImpact{Point=new Vector3(100+index*11,20-index,200-index*7),LandsAt=1010+index*3.2,Seed=1901+index};
                using(var writer=new FastBufferWriter(128,Allocator.Temp))
                {
                    writer.WriteNetworkSerializable(impact);
                    using(var reader=new FastBufferReader(writer,Allocator.Temp))
                    {
                        reader.ReadNetworkSerializable(out ShowerImpact received);
                        Check(received.Point==impact.Point,"Host-resolved impact position survives replication");
                        Check(received.LandsAt==impact.LandsAt,"Impact time survives replication");
                        Check(received.Seed==impact.Seed&&received.Equals(impact),"Debris seed and complete impact survive replication");
                    }
                }
            }
            var root=new GameObject("Weather test player");root.SetActive(false);
            try
            {
                root.transform.position=new Vector3(-10000,2000,-10000);
                var player=root.AddComponent<PlayerController>();
                Check(!NightTimeManager.WeatherExposed(player),"Missing oxygen cannot be exposed");
                var oxygen=root.AddComponent<OxygenSystem>();
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                Check(NightTimeManager.WeatherExposed(player),"Living outside player exposed");
                typeof(OxygenSystem).GetField("isInBunker",flags).SetValue(oxygen,true);
                Check(!NightTimeManager.WeatherExposed(player),"Bunker shields player");
                typeof(OxygenSystem).GetField("isInBunker",flags).SetValue(oxygen,false);
                typeof(OxygenSystem).GetField("isDead",flags).SetValue(oxygen,true);
                Check(!NightTimeManager.WeatherExposed(player),"Dead players excluded");
                Check(!NightTimeManager.WeatherExposed(null),"Disconnected player excluded");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/WeatherFunctionChecks.txt",count+" assertions passed: probability, event interpolation, all snapshot wire fields, replicated impact positions/timing/seeds, and exposure protection. Visual/audio presentation and live multiplayer transport require playtesting.");
            Debug.Log("Weather checks passed: "+count);
        }
        finally{UnityEngine.Random.state=randomState;}
    }
}
#endif
