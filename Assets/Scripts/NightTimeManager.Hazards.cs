using System;
using System.Collections.Generic;

// Only the host (or solo clock) draws from the campaign seed. The existing
// weather and power snapshots replicate results, including the seven-second warning.
public partial class NightTimeManager
{
    internal readonly struct HazardWindow
    {
        public readonly int start, end;
        public readonly NightWeather weather;
        public readonly bool flare;
        public HazardWindow(int start, int end, NightWeather weather, bool flare=false)
        { this.start=start; this.end=end; this.weather=weather; this.flare=flare; }
    }

    internal static List<HazardWindow> PlanHazards(int chapter, int seed, float flareChance=0)
    {
        var plan=new List<HazardWindow>(5);
        if (chapter<3) return plan;
        var rng=new Random(seed ^ (chapter*7919));
        var pool=new List<NightWeather> { NightWeather.StaticStorm, NightWeather.Crosswind };
        if (chapter>=4) pool.Add(NightWeather.DustFront);
        if (chapter>=5) pool.Add(NightWeather.MeteorShower);
        if (chapter>=6) pool.Add(NightWeather.Tornado);
        void Storm(int from, int until)
        {
            int i=rng.Next(pool.Count);
            plan.Add(new HazardWindow(rng.Next(from,until-15),until,pool[i]));
            pool.RemoveAt(i);
        }
        void Outage(int chance, int from, int until)
        {
            // Roll the scene's flare odds independently. One repair per window.
            bool flare=chapter!=6 && (chance<100 || chapter==5 && from>200 || chapter==7 || chapter==8) && rng.NextDouble()<flareChance;
            if (flare || rng.Next(100)<chance)
                plan.Add(new HazardWindow(rng.Next(from,until-12),until,NightWeather.None,flare));
        }
        // Keep the crossing clear on 4, PA clear on 5, and leave space
        // for the solar repair on 6 and the bunker passes on 8 and 9.
        switch (chapter)
        {
            case 3: Storm(180,295); Outage(40,390,475); if (rng.Next(100)<25) Storm(500,545); break;
            case 4: Storm(255,335); Outage(55,395,465); if (rng.Next(100)<35) Storm(500,545); break;
            case 5: Outage(100,48,84); Storm(145,205); Outage(100,255,322); if (rng.Next(100)<80) Storm(455,535); break;
            case 6: Storm(210,275); Outage(100,365,408); Storm(455,520); break;
            case 7: Storm(60,100); Outage(100,205,270); Storm(375,470); break;
            case 8: Storm(52,95); Outage(100,165,205); Storm(335,372); Storm(475,530); break;
            case 9: Storm(50,90); Outage(100,150,193); Storm(255,305);
                    Outage(65,375,410); Storm(505,535); break;
        }
        return plan;
    }

    internal bool CanPlayRandomPA
    {
        get
        {
            float t=ShiftSeconds;
            if (!Story || !Authority || InEpilogue || t<50 || t>555 || WeatherReserved ||
                t<quietUntil || t<recoveryUntil || rush && rush.IsEventActive() ||
                solar && solar.IsFlareActive || !PowerSystem.Instance || PowerSystem.Instance.IsPowerOut ||
                hazards==null || nextHazard<hazards.Count && hazards[nextHazard].start<=t+12 ||
                MeteorStrike.IsFlyingIn(gameObject.scene)) return false;
            // Keep PA noise out of locker cues, Walker observations and the
            // scripted midnight screech. Skipping a roll never queues a burst.
            return Chapter switch
            {
                3 => t<300 || t>380,
                4 => t>245,
                5 => Flag(First) && (t<370 || t>430),
                6 => t>150 && (t<290 || t>350),
                7 => t<115 || t>170 && (t<290 || t>350),
                8 => t<95 || t>150 && (t<255 || t>320),
                9 => t<160 || t>250 && (t<450 || t>490),
                _ => false
            };
        }
    }

    // One optional pass in addition to the chapter encounter. The host rolls
    // once per shift. Waiting outside or losing power can avoid it entirely.
    int bonusRushAt=-1;
    void TryBonusRush(float t)
    {
        if (extraPass || !rush || t<quietUntil || t<recoveryUntil || t<indoorReady ||
            WeatherReserved || solar && solar.IsFlareActive) return;
        if (bonusRushAt<0)
        {
            var rng=new Random(Record.seed ^ (Chapter*104729));
            int earliest=Chapter switch { 6=>48, 7=>130, 8=>110, 9=>210, _=>473 };
            int chance=Chapter switch { 3=>25,4=>35,5=>55,_=>85 };
            bonusRushAt=rng.Next(100)<chance ? earliest+rng.Next(Chapter>=6?16:42) : int.MaxValue;
        }
        if (t>=bonusRushAt && t<bonusRushAt+20f && !GetComponent<PAScreecher>().IsActive &&
            rush.StoryPass()) extraPass=true;
    }

    List<HazardWindow> hazards;
    int nextHazard;
    float recoveryUntil, nextBlackout;
    void TickHazards(float t, PowerSystem power)
    {
        hazards ??= PlanHazards(Chapter,Record.seed,solar ? solar.flareChance : 0);
        if (nextHazard>=hazards.Count) return;
        if (!power || power.IsPowerOut || solar && solar.IsFlareActive || rush && rush.IsEventActive())
        {
            recoveryUntil=t+22;
            if (power && power.IsPowerOut) nextBlackout=t+105;
            return;
        }
        while (nextHazard<hazards.Count && t>=hazards[nextHazard].end) nextHazard++;
        if (nextHazard>=hazards.Count || t<recoveryUntil || WeatherReserved) return;
        var window=hazards[nextHazard];
        if (t<window.start || MeteorStrike.IsFlyingIn(gameObject.scene)) return;
        if (window.weather==NightWeather.None)
        {
            if (t<nextBlackout || drill && drill.CurrentRelocation.Stage==DrillRelocationStage.Carried) return;
            if (window.flare && solar) solar.TriggerSolarFlare();
            else power.TriggerWeatherOutage();
        }
        else
        {
            // A dust front also trips the station. Respect the same repair cooldown.
            bool protect=t<nextBlackout || drill && drill.CurrentRelocation.Stage==DrillRelocationStage.Carried;
            RollHourlyWeather(protect && window.weather==NightWeather.DustFront ? NightWeather.Crosswind : window.weather);
        }
        nextHazard++;
    }
}
