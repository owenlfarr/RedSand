using System;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

// One clock and one replicated decision record for the entire crew. Local
// presentation never rolls encounters or chooses the next story phase.
public partial class NightTimeManager
{
    internal struct Shift : INetworkSerializable, IEquatable<Shift>
    {
        public int seed, flags, phase;
        public Vector3 site, lid;
        public double film;
        public float duration;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref seed); s.SerializeValue(ref flags); s.SerializeValue(ref phase);
            s.SerializeValue(ref site); s.SerializeValue(ref lid);
            s.SerializeValue(ref film); s.SerializeValue(ref duration);
        }
        public bool Equals(Shift b) => seed==b.seed && flags==b.flags && phase==b.phase &&
            site.Equals(b.site) && lid.Equals(b.lid) && film==b.film && duration==b.duration;
    }

    const int Logged=1, LightKit=2, Trench=4, Chosen=8, First=16, Second=32, Extra=64, Tested=128, DawnOutage=256, HuntStarted=512, FieldSearch=1024;
    const int NorthTrack=2048, ReserveSpent=4096;
    internal const int Walk=1, Return=2, Broadcast=3;
    readonly NetworkVariable<Shift> replicatedShift=new NetworkVariable<Shift>();
    Shift localShift;
    internal Shift Record {
        get => IsNetworkSessionActive()?replicatedShift.Value:localShift;
        private set { if(IsNetworkSessionActive()) replicatedShift.Value=value; else localShift=value; }
    }
    static Shift carry;
    static int destination;
    internal bool Story {get;private set;}
    internal int Chapter {get;private set;}
    internal bool InEpilogue => Story && Record.phase>=Walk;
    internal bool Westbound => (Record.seed & 1)!=0;
    internal float ShiftSeconds => totalElapsedTime;
    internal bool Authority => !IsNetworkSessionActive() || IsSpawned && IsServer;
    internal bool HasLight => Flag(LightKit);
    internal bool HasTrench => Flag(Trench);
    internal double StoryTime => IsNetworkSessionActive()?NetworkManager.ServerTime.Time:Time.unscaledTimeAsDouble;
    internal int Variant => (Record.seed >> (Chapter+1)) & 3;
    HorizonWalker northWalker;
    internal bool NorthWatch => Story && Chapter==4 && !NightEnded;
    internal bool TrackSaved => Flag(NorthTrack);
    internal bool TrackReserve => Story && Chapter==5 && TrackSaved && !Flag(ReserveSpent);
    internal int Sector => NorthWatch || Chapter==5 && TrackSaved
        ? (Westbound ? 2 : 4) : (Westbound?6:2)+((Record.seed>>12)&1);
    internal float TrackAge {
        get {
            if (!NorthWatch) return -1;
            if (!northWalker) northWalker=GetComponent<HorizonWalker>();
            return northWalker ? northWalker.TrackAge : -1;
        }
    }
    internal Vector3 TrackCenter => northWalker.TrackCenter;
    internal bool TrackAvailable => NorthWatch && !TrackSaved && TrackAge>=6 &&
        !NightTransition.BlocksGameplay && !WeatherActive(NightWeather.StaticStorm) &&
        PowerSystem.Instance && !PowerSystem.Instance.IsPowerOut && (!solar || !solar.IsFlareActive);
    internal void SaveNorthTrack(int channel)
    {
        if (!TrackAvailable) return;
        if (IsNetworkSessionActive()) { if (IsSpawned) SaveNorthTrackServerRpc(channel); }
        else AcceptNorthTrack(CurrentPlayer,channel);
    }
    [ServerRpc(RequireOwnership=false)]
    void SaveNorthTrackServerRpc(int channel, ServerRpcParams rpc=default)
    {
        if (NetworkManager.ConnectedClients.TryGetValue(rpc.Receive.SenderClientId,out var peer) && peer.PlayerObject)
            AcceptNorthTrack(peer.PlayerObject.GetComponent<PlayerController>(),channel);
    }
    void AcceptNorthTrack(PlayerController crew,int channel)
    {
        if (!Authority || !TrackAvailable || !crew || crew.GetComponent<OxygenSystem>().IsDead() ||
            !securityConsole || !securityConsole.CanSaveTrack(crew.transform,channel)) return;
        Mark(NorthTrack|Logged);
    }
    internal Vector3 SurveyPoint => Record.site + new Vector3(HasTrench?-24:24,0,15);
    internal bool Flag(int flag) => (Record.flags&flag)!=0;
    void Mark(int flag){var s=Record;if ((s.flags & flag)==flag) return;s.flags|=flag;Record=s;}
    StoryPresentation display;
    DrillSystem drill;
    RadarSystem locator;
    RushMonsterEvent rush;
    SolarFlareSystem solar;
    PlayerController actor;
    internal Transform radio;
    float nextDecision, sampleTime, nightTwoHuntAt;
    bool startedStory, awakeRoster;
    ZombieAI[] skin;
    SurveyorMonster surveyor;
    PowerStationWatcher watcher;
    EyeMonster eye;
    SandStalker[] stalkers;
    BlindLungeMonster crawler;
    Yeller[] insects;

    void PrepareStory()
    {
        var scene=gameObject.scene.name;
        Chapter=RadarWearRules.NightNumber(scene);
        Story=!CustomNight.Playing && (scene=="Night1_MultiplayerTest" || scene=="Night "+Chapter && Chapter>=2 && Chapter<=9);
        if (Story) secondsPerHour=60;
    }

    void StartStory()
    {
        if (!IsNetworkSessionActive()) SeedStory();
        drill=FindFirstObjectByType<DrillSystem>();
        locator=FindFirstObjectByType<RadarSystem>();
        rush=FindFirstObjectByType<RushMonsterEvent>();
        solar=FindFirstObjectByType<SolarFlareSystem>();
        radio=GameObject.Find("Radio")?.transform;
        skin=FindObjectsByType<ZombieAI>(FindObjectsSortMode.None).OrderBy(z=>z.transform.position.x).ToArray();
        surveyor=FindFirstObjectByType<SurveyorMonster>();
        watcher=FindFirstObjectByType<PowerStationWatcher>();
        eye=FindFirstObjectByType<EyeMonster>();
        stalkers=FindObjectsByType<SandStalker>(FindObjectsSortMode.None);
        crawler=FindFirstObjectByType<BlindLungeMonster>();
        insects=FindObjectsByType<Yeller>(FindObjectsSortMode.None).OrderBy(y=>y.name,StringComparer.Ordinal).ToArray();
        if (rush) { rush.hideTimeLimit=Chapter<=2?8:Chapter<=4?7:6; rush.flickerDuration=rush.hideTimeLimit; }
        if (Chapter>=3)
        {
            if (eye) eye.roamRadius=Chapter>=8 ? 68 : 85;
            if (surveyor) surveyor.activationDelay=Chapter>=8 ? 55 : Chapter>=6 ? 63 : Chapter==5 ? 75 : 85;
            foreach (var hunter in skin)
                hunter.baseSearchBehaviorAmount=hunter.searchBehaviorAmount=Chapter>=6 ? .22f : .3f;
        }
        if (Chapter==2)
        {
            if (watcher) watcher.reactionSeconds=2;
            if (eye)
            {
                eye.roamRadius=95;
                eye.chaseRange=24;
                eye.chaseSpeed*=.75f;
            }
        }
        display=gameObject.AddComponent<StoryPresentation>();
        display.Bind(this);
        startedStory=true;
    }

    void SeedStory()
    {
        var s=destination==Chapter ? carry : new Shift {seed=Random.Range(1,int.MaxValue)};
        destination=0;
        if (s.site==Vector3.zero)
        {
            var delta=new[]{new Vector3(-167,0,36),new Vector3(124,0,-132),new Vector3(-102,0,-152),new Vector3(141,0,116)};
            s.site=StoryWorld.Ground(StoryWorld.Home+delta[s.seed%4]);
        }
        Record=s;
    }

    void SaveNextShift()
    {
        carry=Record;carry.flags&=LightKit|Trench|(Chapter==4 ? NorthTrack : 0);
        destination=Chapter+1;
        if (!IsNetworkSessionActive() && drill && NightTransition.IsNightScene(nextSceneName))
        {
            var stock=drill.Current;stock.Enabled=false;
            NightTransition.Instance.OfflineStockpileDestination=nextSceneName;
            NightTransition.Instance.OfflineStockpile=stock;
        }
    }

    static void ShowThreat(Component c,bool on)
    {
        if (c && c.gameObject.activeSelf!=on) c.gameObject.SetActive(on);
    }

    bool patrolStarted;
    void StartPatrol(ZombieAI hunter)
    {
        // Approach from the perimeter once. Never warp a pursuing or stunned enemy.
        if (!Authority || patrolStarted || Chapter<3 || !hunter.roamDestinationTarget) return;
        patrolStarted=true;
        Vector3 home=hunter.roamDestinationTarget.position;
        if (Vector3.Distance(home,hunter.transform.position)<150) return;
        var motor=hunter.GetComponent<CharacterController>();
        var crew=FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        for (int i=0;i<12;i++)
        {
            var heading=Quaternion.Euler(0,Record.seed%360+Chapter*53+i*137,0);
            var point=StoryWorld.Ground(home+heading*Vector3.forward*(Chapter>=8 ? 85 : Chapter>=6 ? 95 : 110));
            if (Physics.CheckSphere(point+Vector3.up*2.6f,2.2f,~0,QueryTriggerInteraction.Ignore) ||
                crew.Any(p=>(p.transform.position-point).sqrMagnitude<70*70)) continue;
            motor.enabled=false;
            hunter.transform.position=point+Vector3.up*1.2f;
            motor.enabled=true;
            hunter.ResetToWander();
            break;
        }
    }

    // Do this only after scene NetworkObjects have spawned on every peer.
    // Unused actors retain their identities for cleanup and subsequent loads.
    void Roster(float t)
    {
        bool live=!InEpilogue && !endingTriggered;
        bool extra=live && t>=365 && t<449 && (Chapter!=5 || Flag(First)) &&
            (!rush || !rush.IsEventActive()) && (!solar || !solar.IsFlareActive);
        bool awake=live && (Chapter>=2 || t>=45);
        bool atHome=Chapter==1 || Chapter==4 && t>=175 || Chapter==6 && Flag(Logged)
            || Chapter==7 && (Flag(Logged)||t>=310) || Chapter==8 && t>=330 || Chapter==9 && (t<165 || t>=380 && t<455);
        if (Chapter>=3 && Chapter<=7 && Flag(Logged)) atHome=true;
        ShowThreat(surveyor,awake && atHome && t>=100 && (Chapter!=6 || t>460 || Variant!=2));
        ShowThreat(eye,awake && (Chapter==2 && !Flag(HuntStarted) || Flag(FieldSearch) || Chapter==3 && t>=140 && (Flag(Logged)||t>=195) && t<410 ||
            Chapter==4 && (t<155 && Variant==1 || t>=260 && t<420) || Chapter==6 && extra && Variant==2 ||
            Chapter==8 && t>=205 && t<310 || Chapter==9 && (t<140 || t>=495)));
        ShowThreat(watcher,awake && (Chapter==2 && Flag(Second) && !Flag(Logged) || Chapter==5 && extra && Variant==0));
        ShowThreat(crawler,awake && (Chapter==5 && t<310 || Chapter==7 && extra && Variant==2 && Flag(Logged) ||
            Chapter==8 && t>=465 || Chapter==9 && t>=245 && t<385));
        foreach(var v in stalkers)
            ShowThreat(v,awake && (v.burrow?Chapter==6 && t>=345 && t<475 && Flag(Logged) || Chapter==7 && t<340 && (Flag(Logged)||t>170) || Chapter==8 && t>=360 && t<445 || Chapter==9 && t>=310 && t<425 :
                Chapter==6 && t<310 || Chapter==7 && t>=365 && t<510 || Chapter==9 && t<145));
        int first=Record.seed%8;
        for(int i=0;i<insects.Length;i++)
            ShowThreat(insects[i],live && (Chapter==8 && t>=30 && t<145 || Chapter==9 && t>=120 && t<245) && (i==first||i==(first+3)%8));
        bool hunt=Chapter==1 && t>=120 || Chapter==2 && Flag(HuntStarted) ||
            Chapter==3 || Chapter==4 ||
            Chapter==5 && t>=125 || Chapter>=6;
        for(int i=0;i<skin.Length;i++)
        {
            ShowThreat(skin[i],awake && hunt && i==0);
            if (awake && hunt && i==0) StartPatrol(skin[i]);
        }
        if ((Chapter==8||Chapter==9) && live && t>=180 && !GetComponent<Lamplighter>())
            gameObject.AddComponent<Lamplighter>();
    }

    void TickStory()
    {
        if (!startedStory || IsNetworkSessionActive() && !IsSpawned || Record.seed==0 || NightTransition.BlocksGameplay) return;
        if (InEpilogue) endingTriggered=true;
        if (!awakeRoster || Time.unscaledTime>=nextDecision)
        {
            nextDecision=Time.unscaledTime+.25f;
            awakeRoster=true;
            if (Authority && !endingTriggered && !InEpilogue) Schedule(totalElapsedTime);
            Roster(totalElapsedTime);
        }
        if (InEpilogue && Authority) TickWalk();
    }

    internal bool InvestigatingField => Flag(FieldSearch);
    float nextResponse, searchUntil, indoorReady, quietUntil;
    int responses;
    bool extraPass;

    // Once work is done, react to the crew's route. Check a last known
    // position, never reveal a moving player or teleport the Eye onto them.
    void FollowUp(float t, PowerSystem power)
    {
        if (Flag(FieldSearch) && t>=searchUntil)
        {
            var state=Record; state.flags&=~FieldSearch; Record=state;
        }
        if (rush && rush.IsEventActive())
        {
            indoorReady=t+145;
            quietUntil=t+30;
            return;
        }
        if (Chapter==9 || !Flag(Logged) || t>555 || responses>=(Chapter>=6 ? 3 : 2)) return;
        if (nextResponse==0) nextResponse=t+(Chapter>=6 ? 25 : 35)+Variant*5;
        if (!power || power.IsPowerOut || WeatherReserved || solar && solar.IsFlareActive)
        {
            quietUntil=t+20;
            return;
        }
        if (t<nextResponse || t<quietUntil || t<recoveryUntil ||
            Chapter==4 && t>=155 && t<245) return;
        nextResponse=t+6;
        PlayerController outside=null;
        if (!IsNetworkSessionActive())
        {
            if (!DevPlay.MonstersIgnorePlayer && WeatherExposed(CurrentPlayer)) outside=CurrentPlayer;
        }
        else
        {
            foreach (var peer in NetworkManager.ConnectedClientsList)
            {
                var obj=peer.PlayerObject;
                if (!obj || DevPlay.HiddenFromMonsters(obj)) continue;
                var candidate=obj.GetComponent<PlayerController>();
                if (WeatherExposed(candidate)) { outside=candidate; break; }
            }
        }
        if (outside && eye)
        {
            if (skin.Any(h=>h && h.IsChasingPlayer(outside.transform))) return;
            Mark(FieldSearch);
            searchUntil=t+65;
            eye.InvestigateSurvey(outside.transform.position);
        }
        else
        {
            // Leave space for the chapter's scripted pass and its warning.
            float planned=Chapter switch {3=>315,4=>65,5=>385,8=>270,_=>305};
            if (extraPass || t<indoorReady || GetComponent<PAScreecher>().IsActive || !Flag(Second) && t>planned-145 && t<planned+65 ||
                !rush || !rush.StoryPass()) return;
            extraPass=true;
        }
        responses++;
        nextResponse=t+(Chapter>=6 ? 82 : 105)+Variant*7;
    }

    void Schedule(float t)
    {
        var power=PowerSystem.Instance;
        if (Chapter>=3) TryBonusRush(t);
        switch(Chapter)
        {
            case 1:
                // Seven hours after the 22:00 start. Repair must not rearm this.
                if (!Flag(DawnOutage) && t >= 7 * secondsPerHour && power)
                {
                    Mark(DawnOutage);
                    power.TriggerWeatherOutage();
                }
                if (drill && drill.Current.Enabled) Mark(First);
                if (locator && locator.NeedsMaintenance) Mark(Second);
                if (Flag(First) && Flag(Second)) Mark(Logged);
                break;
            case 2:
                bool rushFirst=Variant%2==0;
                if (!Flag(Second) && t>=(rushFirst?180:60) && power && !rush.IsEventActive())
                {
                    power.TriggerWeatherOutage();
                    nightTwoHuntAt=t+secondsPerHour;
                    Mark(Second);
                }
                if (Flag(Second) && power && !power.IsPowerOut)
                {
                    Mark(Logged);
                    // The hour runs from the actual outage. Don't strand a crew
                    // between the Watcher and a predator while defenses are down.
                    if (t>=nightTwoHuntAt && !rush.IsEventActive()) Mark(HuntStarted);
                }
                if (!Flag(First) && t>=(rushFirst?60:330) && t<(rushFirst?116:470) && (rushFirst||Flag(Logged)) && rush.StoryPass()) Mark(First);
                break;
            case 3:
                if (drill && drill.CurrentRelocation.Stage==DrillRelocationStage.Deployed && drill.Current.Enabled)
                {
                    sampleTime+=.25f;
                    if (sampleTime>=15 && !Flag(Logged))
                    {
                        var s=Record;s.site=drill.CurrentRelocation.Site;Record=s;Mark(Logged);
                    }
                }
                if (t>=315 && t<375 && !Flag(Second) && !WeatherReserved && rush.StoryPass()) Mark(Second);
                break;
            case 4:
                if (t>=65+Variant*6 && t<145 && !Flag(Second) && rush.StoryPass()) Mark(Second);
                break;
            case 5:
                if (t>=120 && !Flag(First) && GetComponent<PAScreecher>().Trigger(9)) Mark(First);
                if (t>=385 && t<425 && !Flag(Second) && !WeatherReserved && rush.StoryPass()) Mark(Second);
                break;
            case 6:
                if (t>=120 && !Flag(First) && !rush.IsEventActive())
                {
                    solar.TriggerSolarFlare();
                    if (solar.IsFlareActive) Mark(First);
                }
                if (Flag(First) && !solar.IsFlareActive) Mark(Logged);
                break;
            case 7:
                if(!Flag(Chosen) && t>=120) Mark(Chosen);
                if(Flag(Chosen) && !Flag(First) && drill && drill.RequireMeteoriteDrilling(StoryWorld.Ground(SurveyPoint),2)) Mark(First);
                if (drill && drill.CurrentRelocation.Stage==DrillRelocationStage.Deployed) Mark(Logged);
                break;
            case 8:
                if (t>=270 && t<320 && t>=indoorReady && !Flag(Second) && !WeatherReserved && rush.StoryPass()) Mark(Second);
                break;
            case 9:
                if (t>=465 && t<490 && !Flag(Second) && !WeatherReserved && !solar.IsFlareActive && rush.StoryPass()) Mark(Second);
                if (t>=540) Mark(Logged);
                break;
        }
        if ((Chapter==6 || Chapter==7) && t>=305 && t<350 && t>=indoorReady && !Flag(Second) &&
            !WeatherReserved && (!solar || !solar.IsFlareActive) && rush.StoryPass()) Mark(Second);
        if (Chapter>=3)
        {
            TickHazards(t,power);
            FollowUp(t,power);
        }
        if(t>=370 && !Flag(Extra))
        {
            Mark(Extra);

            if ((Chapter==3 && Variant==2 || Chapter==8 && Variant==1) && securityConsole)
                SetFailures(1u<<((Sector+3)%8));
        }
    }

    internal bool FreePulse(int channel) => Story && !InEpilogue && (Chapter==5 || Chapter==8 || Chapter==9)
        && channel==Sector && totalElapsedTime>=(Chapter==5?120:180) && (!Flag(Logged)||(!HasLight && !Flag(Tested))||TrackReserve);

    bool StorySpeaker(int channel)
    {
        if(!Story || InEpilogue || !(Chapter==5 || Chapter==8 || Chapter==9))return false;
        if (channel==Sector && (Chapter==5?totalElapsedTime>=120:totalElapsedTime>=180))
        {
            bool free=FreePulse(channel);
            if (TrackReserve && Flag(Tested)) Mark(ReserveSpent);
            if (Flag(Logged)) Mark(Tested);
            Mark(Logged);return free;
        }
        return false;
    }

    internal bool PauseSurveyor => Story && ((locator && locator.UsesRemaining==0) ||
        (solar && solar.IsFlareActive) || InEpilogue ||
        (!IsNetworkSessionActive() || IsServer && NetworkManager.ConnectedClientsList.Count<=1)
          && CurrentPlayer && !CurrentPlayer.GetComponent<OxygenSystem>().IsInsideBunkerZone());
    internal PlayerController CurrentPlayer {
        get {
            if (IsNetworkSessionActive()) return NetworkManager.LocalClient?.PlayerObject?.GetComponent<PlayerController>();
            if (!actor) actor=FindFirstObjectByType<PlayerController>();
            return actor;
        }
    }

    internal string WorkOrder => Chapter==4 ? string.Empty : Flag(Logged)?"SURVEY LOGGED   /   HOLD UNTIL 08:00":Chapter switch {
        2=>Flag(Second)?"RESTORE POWER   /   FREEZE ON STATIC":"CHECK LOCKERS   /   VERIFY SHELTER POWER",
        3=>!Flag(Logged) && drill && drill.RelocationBlocksDrilling?"MOVE DRILL TO IMPACT":"CORE SAMPLE   /   RUN IMPACT DRILL FOR 15s",
        5 or 8 or 9=>"AUDIO TERMINAL   /   [ ] SELECT "+(Sector+1).ToString("00")+"   G PULSE AFTER "+(Chapter==5?"00:00":"01:00"),
        6=>"RESTORE SOLAR ARRAY   /   LIGHT REPELS WHISPER",
        7=>Flag(Chosen)?"DEPLOY DRILL AT SURVEY SITE":"SELECT A SURVEY LINE",
        _=>""};

    internal string Choice => Chapter switch {
        6 when !Flag(Chosen) => "SPARE CELL   /   [J] ROOF LIGHT    [K] SPEAKER",
        7 when !Flag(Chosen) => "SURVEY   /   [J] RIDGE    [K] TRENCH",
        _=>""};
    internal void Choose(bool right)
    {
        if (IsNetworkSessionActive()) SelectLineServerRpc(right);
        else ApplyChoice(CurrentPlayer,right);
    }
    [ServerRpc(RequireOwnership=false)]
    void SelectLineServerRpc(bool right, ServerRpcParams rpc=default)
    {
        if(NetworkManager.ConnectedClients.TryGetValue(rpc.Receive.SenderClientId,out var peer) && peer.PlayerObject)
            ApplyChoice(peer.PlayerObject.GetComponent<PlayerController>(),right);
    }
    void ApplyChoice(PlayerController p,bool right)
    {
        if (!p || !Story || endingTriggered || InEpilogue || p.GetComponent<OxygenSystem>().IsDead() || Choice=="")return;
        Mark(Chosen|(Chapter==6 && !right?LightKit:Chapter==7 && right?Trench:0));
    }
}
