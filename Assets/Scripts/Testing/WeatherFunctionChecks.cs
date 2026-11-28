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
                var state=new WeatherSnapshot{Kind=kind,Start=new Vector3(100,20,200),End=new Vector3(240,40,340),StartsAt=1000,EndsAt=1042,Seed=1901,SampleTaken=true};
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
                        for(int impact=0;impact<7;impact++)
                        {
                            Vector3 a=NightTimeManager.MeteorImpact(state,impact),b=NightTimeManager.MeteorImpact(received,impact);
                            Check(a==b,"Host/client impact positions match");
                            Check(Mathf.Abs(a.x-state.Start.x)<=35&&Mathf.Abs(a.z-state.Start.z)<=35,"Meteor scatter stays in hazard area");
                        }
                    }
                }
            }
            // Prediction must not consume the shared Unity random stream.
            UnityEngine.Random.InitState(42);float expected=UnityEngine.Random.value;
            UnityEngine.Random.InitState(42);
            NightTimeManager.MeteorImpact(new WeatherSnapshot{Seed=77},3);
            Check(UnityEngine.Random.value==expected,"Impact prediction leaves gameplay RNG unchanged");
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
            File.WriteAllText("Logs/WeatherFunctionChecks.txt",count+" assertions passed: probability, event interpolation, all snapshot wire fields, deterministic impact positions, RNG isolation, and exposure protection. Visual/audio presentation and live multiplayer transport require playtesting.");
            Debug.Log("Weather checks passed: "+count);
        }
        finally{UnityEngine.Random.state=randomState;}
    }
}
#endif
