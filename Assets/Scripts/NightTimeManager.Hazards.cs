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
        public HazardWindow(int start, int end, NightWeather weather)
        { this.start=start; this.end=end; this.weather=weather; }
    }

    internal static List<HazardWindow> PlanHazards(int chapter, int seed)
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
            if (rng.Next(100)<chance)
                plan.Add(new HazardWindow(rng.Next(from,until-12),until,NightWeather.None));
        }
        // Keep the crossing clear on 4, PA clear on 5, and leave space
        // for the solar repair on 6 and the bunker passes on 8 and 9.
        switch (chapter)
        {
            case 3: Storm(220,295); Outage(40,390,475); break;
            case 4: Storm(255,315); Outage(55,395,465); break;
            case 5: Storm(170,220); Outage(60,290,335); Storm(455,515); break;
            case 6: Storm(210,275); Outage(70,345,395); Storm(455,520); break;
            case 7: Storm(60,100); Outage(75,240,295); Storm(375,470); break;
            case 8: Storm(52,95); Outage(85,165,205); Storm(335,372); Storm(475,530); break;
            case 9: Storm(50,90); Outage(100,150,193); Storm(255,305);
                    Outage(65,375,410); Storm(505,535); break;
        }
        return plan;
    }

    List<HazardWindow> hazards;
    int nextHazard;
    float recoveryUntil, nextBlackout;
    void TickHazards(float t, PowerSystem power)
    {
        hazards ??= PlanHazards(Chapter,Record.seed);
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
            power.TriggerWeatherOutage();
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
