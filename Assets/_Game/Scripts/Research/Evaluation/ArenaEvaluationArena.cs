using System;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(200)]
public sealed class ArenaEvaluationArena : MonoBehaviour
{
    private MeleeFighter policy, baseline;
    private TrainingTarget baselineController;
    private ArenaSelfPlayAgent agent;
    private ArenaEvaluationProtocol protocol;
    private Bounds bounds;
    private PhysicsScene2D physicsScene;
    private Func<int> claimMatch;
    private Action<ArenaEvaluationMatch> complete;
    private Action<Exception> fail;
    private ArenaEvaluationMatch match;
    private float elapsed;
    private float alignmentSum, distanceSum, aimXSum, aimYSum;
    private int samples;
    private bool stopped;
    private int arenaIndex;

    public void Initialize(MeleeFighter policy, MeleeFighter baseline, Bounds bounds, ModelAsset model,
        ArenaEvaluationProtocol protocol, int arenaIndex, Func<int> claimMatch,
        Action<ArenaEvaluationMatch> complete, Action<Exception> fail)
    {
        this.policy = policy; this.baseline = baseline; this.bounds = bounds; this.protocol = protocol;
        this.arenaIndex = arenaIndex; this.claimMatch = claimMatch; this.complete = complete; this.fail = fail;
        physicsScene = gameObject.scene.GetPhysicsScene2D();
        if (!physicsScene.IsValid() || physicsScene == Physics2D.defaultPhysicsScene)
            throw new InvalidOperationException("Evaluation requires an isolated physics scene.");
        baselineController = baseline.GetComponent<TrainingTarget>();
        if (baselineController == null || model == null) throw new InvalidOperationException("Missing Baseline Bot or frozen model.");
        agent = ArenaSelfPlayAgent.Attach(policy, baseline, bounds, 0, model, !protocol.sampledActions, decisionPeriod: protocol.decisionPeriod <= 0 ? 1 : protocol.decisionPeriod, turnRateAim: protocol.aimControl=="turn-rate-v1",observationFrame:protocol.observationFrame,observationSchema:protocol.observationSchema);
        if(protocol.traceAttacks) { policy.AttackObserved += PolicyAttack; baseline.AttackObserved += BaselineAttack; }
        policy.RecordedAction += PolicyAction; baseline.RecordedAction += BaselineAction;
        baselineController.enabled = true;
        BeginNext();
    }

    private void PolicyAction(string action, int amount) { if (!stopped && match!=null) { match.policy.Record(action, amount); match.policyDodge.Record(action,policy,baseline); } }
    private void BaselineAction(string action, int amount) { if (!stopped && match!=null) { match.baseline.Record(action, amount); match.baselineDodge.Record(action,baseline,policy); } }

    private void PolicyAttack(MeleeFighter.AttackSample sample) => TraceAttack("policy",sample);
    private void BaselineAttack(MeleeFighter.AttackSample sample) => TraceAttack("opponent",sample);
    private void TraceAttack(string actor,MeleeFighter.AttackSample sample) {
        if(stopped || match==null) return;
        var row=new ArenaAttackTrace { matchIndex=match.matchIndex,arenaIndex=arenaIndex,seconds=elapsed,actor=actor,attack=sample };
        System.IO.File.AppendAllText(System.IO.Path.Combine(ArenaEvaluationStore.Folder(protocol.runId,protocol.evaluationId),"attacks.jsonl"),JsonUtility.ToJson(row)+"\n");
    }

    private void BeginNext()
    {
        int index = claimMatch();
        if (index < 0) { Stop(); return; }
        var scenario = ArenaEvaluationRules.Scenario(protocol.seed, index / 2,
            bounds.center.x, bounds.center.y, bounds.extents.x, bounds.extents.y);
        bool left = index % 2 == 0;
        Vector2 p = new Vector2(left ? scenario.leftX : scenario.rightX, left ? scenario.leftY : scenario.rightY);
        Vector2 b = new Vector2(left ? scenario.rightX : scenario.leftX, left ? scenario.rightY : scenario.leftY);
        match = new ArenaEvaluationMatch { evaluationId = protocol.evaluationId, matchIndex = index,
            dodgeDiagnosticsRecorded=true,policyDodge=new ArenaDodgeDiagnostics(),baselineDodge=new ArenaDodgeDiagnostics(),
            pairIndex = index / 2, scenarioSeed = scenario.seed, policyOnLeft = left, reflectedWorldX=protocol.policyTransform=="reflect-right-start-v1" && !left, arenaIndex = arenaIndex,
            policyStartX = p.x, policyStartY = p.y, baselineStartX = b.x, baselineStartY = b.y };
        policy.ResetForRound((b - p).normalized); baseline.ResetForRound((p - b).normalized);
        policy.GetComponent<Rigidbody2D>().position = p; baseline.GetComponent<Rigidbody2D>().position = b;
        baselineController.ResetEvaluationTactics(string.IsNullOrEmpty(protocol.opponentMode) ? "baseline" : protocol.opponentMode);
        agent.SetEvaluationReflection(match.reflectedWorldX);
        agent.ClearEpisode(); elapsed = 0f;
        alignmentSum = distanceSum = aimXSum = aimYSum = 0f; samples = 0;
    }

    private void FixedUpdate()
    {
        if (stopped || match == null) return;
        try
        {
            match.policyDodge.Sample(policy,baseline); match.baselineDodge.Sample(baseline,policy);
            elapsed += Time.fixedDeltaTime;
            Vector2 offset = baseline.GetComponent<Rigidbody2D>().position - policy.GetComponent<Rigidbody2D>().position;
            samples++; alignmentSum += Vector2.Dot(policy.FacingDirection, offset.normalized);
            distanceSum += offset.magnitude; aimXSum += agent.LastAimInput.x; aimYSum += agent.LastAimInput.y;
            // Sample held commands once per physics tick, not accepted actions or
            // independent decisions. Skip the first tick after resetting the match.
            if (samples > 1)
            {
                var d = match.actionDiagnostics;
                d.ticks++;
                switch (agent.LastCombatAction) {
                    case 0: d.idleTicks++; break;
                    case 1: d.lightTicks++; break;
                    case 2: d.heavyTicks++; break;
                    case 3: d.dodgeTicks++; break;
                    case 4: d.healTicks++; break;
                }
                float forward = Vector2.Dot(policy.LastMovementInput, offset.normalized);
                d.forwardInputSum += forward;
                d.forwardVelocitySum += Vector2.Dot(policy.GetComponent<Rigidbody2D>().linearVelocity, offset.normalized);
                if (forward > .1f) d.towardTicks++;
                else if (forward < -.1f) d.awayTicks++;
                if (policy.LastMovementInput.sqrMagnitude < .01f) d.stillTicks++;
                if (offset.magnitude <= policy.MaxAttackReach) d.inReachTicks++;
                if (Vector2.Dot(policy.FacingDirection, offset.normalized) >= .8660254f) d.facingTicks++;
                Vector2 pos = policy.GetComponent<Rigidbody2D>().position;
                if (Mathf.Min(pos.x-bounds.min.x,bounds.max.x-pos.x,pos.y-bounds.min.y,bounds.max.y-pos.y) < .75f) d.nearWallTicks++;
            }
            string outcome = ArenaEvaluationRules.Outcome(policy.Health, baseline.Health, elapsed, protocol.matchLimitSeconds);
            if (outcome != "InProgress")
            {
                match.outcome = outcome; match.seconds = elapsed;
                match.diagnosticSamples = samples; match.meanFacingAlignment = alignmentSum / samples;
                match.meanOpponentDistance = distanceSum / samples;
                match.meanAimX = aimXSum / samples; match.meanAimY = aimYSum / samples;
                match.policyHp = policy.Health; match.baselineHp = baseline.Health;
                match.endedUtc = DateTime.UtcNow.ToString("O");
                policy.EndRound(); baseline.EndRound();
                complete(match);
                if (stopped) return;
                agent.EndEpisode();
                BeginNext();
            }
            if (!stopped && !physicsScene.Simulate(Time.fixedDeltaTime))
                throw new InvalidOperationException("Evaluation physics simulation failed.");
        }
        catch (Exception error) { Stop(); fail(error); }
    }

    public string DiagnosticText => match == null ? "Preparing" :
        "Match " + (match.matchIndex + 1) + " | policy starts " + (match.policyOnLeft ? "LEFT" : "RIGHT") +
        " | HP " + policy.Health + " / " + baseline.Health + " | action " + agent.LastCombatAction +
        " (0 idle, 1 light, 2 heavy, 3 dodge, 4 heal)\n" +
        "Aim " + agent.LastAimInput.ToString("F2") + " | facing alignment " +
        (samples > 0 ? alignmentSum / samples : 0f).ToString("F2") + " (1 toward, -1 away)";

    public void Stop()
    {
        stopped = true;
        if (baselineController != null) baselineController.enabled = false;
        if (policy != null) policy.EndRound();
        if (baseline != null) baseline.EndRound();
        if (agent != null) agent.enabled = false;
    }

    private void OnDestroy()
    {
        if (policy != null) { policy.RecordedAction -= PolicyAction; policy.AttackObserved -= PolicyAttack; }
        if (baseline != null) { baseline.RecordedAction -= BaselineAction; baseline.AttackObserved -= BaselineAttack; }
    }
}

[Serializable] public sealed class ArenaAttackTrace {
    public int matchIndex, arenaIndex;
    public float seconds;
    public string actor;
    public MeleeFighter.AttackSample attack;
}
