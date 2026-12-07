using System;
using Unity.MLAgents;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(200)]
public sealed class ArenaSelfPlayArena : MonoBehaviour
{
    private ArenaSelfPlayAgent a, b;
    private ArenaDodgeDiagnostics firstDodge, secondDodge;
    private void FirstAction(string action,int amount)=>firstDodge?.Record(action,first,second);
    private void SecondAction(string action,int amount)=>secondDodge?.Record(action,second,first);
    private MeleeFighter first, second;
    private ArenaExperimentSettings settings;
    private Bounds bounds;
    private System.Random random;
    private float elapsed;
    private int episode, simulationStep;
    private Vector2 start0, start1;
    private bool ready;
    private int arenaIndex, arenaSeed;
    private PhysicsScene2D physicsScene;
    public int SimulationStep => simulationStep;

    public void Initialize(MeleeFighter first, MeleeFighter second, Bounds bounds, ArenaExperimentSettings settings, int arenaIndex = 0)
    {
        this.first = first; this.second = second; this.bounds = bounds; this.settings = settings;
        this.arenaIndex = arenaIndex;
        arenaSeed = unchecked(settings.seed + arenaIndex * 7919);
        random = new System.Random(arenaSeed);
        physicsScene = gameObject.scene.GetPhysicsScene2D();
        if (!physicsScene.IsValid() || physicsScene == Physics2D.defaultPhysicsScene)
            throw new InvalidOperationException("Self-play arenas require their own local 2D physics scene.");
        a = ArenaSelfPlayAgent.Attach(first, second, bounds, 0, turnRateAim:settings.aimControl=="turn-rate-v1",observationFrame:settings.observationFrame,observationSchema:settings.observationSchema);
        b = ArenaSelfPlayAgent.Attach(second, first, bounds, 1, turnRateAim:settings.aimControl=="turn-rate-v1",observationFrame:settings.observationFrame,observationSchema:settings.observationSchema);
        a.ConfigureEngagement(settings.approachReward,settings.facingOnlyNear,settings.approachTargetFraction); b.ConfigureEngagement(settings.approachReward,settings.facingOnlyNear,settings.approachTargetFraction);
        a.ConfigureDamageRewards(settings.damageDealtReward, settings.damageTakenReward);
        b.ConfigureDamageRewards(settings.damageDealtReward, settings.damageTakenReward);
        a.ConfigureMissReward(settings.missedSwingReward,settings.rangeOnlyMissPenalty); b.ConfigureMissReward(settings.missedSwingReward,settings.rangeOnlyMissPenalty);
        a.ConfigureGuidanceRewards(settings.dodgeReward, settings.facingReward);
        b.ConfigureGuidanceRewards(settings.dodgeReward, settings.facingReward);
        if (!Academy.Instance.IsCommunicatorOn)
            throw new InvalidOperationException("Python trainer did not connect. Self-play will not fall back to a heuristic.");
        Academy.Instance.OnEnvironmentReset += ResetArena;
        first.RecordedAction+=FirstAction; second.RecordedAction+=SecondAction;
        ready = true;
        ResetArena();
    }

    private void ResetArena()
    {
        if (!ready) return;
        float side = (episode + arenaIndex) % 2 == 0 ? -1f : 1f;
        float halfWidth = Mathf.Max(1.1f, bounds.extents.x - 1.1f);
        float halfHeight = Mathf.Max(.1f, bounds.extents.y - 1.1f);
        // Half of starts are close enough to make contact; half cover normal engagement distances.
        float separation = (episode + arenaIndex) % 4 < 2 ? 1.4f : 3f;
        if(settings.startDistribution=="close-angle-v1") separation=(episode+arenaIndex)%4<2 ? 1.4f : 2.2f;
        separation = Mathf.Min(separation, halfWidth * 1.5f);
        float y = ((float)random.NextDouble() * 2f - 1f) * halfHeight;
        float shift = ((float)random.NextDouble() * 2f - 1f) * Mathf.Max(0f, halfWidth - separation / 2f);
        start0 = new Vector2(bounds.center.x + shift + side * separation / 2f, bounds.center.y + y);
        start1 = new Vector2(bounds.center.x + shift - side * separation / 2f, bounds.center.y + y);
        if ((settings.startDistribution == "uniform-angle-v1" || settings.startDistribution == "close-angle-v1"))
        {
            // Separate RNG stream leaves the original horizontal sampling unchanged.
            var start = ArenaTrainingStarts.Varied(arenaSeed, episode, bounds.center.x, bounds.center.y,
                bounds.extents.x, bounds.extents.y, separation, side);
            start0 = new Vector2(start.x0, start.y0); start1 = new Vector2(start.x1, start.y1);
        }
        firstDodge=new ArenaDodgeDiagnostics(); secondDodge=new ArenaDodgeDiagnostics();
        first.ResetForRound(start1 - start0); second.ResetForRound(start0 - start1);
        first.GetComponent<Rigidbody2D>().position = start0;
        second.GetComponent<Rigidbody2D>().position = start1;
        first.Face(start1 - start0); second.Face(start0 - start1);
        a.ClearEpisode(); b.ClearEpisode(); elapsed = 0f;
    }

    private void FixedUpdate()
    {
        if (!ready) return;
        firstDodge.Sample(first,second); secondDodge.Sample(second,first);
        simulationStep++;
        elapsed += Time.fixedDeltaTime;
        a.AwardApproach(); b.AwardApproach();
        a.AwardFacing(Time.fixedDeltaTime); b.AwardFacing(Time.fixedDeltaTime);
        var terminal = AwardTerminal(a, b, first.Health, second.Health, elapsed, settings);
        if (terminal != null)
        {
            bool knockout = !first.IsAlive || !second.IsAlive;
            float ra = terminal.firstReward, rb = terminal.secondReward;
            string outcome = terminal.label;
            ArenaExperimentStore.TryAppend(settings.id, "episodes.jsonl", new ArenaTrainingEpisode
            {
                episode = ++episode, simulationStep = simulationStep, outcome = outcome,
                arenaIndex = arenaIndex, arenaSeed = arenaSeed,
                endedUtc = DateTime.UtcNow.ToString("O"), seconds = elapsed, team0Reward = ra, team1Reward = rb,
                team0DamageReward = a.DamageReward, team1DamageReward = b.DamageReward,
                approachRewardsRecorded=true, team0ApproachReward=a.ApproachReward, team1ApproachReward=b.ApproachReward,
                dodgeDiagnosticsRecorded=true, team0Dodge=firstDodge, team1Dodge=secondDodge,
                guidanceRewardsRecorded = true, missRewardsRecorded = true,
                team0MissReward = a.MissReward, team1MissReward = b.MissReward,
                team0MissedSwings = a.MissedSwings, team1MissedSwings = b.MissedSwings,
                team0DodgeReward = a.DodgeReward, team1DodgeReward = b.DodgeReward,
                team0FacingReward = a.FacingReward, team1FacingReward = b.FacingReward,
                team0AttacksDodged = a.AttacksDodged, team1AttacksDodged = b.AttacksDodged,
                team0TotalReward = ra + a.ShapingReward, team1TotalReward = rb + b.ShapingReward,
                team0Hp = first.Health, team1Hp = second.Health, team0Hits = a.Hits, team1Hits = b.Hits,
                start0X = start0.x, start0Y = start0.y, start1X = start1.x, start1Y = start1.y
            });
            Academy.Instance.StatsRecorder.Add("Arena/Timeout fraction", !knockout ? 1f : 0f);
            Academy.Instance.StatsRecorder.Add("Arena/Hits per episode", a.Hits + b.Hits);
            Academy.Instance.StatsRecorder.Add("Arena/Completed misses per episode", a.MissedSwings + b.MissedSwings);
            Academy.Instance.StatsRecorder.Add("Arena/Miss reward per fighter", (a.MissReward + b.MissReward) * .5f);
            Academy.Instance.StatsRecorder.Add("Arena/Episode seconds", elapsed);
            a.EndArenaEpisode(); b.EndArenaEpisode();
            ResetArena();
        }
        // Local scenes are not advanced by the default world's automatic simulation.
        // Keep the same fixed timestep; all arenas finish physics before the next Academy step.
        if (!physicsScene.Simulate(Time.fixedDeltaTime))
            throw new InvalidOperationException("Local self-play physics simulation failed.");
    }

    internal static ArenaTrainingOutcome AwardTerminal(ArenaSelfPlayAgent first, ArenaSelfPlayAgent second,
        int firstHp, int secondHp, float seconds, ArenaExperimentSettings settings)
    {
        var terminal = ArenaTrainingOutcome.Resolve(firstHp, secondHp, seconds, settings);
        if (terminal != null) { first.AddReward(terminal.firstReward); second.AddReward(terminal.secondReward); }
        return terminal;
    }

    private void OnDestroy()
    {
        ready = false;
        if(first!=null) first.RecordedAction-=FirstAction;
        if(second!=null) second.RecordedAction-=SecondAction;
        if (Academy.IsInitialized) Academy.Instance.OnEnvironmentReset -= ResetArena;
    }
}
