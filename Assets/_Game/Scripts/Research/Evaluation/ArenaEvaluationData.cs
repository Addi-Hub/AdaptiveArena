using System;
using System.Linq;

[Serializable]
public sealed class ArenaEvaluationProtocol
{
    public int schemaVersion = 1;
    public bool visualDiagnostic, sampledActions, traceAttacks;
    public int inferenceSeed = 12345;
    public int decisionPeriod = 1;
    public string aimControl = "absolute-vector-v1";
    public string observationFrame = "world-v1";
    public string policyTransform = "none";
    public string observationSchema = ArenaSelfPlayAgent.LegacyObservations;
    public string evaluationId, runId, startedUtc, sourceCheckpoint, checkpointSha256, unityVersion;
    public string arenaSceneSha256, combatCodeSha256, baselineCodeSha256, adapterCodeSha256;
    public string purpose = "validation", opponent = "Baseline Bot", inference = "deterministic-burst-cpu";
    public string opponentMode = "baseline";
    public string simulationBackend = "evaluation-local-2d-v1";
    public string scenarios = "100 seeded close/normal scenarios with vertical variation, each played from both sides";
    public string winRule = "Double knockout awards both a win; timeout is a non-win; clean wins also reported";
    public int seed = 2027, matchCount = 200, parallelArenas = 16;
    public float matchLimitSeconds = 60f, fixedDeltaTime = .02f, timeScale = 10f;
}

[Serializable]
public sealed class ArenaEvaluationMatch
{
    public string evaluationId, outcome, endedUtc;
    public int matchIndex, pairIndex, scenarioSeed, arenaIndex;
    public bool policyOnLeft, reflectedWorldX;
    public float seconds, policyStartX, policyStartY, baselineStartX, baselineStartY;
    public int policyHp, baselineHp;
    public int diagnosticSamples;
    public ArenaPolicyDiagnostics actionDiagnostics = new ArenaPolicyDiagnostics();
    public float meanFacingAlignment, meanOpponentDistance, meanAimX, meanAimY;
    public bool dodgeDiagnosticsRecorded;
    public ArenaDodgeDiagnostics policyDodge, baselineDodge;
    public ArenaFightStats policy = new ArenaFightStats(), baseline = new ArenaFightStats();
}

[Serializable]
public sealed class ArenaPolicyDiagnostics
{
    public int schemaVersion = 1, ticks, idleTicks, lightTicks, heavyTicks, dodgeTicks, healTicks;
    public int towardTicks, awayTicks, stillTicks, nearWallTicks, inReachTicks, facingTicks;
    public float forwardInputSum, forwardVelocitySum;
}

[Serializable]
public sealed class ArenaEvaluationSummary
{
    public string state = "running", message = "Preparing evaluation", finishedUtc, error = "";
    public int completedMatches, cleanWins, baselineWins, doubleKnockouts, timeouts;
    public float gameWinRate, cleanWinRate, meanPolicyDamage, meanBaselineDamage;
    public float meanPolicyHp, meanBaselineHp, meanSeconds;
    public bool observedTargetMet;
}

[Serializable]
public sealed class ArenaEvaluationSnapshot
{
    public ArenaEvaluationProtocol protocol;
    public ArenaEvaluationSummary summary;
    public ArenaEvaluationMatch[] matches;
}

public sealed class ArenaEvaluationScenario
{
    public int pairIndex, seed;
    public float leftX, leftY, rightX, rightY;
}

public static class ArenaEvaluationRules
{
    public static string OpponentName(string mode) => mode switch {
        "baseline" => "Baseline Bot", "stationary" => "Stationary target",
        "approaching" => "Approaching target (no attacks)",
        _ => throw new ArgumentException("Unknown evaluation opponent: " + mode)
    };
    public static void ConfigureOpponent(ArenaEvaluationProtocol protocol, string mode)
    {
        protocol.opponent = OpponentName(mode); protocol.opponentMode = mode;
        if(mode != "baseline") protocol.purpose = "opponent-diagnostic";
    }
    public static bool IsBenchmark(ArenaEvaluationProtocol protocol) =>
        protocol.purpose == "validation" && (string.IsNullOrEmpty(protocol.policyTransform) || protocol.policyTransform=="none") && protocol.decisionPeriod <= 1 && (string.IsNullOrEmpty(protocol.opponentMode) || protocol.opponentMode == "baseline")
        && protocol.opponent == "Baseline Bot";

    public static ArenaEvaluationScenario Scenario(int seed, int pairIndex, float centerX, float centerY, float extentX, float extentY)
    {
        if (seed < 0 || pairIndex < 0 || extentX < 2f || extentY < 1.5f)
            throw new ArgumentException("Invalid evaluation seed, scenario index or arena bounds.");
        int scenarioSeed = unchecked(seed + pairIndex * 104729);
        var random = new Random(scenarioSeed);
        float halfWidth = extentX - 1.1f, halfHeight = extentY - 1.1f;
        float separation = Math.Min(pairIndex % 2 == 0 ? 1.4f : 3f, halfWidth * 1.5f);
        float x = centerX + ((float)random.NextDouble() * 2 - 1) * (halfWidth - separation / 2);
        float dy = ((float)random.NextDouble() * 2 - 1) * Math.Min(1.2f, halfHeight);
        float y = centerY + ((float)random.NextDouble() * 2 - 1) * (halfHeight - Math.Abs(dy) / 2);
        return new ArenaEvaluationScenario { pairIndex = pairIndex, seed = scenarioSeed,
            leftX = x - separation / 2, rightX = x + separation / 2, leftY = y - dy / 2, rightY = y + dy / 2 };
    }

    public static string Outcome(int policyHp, int baselineHp, float elapsed, float limit)
    {
        if (policyHp <= 0 && baselineHp <= 0) return "DoubleKnockoutBothWin";
        if (baselineHp <= 0) return "PolicyWin";
        if (policyHp <= 0) return "BaselineWin";
        return elapsed >= limit ? "Timeout" : "InProgress";
    }

    public static ArenaEvaluationSummary Summarize(ArenaEvaluationMatch[] matches, int target, string state)
    {
        if (target < 1 || matches.Length > target || matches.Select(m => m.matchIndex).Distinct().Count() != matches.Length)
            throw new ArgumentException("Invalid or duplicate evaluation match records.");
        if (matches.Any(m => m.policy == null || m.baseline == null ||
            !(m.outcome == "PolicyWin" || m.outcome == "BaselineWin" || m.outcome == "Timeout" || m.outcome == "DoubleKnockoutBothWin")))
            throw new ArgumentException("Invalid evaluation outcome or combat statistics.");
        var summary = new ArenaEvaluationSummary { state = state, completedMatches = matches.Length,
            cleanWins = matches.Count(m => m.outcome == "PolicyWin"), baselineWins = matches.Count(m => m.outcome == "BaselineWin"),
            doubleKnockouts = matches.Count(m => m.outcome == "DoubleKnockoutBothWin"), timeouts = matches.Count(m => m.outcome == "Timeout") };
        if (matches.Length > 0)
        {
            summary.gameWinRate = (summary.cleanWins + summary.doubleKnockouts) / (float)matches.Length;
            summary.cleanWinRate = summary.cleanWins / (float)matches.Length;
            summary.meanPolicyDamage = (float)matches.Average(m => m.policy.damageDealt);
            summary.meanBaselineDamage = (float)matches.Average(m => m.baseline.damageDealt);
            summary.meanPolicyHp = (float)matches.Average(m => m.policyHp);
            summary.meanBaselineHp = (float)matches.Average(m => m.baselineHp);
            summary.meanSeconds = (float)matches.Average(m => m.seconds);
        }
        summary.observedTargetMet = state == "completed" && matches.Length == target &&
            (summary.cleanWins + summary.doubleKnockouts) >= Math.Ceiling(target * .9);
        return summary;
    }
}

// Read-only accepted-event and physics-tick counters; never used by a policy or reward.
[Serializable] public sealed class ArenaDodgeDiagnostics {
    public int schemaVersion=1, ticks, readyThreatTicks, dodgingTicks, backwardDodgeTicks;
    public int dodges, reactiveDodges, invulnerableBlocks;
    public int lightReady, heavyReady, lightCooling, heavyCooling;
    public void Record(string action, MeleeFighter own, MeleeFighter enemy) {
        if(action=="light") { if(enemy.IsDodgeReady) lightReady++; else lightCooling++; }
        if(action=="heavy") { if(enemy.IsDodgeReady) heavyReady++; else heavyCooling++; }
        if(action=="attack_dodged") invulnerableBlocks++;
        if(action=="dodge") {
            dodges++;
            if(enemy.IsAboutToHit(own.GetComponent<UnityEngine.Rigidbody2D>().position,.12f)) reactiveDodges++;
        }
    }
    public void Sample(MeleeFighter own,MeleeFighter enemy) {
        if(!own.IsAlive || !enemy.IsAlive) return;
        ticks++;
        var body=own.GetComponent<UnityEngine.Rigidbody2D>();
        if(own.IsDodgeReady && enemy.IsAboutToHit(body.position,.12f)) readyThreatTicks++;
        if(own.IsDodging) {
            dodgingTicks++;
            var direction=(enemy.GetComponent<UnityEngine.Rigidbody2D>().position-body.position).normalized;
            if(UnityEngine.Vector2.Dot(body.linearVelocity,direction)<-.1f) backwardDodgeTicks++;
        }
    }
}
