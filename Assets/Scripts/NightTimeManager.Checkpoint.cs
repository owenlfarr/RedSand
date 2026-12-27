using UnityEngine;
using Unity.Netcode;

public partial class NightTimeManager
{
    bool leaving;
    internal void DevCheckpoint()
    {
        if (DevPlay.WorldToolsAllowed && Chapter==9 && Authority && !InEpilogue) BeginWalk();
    }
    void BeginWalk()
    {
        if (!Authority || InEpilogue) return;
        if (!CanOfferCoinVote())
        {
            if (!IsNetworkSessionActive() || NetworkManager.GetComponent<ReviveSession>()?.Current.Active!=true) return;
        }
        CurrentHour=8; CurrentMinute=0; NightProgress=1; totalElapsedTime=600;
        endingTriggered=true;
        if (IsNetworkSessionActive())
        {
            PushLocalStateToNetwork();
            ReviveSession.Get(NetworkManager).GatherCrew();
        }
        if (PowerSystem.Instance && PowerSystem.Instance.IsPowerOut) PowerSystem.Instance.RestorePower();
        if(solar && solar.IsFlareActive) solar.CompleteRepair();
        SetWeather(default);
        var s=Record;
        s.phase=Walk;
        s.lid=StoryWorld.FindLid();
        Record=s;
        Roster(600);
    }

    void TickWalk()
    {
        var state=Record;
        if(state.phase==Broadcast && StoryTime>=state.film+state.duration+5 && !leaving)
        {
            leaving=true;
            StartCoroutine(CompleteCampaign(false));
        }
    }

    // 1 = enter, 2 = leave, 3 = discover, 4 = start receiver.
    internal void WalkAction(byte action)
    {
        if (!InEpilogue) return;
        if(IsNetworkSessionActive()) WalkServerRpc(action);
        else Act(CurrentPlayer,action,0);
    }

    [ServerRpc(RequireOwnership=false)]
    void WalkServerRpc(byte action,ServerRpcParams rpc=default)
    {
        ulong id=rpc.Receive.SenderClientId;
        if(NetworkManager.ConnectedClients.TryGetValue(id,out var peer) && peer.PlayerObject)
            Act(peer.PlayerObject.GetComponent<PlayerController>(),action,id);
    }

    void Act(PlayerController player,byte action,ulong id)
    {
        if(!Authority || !InEpilogue || !player || player.GetComponent<OxygenSystem>().IsDead())return;
        var s=Record;
        if (s.phase>=Broadcast) return;
        Vector3 p=player.transform.position;
        if(action==1 || action==2)
        {
            bool enter=action==1;
            if(Vector3.Distance(p,enter?s.lid:StoryWorld.Exit)>9) return;
            Vector3 point=enter ? StoryWorld.Entry + Vector3.left*(id%4)*1.5f : StoryWorld.Ground(s.lid+Vector3.back*6)+Vector3.up*1.6f;
            if(IsNetworkSessionActive()) CrossHatchClientRpc(point,new ClientRpcParams {
                Send=new ClientRpcSendParams {TargetClientIds=new[]{id}}});
            else display.Cross(point);
        }
        else if(action==3 && s.phase==Walk && StoryWorld.AtCorner(p,2))
        {
            s.phase=Return;
            Record=s;
        }
        else if(action==4 && s.phase==Return && radio && Vector3.Distance(p,radio.position)<7)
        {
            var audio=Resources.Load<AudioClip>("FinalBroadcast");
            s.duration=audio?audio.length:65;
            s.film=StoryTime+1.25;
            s.phase=Broadcast;
            Record=s;
        }
    }
    [ClientRpc]
    void CrossHatchClientRpc(Vector3 position,ClientRpcParams rpc=default) => display.Cross(position);
}
