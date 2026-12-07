using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using UnityEngine;
using Unity.InferenceEngine;

public sealed class ArenaSelfPlayAgent : Agent
{
    public const int ObservationCount = 35;
    public const string LegacyObservations = "combat-v1", AttackCueObservations = "attack-cues-v2";
    public static bool ValidObservationSchema(string schema) => string.IsNullOrEmpty(schema) || schema == LegacyObservations || schema == AttackCueObservations;
    public static int CountForSchema(string schema) {
        if (!ValidObservationSchema(schema)) throw new System.ArgumentException("Unknown observation schema.");
        return schema == AttackCueObservations ? 39 : ObservationCount;
    }
    private bool attackCues;
    private bool reflectWorldX;
    // Evaluation-only, fixed for the entire match. Existing training/inference defaults stay off.
    public void SetEvaluationReflection(bool reflect) {
        if(reflect && (!turnRateAim || opponentRelative)) throw new System.InvalidOperationException("Reflection requires world observations and turn-rate controls.");
        reflectWorldX=reflect;
    }
    public const string Behavior = "ArenaDuel";
    private MeleeFighter fighter, opponent;
    private Rigidbody2D body, otherBody;
    private Bounds arena;
    private Vector2 movement;
    private bool turnRateAim, facingOnlyNear, opponentRelative;
    private float approachRate, bestApproachDistance, approachTargetFraction=1f;
    public float ApproachReward { get; private set; }
    public void ConfigureEngagement(float approach, bool nearFacing, float targetFraction=1f) { approachRate=approach; facingOnlyNear=nearFacing; approachTargetFraction=targetFraction; }
    public void AwardApproach() {
        if(body==null || otherBody==null || fighter==null || opponent==null || !fighter.IsAlive || !opponent.IsAlive) return;
        Vector2 offset=otherBody.position-body.position;
        float remaining=Mathf.Max(0f,offset.magnitude-fighter.MaxAttackReach*approachTargetFraction);
        float improvement=Mathf.Max(0f,bestApproachDistance-remaining);
        bestApproachDistance=Mathf.Min(bestApproachDistance,remaining);
        if(approachRate<=0f || Vector2.Dot(movement,offset)<=0f) return;
        float value=Mathf.Min(Mathf.Max(0f,.05f-ApproachReward),improvement*approachRate);
        if(value>0f) { AddReward(value); ApproachReward+=value; ArenaPipelineTrace.Reward(this,pipelineTeam,"approach",0,value); }
    }
    private float dealtReward, takenReward, avoidedReward, facingRate;
    public float DodgeReward { get; private set; }
    public float FacingReward { get; private set; }
    private float missedSwingReward;
    private bool rangeOnlyMissPenalty;
    public float MissReward { get; private set; }
    public int MissedSwings { get; private set; }
    public void ConfigureMissReward(float reward, bool rangeOnly = false) {
        missedSwingReward=reward;
        rangeOnlyMissPenalty=rangeOnly;
        fighter.AttackObserved-=CountMiss;
        fighter.AttackObserved+=CountMiss;
    }
    private void CountMiss(MeleeFighter.AttackSample sample) {
        if(sample.stage!="resolve" || sample.reason!="miss" || (sample.inRange && sample.inCone)) return;
        MissedSwings++;
        if(rangeOnlyMissPenalty && (!sample.inCone || sample.inRange)) return;
        if(missedSwingReward!=0f) {
            AddReward(missedSwingReward); MissReward+=missedSwingReward;
            ArenaPipelineTrace.Reward(this,pipelineTeam,"miss",1,missedSwingReward);
        }
    }
    public float ShapingReward => DamageReward + DodgeReward + FacingReward + MissReward + ApproachReward;
    public int AttacksDodged { get; private set; }
    public void ConfigureGuidanceRewards(float dodge, float facing) { avoidedReward = dodge; facingRate = facing; }
    public void AwardFacing(float seconds)
    {
        if (facingRate <= 0f || fighter == null || opponent == null || body == null || otherBody == null || !fighter.IsAlive || !opponent.IsAlive) return;
        Vector2 offset = otherBody.position - body.position;
        if (offset.sqrMagnitude < .000001f || (facingOnlyNear && offset.magnitude > fighter.MaxAttackReach+.5f)) return;
        float value = ArenaFacingReward.Increment(Vector2.Dot(fighter.FacingDirection.normalized, offset.normalized), seconds, facingRate, FacingReward);
        if (value > 0f) { AddReward(value); FacingReward += value; ArenaPipelineTrace.Reward(this,pipelineTeam,"facing",0,value); }
    }
    private int pipelineTeam;
    private bool terminalTrace;
    private System.Action<ActionBuffers> scriptedCheck;
    private System.Action<float[], ActionBuffers> externalPolicy;
    public float[] LastDecisionObservation { get; private set; }
    public Vector2 AppliedMovement => movement;
    public float DamageReward { get; private set; }
    public void ConfigureDamageRewards(float dealt, float taken) { dealtReward = dealt; takenReward = taken; }
    public int Hits { get; private set; }
    public Vector2 LastAimInput { get; private set; }
    public int LastCombatAction { get; private set; }

    public static ArenaSelfPlayAgent Attach(MeleeFighter fighter, MeleeFighter opponent, Bounds arena, int team, ModelAsset model = null, bool deterministic = true, System.Action<ActionBuffers> scriptedCheck = null, int decisionPeriod = 1, bool turnRateAim = false, string observationFrame = ArenaObservationFrame.World, string observationSchema = LegacyObservations, System.Action<float[], ActionBuffers> externalPolicy = null)
    {
        if (externalPolicy != null && (model != null || scriptedCheck != null)) throw new System.ArgumentException("Use exactly one action provider.");
        if(!ArenaObservationFrame.IsValid(observationFrame)) throw new System.ArgumentException("Unknown observation frame.");
        if(observationFrame==ArenaObservationFrame.Opponent && !turnRateAim) throw new System.ArgumentException("Opponent frame requires turn-rate aiming.");
        if(decisionPeriod != 1 && decisionPeriod != 5) throw new System.ArgumentException("Supported decision periods are 1 and 5 fixed ticks.");
        // Configure before Agent.OnEnable initializes the policy.
        var owner = new GameObject("Self-play policy " + team);
        owner.SetActive(false);
        owner.transform.SetParent(fighter.transform, false);
        var behavior = owner.AddComponent<BehaviorParameters>();
        behavior.BehaviorName = Behavior;
        behavior.TeamId = team;
        behavior.BehaviorType = scriptedCheck != null || externalPolicy != null ? BehaviorType.HeuristicOnly : model != null ? BehaviorType.InferenceOnly : BehaviorType.Default;
        if (model != null)
        {
            behavior.Model = model;
            behavior.InferenceDevice = InferenceDevice.Burst;
            behavior.DeterministicInference = deterministic;
        }
        behavior.BrainParameters.VectorObservationSize = CountForSchema(observationSchema);
        behavior.BrainParameters.NumStackedVectorObservations = 1;
        behavior.BrainParameters.ActionSpec = new ActionSpec(turnRateAim ? 3 : 4, new[] { 5 });
        var agent = owner.AddComponent<ArenaSelfPlayAgent>();
        agent.fighter = fighter; agent.opponent = opponent; agent.arena = arena;
        agent.turnRateAim=turnRateAim; agent.attackCues=observationSchema==AttackCueObservations;
        agent.opponentRelative=observationFrame==ArenaObservationFrame.Opponent;
        agent.scriptedCheck = scriptedCheck; agent.pipelineTeam = team;
        agent.externalPolicy = externalPolicy;
        agent.body = fighter.GetComponent<Rigidbody2D>();
        agent.otherBody = opponent.GetComponent<Rigidbody2D>();
        fighter.RecordedAction += agent.CountHit;
        owner.SetActive(true);
        // Request after Academy resets, immediately before observations are sent.
        // A separate FixedUpdate can have its request cleared by a self-play reset.
        var requester = owner.AddComponent<DecisionRequester>();
        requester.DecisionPeriod = decisionPeriod;
        requester.TakeActionsBetweenDecisions = true;
        return agent;
    }

    private void CountHit(string action, int amount)
    {
        if (action == "attack_dodged") {
            AttacksDodged++;
            if (avoidedReward != 0f) { AddReward(avoidedReward); DodgeReward += avoidedReward; ArenaPipelineTrace.Reward(this,pipelineTeam,action,0,avoidedReward); }
        }
        if (action == "hit") Hits++;
        float reward = action == "hit" ? amount * dealtReward : action == "damage" ? amount * takenReward : 0f;
        if (reward != 0f) { AddReward(reward); DamageReward += reward; ArenaPipelineTrace.Reward(this,pipelineTeam,action,amount,reward); }
    }
    public void EndArenaEpisode()
    {
        terminalTrace=true;
        try { EndEpisode(); } finally { terminalTrace=false; }
    }
    public void ClearEpisode() { movement = Vector2.zero; Hits = AttacksDodged = 0; DamageReward = DodgeReward = FacingReward = MissReward = 0f; MissedSwings = 0; ApproachReward=0f; bestApproachDistance=body!=null && otherBody!=null && fighter!=null ? Mathf.Max(0f,Vector2.Distance(body.position,otherBody.position)-fighter.MaxAttackReach*approachTargetFraction):0f; }
    public override void OnEpisodeBegin() => ClearEpisode();

    // Both the Unity policy sensor and external actor receive the identical ordered values.
    private sealed class ObservationSink
    {
        private readonly VectorSensor target;
        private readonly System.Collections.Generic.List<float> captured;
        public ObservationSink(VectorSensor target, bool capture) { this.target = target; if(capture) captured = new System.Collections.Generic.List<float>(39); }
        public void AddObservation(float value) { target.AddObservation(value); captured?.Add(value); }
        public void AddObservation(bool value) => AddObservation(value ? 1f : 0f);
        public void AddObservation(Vector2 value) { AddObservation(value.x); AddObservation(value.y); }
        public float[] Values => captured?.ToArray();
    }
    public override void CollectObservations(VectorSensor target)
    {
        var sensor = new ObservationSink(target, externalPolicy != null);
        // Agent.OnDisable may request final observations after a parent body's
        // native object has already been destroyed during scene teardown.
        if (body == null || otherBody == null || fighter == null || opponent == null)
        {
            for (int i = 0; i < (attackCues ? 39 : ObservationCount); i++) sensor.AddObservation(0f);
            LastDecisionObservation = sensor.Values;
            return;
        }
        Vector2 own = body.position, other = otherBody.position, offset = other - own;
        Vector2 axis=ArenaObservationFrame.Axis(offset,fighter.FacingDirection);
        Vector2 Local(Vector2 v)=>opponentRelative?ArenaObservationFrame.ToLocal(v,axis):reflectWorldX?new Vector2(-v.x,v.y):v;
        float x = Mathf.Max(1f, arena.extents.x), y = Mathf.Max(1f, arena.extents.y);
        Vector2 ownLocal=Local(own-(Vector2)arena.center),otherLocal=Local(other-(Vector2)arena.center),relative=Local(offset);
        float radius=Mathf.Max(1f,arena.extents.magnitude);
        sensor.AddObservation(ownLocal.x / (opponentRelative?radius:x));
        sensor.AddObservation(ownLocal.y / (opponentRelative?radius:y));
        sensor.AddObservation(otherLocal.x / (opponentRelative?radius:x));
        sensor.AddObservation(otherLocal.y / (opponentRelative?radius:y));
        sensor.AddObservation(relative.x / (opponentRelative?2f*radius:2f*x)); sensor.AddObservation(relative.y / (opponentRelative?2f*radius:2f*y));
        sensor.AddObservation(offset.magnitude / arena.size.magnitude);
        sensor.AddObservation(Local(body.linearVelocity) / 12f); sensor.AddObservation(Local(otherBody.linearVelocity) / 12f);
        sensor.AddObservation(Local(fighter.FacingDirection)); sensor.AddObservation(Local(opponent.FacingDirection));
        sensor.AddObservation(fighter.Health / (float)fighter.MaxHealth);
        sensor.AddObservation(opponent.Health / (float)opponent.MaxHealth);
        sensor.AddObservation(fighter.HealCharges / 2f); sensor.AddObservation(opponent.HealCharges / 2f);
        sensor.AddObservation(fighter.IsWindingUp); sensor.AddObservation(opponent.IsWindingUp);
        sensor.AddObservation(fighter.IsHealing); sensor.AddObservation(opponent.IsHealing);
        sensor.AddObservation(fighter.IsDodging); sensor.AddObservation(opponent.IsDodging);
        sensor.AddObservation(fighter.IsDodgeReady); sensor.AddObservation(opponent.IsDodgeReady);
        Vector2 direction = offset.normalized;
        sensor.AddObservation(Vector2.Dot(fighter.FacingDirection, direction));
        sensor.AddObservation((reflectWorldX?-1f:1f)*(fighter.FacingDirection.x * direction.y - fighter.FacingDirection.y * direction.x));
        sensor.AddObservation(Vector2.Dot(opponent.FacingDirection, -direction));
        sensor.AddObservation((reflectWorldX?-1f:1f)*(opponent.FacingDirection.x * -direction.y - opponent.FacingDirection.y * -direction.x));
        if(opponentRelative) {
            Vector2 perpendicular=new Vector2(-axis.y,axis.x);
            foreach(var ray in new[]{-axis,axis,-perpendicular,perpendicular})
                sensor.AddObservation(ArenaObservationFrame.WallDistance(arena,own,ray)/Mathf.Max(1f,arena.size.magnitude));
        } else {
            sensor.AddObservation((reflectWorldX?arena.max.x-own.x:own.x-arena.min.x) / arena.size.x);
            sensor.AddObservation((reflectWorldX?own.x-arena.min.x:arena.max.x-own.x) / arena.size.x);
            sensor.AddObservation((own.y - arena.min.y) / arena.size.y);
            sensor.AddObservation((arena.max.y - own.y) / arena.size.y);
        }
        if (attackCues) {
            sensor.AddObservation(fighter.VisibleAttackType); sensor.AddObservation(fighter.VisibleWindupProgress);
            sensor.AddObservation(opponent.VisibleAttackType); sensor.AddObservation(opponent.VisibleWindupProgress);
        }
        LastDecisionObservation = sensor.Values;
        ArenaPipelineTrace.Observation(this,pipelineTeam,terminalTrace);
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        // The external provider is the Python learned policy, not scripted tactics.
        // HeuristicOnly is used as ML-Agents' action transport; no demonstrations are recorded.
        if (externalPolicy != null) externalPolicy(LastDecisionObservation, actionsOut);
        else if (scriptedCheck != null) scriptedCheck(actionsOut);
        else base.Heuristic(actionsOut);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (fighter == null || body == null) return;
        ArenaPipelineTrace.Action(this,pipelineTeam,actions);
        movement = Vector2.ClampMagnitude(new Vector2(actions.ContinuousActions[0], actions.ContinuousActions[1]), 1f);
        if(opponentRelative) movement=ArenaObservationFrame.ToWorld(movement,ArenaObservationFrame.Axis(otherBody.position-body.position,fighter.FacingDirection));
        if(reflectWorldX) movement.x=-movement.x;
        if(turnRateAim) {
            float turn=Mathf.Clamp(actions.ContinuousActions[2],-1f,1f);
            if(reflectWorldX) turn=-turn;
            LastAimInput=new Vector2(turn,0f);
            float radians=turn*360f*Time.fixedDeltaTime*Mathf.Deg2Rad;
            Vector2 facing=fighter.FacingDirection;
            fighter.Face(new Vector2(facing.x*Mathf.Cos(radians)-facing.y*Mathf.Sin(radians),facing.x*Mathf.Sin(radians)+facing.y*Mathf.Cos(radians)));
        } else {
            LastAimInput = new Vector2(actions.ContinuousActions[2], actions.ContinuousActions[3]);
            fighter.Face(LastAimInput);
        }
        LastCombatAction = actions.DiscreteActions[0];
        switch (actions.DiscreteActions[0])
        {
            case 1: fighter.TryAttack(false, fighter.FacingDirection); break;
            case 2: fighter.TryAttack(true, fighter.FacingDirection); break;
            case 3: fighter.TryDodge(movement.sqrMagnitude > .0001f ? movement : fighter.FacingDirection); break;
            case 4: fighter.TryHeal(); break;
        }
    }

    private void FixedUpdate()
    {
        if (body != null && fighter != null) body.linearVelocity = fighter.GetMovementVelocity(movement);
    }
    private void OnDestroy() { if (fighter != null) { fighter.RecordedAction -= CountHit; fighter.AttackObserved -= CountMiss; } }
}

// Opponent-relative x points toward the opponent; y is its counterclockwise perpendicular.
// Rotation only changes representation: no auto-aim, forced approach or extra information.
public static class ArenaObservationFrame
{
    public const string World="world-v1", Opponent="opponent-v1";
    public static bool IsValid(string value)=>string.IsNullOrEmpty(value)||value==World||value==Opponent;
    public static Vector2 Axis(Vector2 offset,Vector2 fallback)=>offset.sqrMagnitude>.000001f?offset.normalized:fallback.sqrMagnitude>.000001f?fallback.normalized:Vector2.right;
    public static Vector2 ToLocal(Vector2 world,Vector2 axis)=>new Vector2(Vector2.Dot(world,axis),-world.x*axis.y+world.y*axis.x);
    public static Vector2 ToWorld(Vector2 local,Vector2 axis)=>axis*local.x+new Vector2(-axis.y,axis.x)*local.y;
    public static float WallDistance(Bounds bounds,Vector2 point,Vector2 ray) {
        float distance=float.PositiveInfinity;
        if(Mathf.Abs(ray.x)>.000001f) distance=Mathf.Min(distance,((ray.x>0?bounds.max.x:bounds.min.x)-point.x)/ray.x);
        if(Mathf.Abs(ray.y)>.000001f) distance=Mathf.Min(distance,((ray.y>0?bounds.max.y:bounds.min.y)-point.y)/ray.y);
        return Mathf.Max(0f,distance);
    }
}
