using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class ArenaExperimentSettings
{
    public int schemaVersion = 1;
    public string id, createdUtc, unityVersion, gameVersion, mode = "planned-experiment";
    public string algorithm = "Undecided", hypothesis = "", reasoning = "", conclusion = "";
    public string codeRevision = "unrecorded", checkpoint = "none";
    public string simulationBackend = "unrecorded";
    public string startDistribution = "horizontal-v1";
    public string initializeFromRunId = "";
    public string resumeFromRunId = "";
    public string initializeFromCheckpoint = "";
    public string aimControl = "absolute-vector-v1";
    public string observationFrame = "world-v1";
    public string observationSchema = ArenaSelfPlayAgent.LegacyObservations;
    public bool facingOnlyNear;
    public bool rangeOnlyMissPenalty;
    public float approachReward;
    public float approachTargetFraction = 1f;
    public string trainingProfile = "legacy-presets";
    // Frozen human-play provenance; historical recordings retain explicit safe defaults.
    public string policyRunId = "", policySha256 = "", policyTransform = "none";
    public int seed = 4107, parallelArenas = 16, targetSteps = 500000, batchSize = 1024;
    public int bufferSize = 10240, hiddenUnits = 128, layers = 2, evaluationMatches = 200;
    public float learningRate = 0.0003f, trainingEpisodeSeconds = 60f;
    public float winReward = 1f, lossReward = -1f, timeoutReward = -1f;
    public float damageDealtReward, damageTakenReward, healedReward, dodgeReward, facingReward, missedSwingReward;
    public string observationPolicy = "Player-visible structured state; derived distance/angle; no time remaining";
    public string adaptationPolicy = "Record all human fights; update after AI loss only; no self-play after deployment";

    public bool Validate(out string error)
    {
        error = "";
        if (!ArenaSelfPlayAgent.ValidObservationSchema(observationSchema)) error = "Unknown observation schema.";
        if (float.IsNaN(approachTargetFraction) || float.IsInfinity(approachTargetFraction) || approachTargetFraction < .5f || approachTargetFraction > 1f) error = "Approach target fraction must be between 0.5 and 1.";
        if (!ArenaObservationFrame.IsValid(observationFrame)) error = "Unknown observation/action coordinate frame.";
        if (seed < 0 || parallelArenas < 1 || parallelArenas > 500 || targetSteps < 1 ||
            batchSize < 1 || bufferSize < batchSize || bufferSize % batchSize != 0 ||
            hiddenUnits < 1 || layers < 1 || evaluationMatches < 1)
            error = "Use positive counts, 1–500 arenas, and a buffer that is a multiple of batch size. Seed must be nonnegative.";
        float[] values = { learningRate, trainingEpisodeSeconds, winReward, lossReward, timeoutReward,
            damageDealtReward, damageTakenReward, healedReward, dodgeReward, facingReward, missedSwingReward, approachReward };
        if (values.Any(v => float.IsNaN(v) || float.IsInfinity(v)) || learningRate <= 0f || trainingEpisodeSeconds <= 0f)
            error = "Use finite reward values and positive learning rate / training episode duration.";
        return error.Length == 0;
    }
}

[Serializable]
public sealed class ArenaFightStats
{
    public int lightAttacks, heavyAttacks, hits, damageDealt, damageTaken, hpHealed;
    public int dodges, attacksDodged, healsStarted, healsCancelled, attacksCancelled;
    public void Record(string action, int amount)
    {
        switch (action)
        {
            case "light": lightAttacks++; break;
            case "heavy": heavyAttacks++; break;
            case "hit": hits++; damageDealt += amount; break;
            case "damage": damageTaken += amount; break;
            case "heal_complete": hpHealed += amount; break;
            case "heal": healsStarted++; break;
            case "heal_cancel": healsCancelled++; break;
            case "attack_cancel": attacksCancelled++; break;
            case "dodge": dodges++; break;
            case "attack_dodged": attacksDodged++; break;
        }
    }
}

[Serializable]
public sealed class ArenaMatchRecord
{
    public int schemaVersion = 1;
    public string matchId, runId, startedUtc, endedUtc, outcome, opponent, status;
    public string context = "human-vs-scripted", checkpoint = "none";
    public string policyRunId = "", policySha256 = "", policyTransform = "none";
    public bool policyReflectedWorldX;
    public bool humanWin, opponentWin;
    public float seconds, fixedDeltaTime;
    public int humanHp, opponentHp, humanMaxHp, opponentMaxHp;
    public ArenaFightStats human = new ArenaFightStats(), bot = new ArenaFightStats();
}

[Serializable]
public sealed class ArenaRecordedEvent
{
    public string matchId, fighter, action;
    public float seconds;
    public int amount;
}

[Serializable]
public sealed class ArenaFighterState
{
    public float x, y, vx, vy, facingX, facingY, moveX, moveY;
    public int hp, healCharges;
    public bool windingUp, healing, dodging, dodgeReady;
}

[Serializable]
public sealed class ArenaStateFrame
{
    public string matchId;
    public int tick;
    public float seconds;
    public ArenaFighterState human, bot;
}

[Serializable]
public sealed class ArenaMetric
{
    public int step;
    public string metric;
    public float value;
}

[Serializable]
public sealed class ArenaTrainingStatus
{
    public string state = "unknown", message = "", checkpoint = "", error = "";
    public int steps;
    public int parallelArenas;
    public float elapsedSeconds, stepsPerSecond;
}

[Serializable]
public sealed class ArenaTrainingEpisode
{
    public int episode, simulationStep;
    public int arenaIndex, arenaSeed;
    public string outcome, endedUtc;
    public float seconds, team0Reward, team1Reward;
    public float team0DamageReward, team1DamageReward, team0TotalReward, team1TotalReward;
    public bool guidanceRewardsRecorded, missRewardsRecorded, approachRewardsRecorded;
    public float team0ApproachReward, team1ApproachReward;
    public float team0MissReward, team1MissReward;
    public int team0MissedSwings, team1MissedSwings;
    public float team0DodgeReward, team1DodgeReward, team0FacingReward, team1FacingReward;
    public int team0AttacksDodged, team1AttacksDodged;
    public bool dodgeDiagnosticsRecorded;
    public ArenaDodgeDiagnostics team0Dodge, team1Dodge;
    public int team0Hp, team1Hp, team0Hits, team1Hits;
    public float start0X, start0Y, start1X, start1Y;
}

[Serializable]
public sealed class ArenaRunSnapshot
{
    public ArenaExperimentSettings settings;
    public ArenaMatchRecord[] matches;
    public ArenaMetric[] metrics;
    public ArenaTrainingEpisode[] trainingEpisodes;
    public ArenaTrainingStatus trainingStatus;
    public string trainerConfiguration, pythonVersions, pipelineAuditSummary, initializationSummary, resumeSummary;
    public ArenaEvaluationSnapshot[] evaluations;
}

[Serializable]
public sealed class ArenaMasterSnapshot
{
    public ArenaLearningInterfaceReport[] interfaceChecks = Array.Empty<ArenaLearningInterfaceReport>();
    public int schemaVersion = 1;
    public string exportedUtc;
    public ArenaRunSnapshot[] runs;
}

public static class ArenaExperimentStore
{
#if UNITY_EDITOR
    internal static string TestRoot;
#endif
    public static string Root
    {
        get
        {
#if UNITY_EDITOR
            if (TestRoot != null) return TestRoot;
#endif
            return Path.Combine(Application.persistentDataPath, "Experiments");
        }
    }
    public static string InterfaceChecksRoot
    {
        get {
#if UNITY_EDITOR
            if (TestRoot != null) return Path.Combine(TestRoot, "InterfaceChecks");
#endif
            return Path.Combine(Application.persistentDataPath, "InterfaceChecks");
        }
    }
    private static ArenaLearningInterfaceReport[] ReadInterfaceChecks()
    {
        if (!Directory.Exists(InterfaceChecksRoot)) return Array.Empty<ArenaLearningInterfaceReport>();
        return Directory.GetFiles(InterfaceChecksRoot, "check-*.json").OrderBy(p=>p).Select(file => {
            var report = JsonUtility.FromJson<ArenaLearningInterfaceReport>(File.ReadAllText(file));
            if (report == null || report.schemaVersion != 1 || report.cases == null || report.cases.Any(c=>c==null))
                throw new InvalidDataException("Invalid learning-interface report: " + file);
            if (string.IsNullOrEmpty(report.reportId)) report.reportId=Path.GetFileNameWithoutExtension(file);
            return report;
        }).ToArray();
    }
    public static string ActiveRunId { get; private set; }
    public static string LastError { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() { ActiveRunId = null; LastError = null; }

    public static string RunPath(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Any(c => !(char.IsLetterOrDigit(c) || c == '-' || c == '_')))
            throw new ArgumentException("Invalid experiment ID.");
        return Path.Combine(Root, id);
    }

    public static string[] RunIds() => Directory.Exists(Root)
        ? Directory.GetDirectories(Root).Where(p => File.Exists(Path.Combine(p, "settings.json")))
            .Select(Path.GetFileName).OrderByDescending(p => p).ToArray()
        : Array.Empty<string>();

    public static ArenaExperimentSettings Load(string id)
    {
        var value = JsonUtility.FromJson<ArenaExperimentSettings>(File.ReadAllText(Path.Combine(RunPath(id), "settings.json")));
        if (value == null || value.id != id || value.schemaVersion != 1)
            throw new InvalidDataException("Unsupported or inconsistent experiment settings: " + id);
        return value;
    }

    public static string Create(ArenaExperimentSettings draft)
    {
        if (!draft.Validate(out string error)) throw new ArgumentException(error);
        var saved = JsonUtility.FromJson<ArenaExperimentSettings>(JsonUtility.ToJson(draft));
        saved.id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        saved.createdUtc = DateTime.UtcNow.ToString("O");
        saved.unityVersion = Application.unityVersion;
        saved.gameVersion = Application.version;
        Directory.CreateDirectory(RunPath(saved.id));
        AtomicWrite(Path.Combine(RunPath(saved.id), "settings.json"), JsonUtility.ToJson(saved, true));
        if (saved.mode == "gameplay-recording") ActiveRunId = saved.id;
        return saved.id;
    }

    public static void SaveNotes(string id, string reasoning, string conclusion)
    {
        var settings = Load(id);
        settings.reasoning = reasoning;
        settings.conclusion = conclusion;
        AtomicWrite(Path.Combine(RunPath(id), "settings.json"), JsonUtility.ToJson(settings, true));
    }

    public static string EnsureGameplayRun()
    {
        if (ActiveRunId == null)
            Create(new ArenaExperimentSettings { mode = "gameplay-recording", hypothesis = "Verify combat and recording before training." });
        return ActiveRunId;
    }

    public static bool TryAppend<T>(string runId, string file, T record)
    {
        try
        {
            File.AppendAllText(Path.Combine(RunPath(runId), file), JsonUtility.ToJson(record) + "\n", new UTF8Encoding(false));
            return true;
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            LastError = error.Message;
            Debug.LogWarning("Experiment recording failed: " + error.Message);
            return false;
        }
    }

    public static T[] ReadLines<T>(string id, string file)
    {
        string path = Path.Combine(RunPath(id), file);
        if (!File.Exists(path)) return Array.Empty<T>();
        // Fail visibly on invalid records rather than silently biasing statistics.
        return File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l =>
        {
            T value = JsonUtility.FromJson<T>(l);
            if (value == null) throw new InvalidDataException("Invalid record in " + file);
            if (value is ArenaMatchRecord match &&
                (match.schemaVersion != 1 || match.runId != id || string.IsNullOrEmpty(match.matchId) ||
                 match.human == null || match.bot == null ||
                 !(match.status == "completed" || match.status == "aborted" || match.status == "recording-error")))
                throw new InvalidDataException("Incomplete match record in " + file);
            if (value is ArenaMetric point && (point.step < 0 || string.IsNullOrEmpty(point.metric) ||
                float.IsNaN(point.value) || float.IsInfinity(point.value)))
                throw new InvalidDataException("Invalid metric record in " + file);
            return value;
        }).ToArray();
    }

    public static ArenaMasterSnapshot Snapshot() => new ArenaMasterSnapshot
    {
        exportedUtc = DateTime.UtcNow.ToString("O"),
        interfaceChecks = ReadInterfaceChecks(),
        runs = RunIds().Select(id => new ArenaRunSnapshot { settings = Load(id),
            matches = ReadLines<ArenaMatchRecord>(id, "matches.jsonl"),
            metrics = ReadLines<ArenaMetric>(id, "metrics.jsonl"),
            trainingEpisodes = ReadLines<ArenaTrainingEpisode>(id, "episodes.jsonl"),
            trainingStatus = ReadTrainingStatus(id),
            trainerConfiguration = ReadOptional(id, "trainer-config.yaml"),
            pythonVersions = ReadOptional(id, "python-versions.json"),
            initializationSummary = ReadOptional(id,"initialization.json"), resumeSummary = ReadOptional(id,"resume.json"),
            pipelineAuditSummary = ReadOptional(id, Path.Combine("pipeline-audit", "report.json")),
            evaluations = ArenaEvaluationStore.ReadAll(id) }).ToArray()
    };

    private static string ReadOptional(string id, string file)
    {
        string path = Path.Combine(RunPath(id), file);
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    public static ArenaTrainingStatus ReadTrainingStatus(string id)
    {
        string path = Path.Combine(RunPath(id), "training-status.json");
        if (!File.Exists(path)) return new ArenaTrainingStatus { state = "not-started" };
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var result=JsonUtility.FromJson<ArenaTrainingStatus>(reader.ReadToEnd()) ?? new ArenaTrainingStatus();
        // A resumed counter includes the parent's work; throughput counts only new steps.
        string resume=ReadOptional(id,"resume.json");
        if(!string.IsNullOrEmpty(resume) && result.elapsedSeconds>0f) {
            int restored=System.Text.RegularExpressions.Regex.Matches(resume,@"ArenaDuel-(\d+)\.pt")
                .Cast<System.Text.RegularExpressions.Match>().Select(m=>int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max();
            if(restored>0) result.stepsPerSecond=Math.Max(0,result.steps-restored)/result.elapsedSeconds;
        }
        return result;
    }

    public static void AtomicWrite(string path, string contents)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, contents, new UTF8Encoding(false));
        // A scanner or short-lived reader can briefly block replacement on Windows.
        // Keep the previous complete file intact; surface persistent failures.
        for(int attempt=0;;attempt++) {
            try {
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return;
            } catch(IOException) when(attempt<9) { System.Threading.Thread.Sleep(20); }
        }
    }
}

