using System;
using System.IO;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using UnityEngine;

// Explicit opt-in integration component. It does not replace the frozen menu opponent.
[DefaultExecutionOrder(150)]
public sealed class ArenaAdaptiveOpponent : MonoBehaviour
{
    private ArenaAdaptiveConnection connection;
    private ArenaSelfPlayAgent agent;
    private ArenaRound round;
    private MeleeFighter bot, human;
    private string matchId, trace;
    private int tick;
    private bool active;
    private float damage, dodge, facing, approach;
    public string Error { get; private set; }
    public ArenaAdaptiveConnection.Reply LastResult { get; private set; }
    public bool Reflected { get; private set; }
    public event Action<ArenaRound.Outcome,ArenaAdaptiveConnection.Reply> Completed;
    public int DecisionCount => tick;
    public int PolicyVersion => connection?.Version ?? 0;

    [Serializable] private sealed class Trace {
        public string kind, matchId, outcome;
        public int tick, version, discrete;
        public bool reflected;
        public float[] observation, continuous, applied;
        public ArenaAdaptiveConnection.Rewards rewards;
    }
    public void Initialize(ArenaRound round, MeleeFighter human, MeleeFighter bot, Bounds bounds, string tracePath, int port=5017, int initialVersion=0)
    {
        if (active || agent != null) throw new InvalidOperationException("Adaptive opponent already initialized.");
        if (Academy.IsInitialized && Academy.Instance.IsCommunicatorOn) throw new InvalidOperationException("Disconnect the self-play trainer first.");
        this.round=round;this.human=human;this.bot=bot;trace=tracePath;
        Directory.CreateDirectory(Path.GetDirectoryName(tracePath));
        if (File.Exists(tracePath)) throw new IOException("Use a new trace file.");
        connection=new ArenaAdaptiveConnection(port,initialVersion);
        var scripted=bot.GetComponent<TrainingTarget>();if(scripted!=null) scripted.enabled=false;
        CommunicatorFactory.Enabled=false;
        agent=ArenaSelfPlayAgent.Attach(bot,human,bounds,0,turnRateAim:true,observationSchema:ArenaSelfPlayAgent.AttackCueObservations,externalPolicy:Decide);
        agent.ConfigureDamageRewards(.003f,0f);agent.ConfigureGuidanceRewards(.02f,.001f);agent.ConfigureEngagement(.01f,true);
        round.RoundReset+=Begin;round.RoundEnded+=Finish;
        Begin();
    }
    private void Write(Trace row) => File.AppendAllText(trace,JsonUtility.ToJson(row)+"\n");
    private void Begin()
    {
        if (Error!=null) return;
        try {
            if(active) connection.Abort("Restarted");
            matchId=Guid.NewGuid().ToString("N");tick=0;
            Reflected=bot.GetComponent<Rigidbody2D>().position.x>human.GetComponent<Rigidbody2D>().position.x;
            agent.SetEvaluationReflection(Reflected);agent.enabled=true;agent.ClearEpisode();
            damage=dodge=facing=approach=0f;
            connection.Begin(matchId,Reflected);active=true;
            agent.GetComponent<DecisionRequester>().enabled=true;
            Write(new Trace { kind="begin",matchId=matchId,reflected=Reflected,version=connection.Version });
        } catch(Exception e) { Fail(e); }
    }
    private ArenaAdaptiveConnection.Rewards Delta(float terminal=0f)
    {
        var value=new ArenaAdaptiveConnection.Rewards {damage=agent.DamageReward-damage,dodge=agent.DodgeReward-dodge,facing=agent.FacingReward-facing,approach=agent.ApproachReward-approach,terminal=terminal};
        damage=agent.DamageReward;dodge=agent.DodgeReward;facing=agent.FacingReward;approach=agent.ApproachReward;
        return value;
    }
    private void Decide(float[] observation,ActionBuffers actions)
    {
        if(!active || Error!=null) return;
        try {
            if(observation==null || observation.Length!=39) throw new IOException("Expected exact 39 decision-time inputs.");
            var applied=tick==0 ? new float[3] : new[]{agent.AppliedMovement.x,agent.AppliedMovement.y,agent.LastAimInput.x};
            var rewards=Delta();
            var reply=connection.Decide(observation,rewards,applied);
            var continuous=actions.ContinuousActions;var discrete=actions.DiscreteActions;
            for(int i=0;i<3;i++) continuous[i]=reply.continuous[i];discrete[0]=reply.discrete;
            Write(new Trace {kind="decision",matchId=matchId,tick=tick++,version=reply.version,reflected=Reflected,observation=observation,continuous=reply.continuous,discrete=reply.discrete,rewards=rewards,applied=applied});
        } catch(Exception e) { Fail(e); }
    }
    private void FixedUpdate()
    {
        if(!active || Error!=null || tick==0) return;
        agent.AwardFacing(Time.fixedDeltaTime);agent.AwardApproach();
    }
    private void Finish(ArenaRound.Outcome outcome)
    {
        if(!active || Error!=null) return;
        try {
            agent.GetComponent<DecisionRequester>().enabled=false;
            // Disable the agent only after final reward delivery: OnDisable clears ML-Agents episode state.
            if(tick==0) { connection.Abort("No decisions recorded");active=false;agent.enabled=false;return; }
            string result=outcome==ArenaRound.Outcome.PlayerWin ? "AILoss" : outcome==ArenaRound.Outcome.OpponentWin ? "AIWin" : outcome==ArenaRound.Outcome.DoubleKnockout ? "DoubleKnockout" : null;
            if(result==null) { connection.Abort("Non-knockout ending");active=false;agent.enabled=false;return; }
            var rewards=Delta(result=="AILoss" ? -1f : 1f);
            Write(new Trace {kind="finish",matchId=matchId,tick=tick,outcome=result,rewards=rewards,version=connection.Version});
            LastResult=connection.Finish(result,rewards);active=false;agent.enabled=false;
            Completed?.Invoke(outcome,LastResult);
        } catch(Exception e) { Fail(e); }
    }
    private void Fail(Exception error)
    {
        Error=error.Message;
        try { if(active) connection?.Abort("Connection or recording error"); } catch { }
        active=false;
        if(agent!=null) { agent.GetComponent<DecisionRequester>().enabled=false;agent.enabled=false; }
        bot?.EndRound();human?.EndRound();
        Debug.LogError("Adaptive round stopped: "+Error);
    }
    public void Shutdown()
    {
        if(agent!=null) {agent.GetComponent<DecisionRequester>().enabled=false;agent.enabled=false;}
        try {if(active) connection?.Abort("Session ended");} finally {active=false;connection?.Dispose();connection=null;}
    }
    private void OnDestroy()
    {
        if(round!=null) {round.RoundReset-=Begin;round.RoundEnded-=Finish;}
        try {if(active) connection?.Abort("Left arena");} catch { }
        connection?.Dispose();
    }
}
