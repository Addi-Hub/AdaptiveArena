using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

public sealed class ArenaExperimentDashboard
{
    private ArenaExperimentSettings draft = new ArenaExperimentSettings();
    private string[] ids = Array.Empty<string>();
    private ArenaExperimentSettings selected;
    private ArenaMatchRecord[] matches = Array.Empty<ArenaMatchRecord>();
    private ArenaMetric[] metrics = Array.Empty<ArenaMetric>();
    private string status = "Ready. Trainer is not connected; no learning is running.";
    private string reasoning = "", conclusion = "", selectedMetric = "";
    private int tab;
    private Vector2 scroll, listScroll;
    private ArenaTrainingStatus live = new ArenaTrainingStatus();
    private int liveEpisodes;
    private float nextLivePoll;
    private float nextResultsPoll;
    private ArenaTrainingStatus resultStatus = new ArenaTrainingStatus();
    private ArenaTrainingEpisode[] resultEpisodes = Array.Empty<ArenaTrainingEpisode>();
    private string resultUnityError = "";
    private int arenaChoice;
    private string evaluationSeed = "2027", evaluationCheckpoint = "";
    private string comparisonSeed = "4108";
    private ArenaEvaluationSnapshot[] evaluations = Array.Empty<ArenaEvaluationSnapshot>();
    private float nextEvaluationPoll;
    private bool layoutEvaluationBusy, layoutTrainingBusy;

    public ArenaExperimentDashboard() { Try(Refresh); }

    public void Draw(Action back, Action<bool> play)
    {
        // Keep the control tree stable between IMGUI Layout and Repaint events.
        if(Event.current.type==EventType.Layout) {
            layoutEvaluationBusy=ArenaEvaluationSession.Busy;
            layoutTrainingBusy=ArenaSelfPlaySession.Busy;
        }
        GUILayout.BeginArea(new Rect(30, 75, 840, 460));
        GUILayout.BeginHorizontal();
        GUILayout.Label("TRAINING & RESEARCH", new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold });
        if (GUILayout.Button("Back", GUILayout.Width(70))) back();
        GUILayout.EndHorizontal();
        GUILayout.Label("Self-play smoke test + practice recording. Player adaptation is not connected yet.");
        DrawLive();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Refresh")) Try(Refresh);
        if (GUILayout.Button("Export master notebook")) Try(() => status = "Exported: " + ArenaNotebookExporter.Export());
        if (GUILayout.Button("Open results folder")) Try(() =>
        {
            Directory.CreateDirectory(ArenaExperimentStore.Root);
            Application.OpenURL(new Uri(ArenaExperimentStore.Root + Path.DirectorySeparatorChar).AbsoluteUri);
        });
        GUILayout.EndHorizontal();
        tab = GUILayout.Toolbar(tab, new[] { "New experiment", "Results & reasoning", "Project plan" });
        scroll = GUILayout.BeginScrollView(scroll);
        switch (tab)
        {
            case 0: DrawDraft(play); break;
            case 1: DrawResults(); break;
            case 2: DrawPlan(); break;
        }
        GUILayout.EndScrollView();
        GUILayout.Label(status, new GUIStyle(GUI.skin.label) { wordWrap = true });
        GUILayout.EndArea();
    }

    private void DrawDraft(Action<bool> play)
    {
        GUILayout.Label("Training uses fixed presets below, plus your seed, code label and selected arena count.");
        GUILayout.Label("Training Python executable (existing adaptive-arena environment)");
        string python = GUILayout.TextField(ArenaSelfPlaySession.PythonPath);
        if (python != ArenaSelfPlaySession.PythonPath) ArenaSelfPlaySession.PythonPath = python;
        GUILayout.Label("Visible attack cues: matched fresh500k self-play runs, 16 arenas, seed4113. Existing checkpoints preserved.",Wrapped());
        GUI.enabled=!ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy && !ArenaLearningInterfaceChecks.Busy;
        foreach(bool cues in new[]{false,true})
            if(GUILayout.Button(cues?"Train visible attack cues (39 inputs, 500k, 16 arenas)":"Train existing-input control (35 inputs, 500k, 16 arenas)")) Try(()=> {
                string id=ArenaSelfPlaySession.StartCueScreen(draft,cues);
                Refresh();Select(id);tab=1;status="Starting fresh observation comparison; previous models preserved.";
            });
        GUILayout.Label("Coordinate comparison: two fresh 500k-step runs, 16 arenas, seed 4109. Same rewards and PPO; only observations/movement coordinates differ. Existing models remain unchanged.",Wrapped());
        GUI.enabled=!ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy && !ArenaLearningInterfaceChecks.Busy;
        foreach(bool relative in new[]{false,true})
            if(GUILayout.Button(relative?"Train opponent-relative frame (500k steps, 16 arenas)":"Train world-frame control (500k steps, 16 arenas)")) Try(()=> {
                string id=ArenaSelfPlaySession.StartFrameScreen(draft,relative);
                Refresh();Select(id);tab=1;status="Starting fresh coordinate comparison; previous models preserved.";
            });
        GUI.enabled=true;
        GUILayout.Label("Simultaneous arenas for baseline / throughput tests (each has two fighters)");
        arenaChoice = GUILayout.Toolbar(arenaChoice, new[] { "1 arena", "4 arenas", "8 arenas", "16 arenas" });
        draft.parallelArenas = new[] { 1, 4, 8, 16 }[arenaChoice];
        GUILayout.BeginHorizontal();
        GUILayout.Label("Algorithm proposal", GUILayout.Width(155));
        draft.algorithm = GUILayout.TextField(draft.algorithm);
        GUILayout.EndHorizontal();
        GUILayout.Label("Hypothesis: what change are you testing and what do you expect?");
        draft.hypothesis = GUILayout.TextArea(draft.hypothesis, GUILayout.MinHeight(38));
        GUILayout.Label("Code revision / build label (record this before a real experiment)");
        draft.codeRevision = GUILayout.TextField(draft.codeRevision);
        GUILayout.BeginHorizontal();
        GUILayout.BeginVertical();
        draft.seed = IntField("Seed", draft.seed);
        draft.targetSteps = IntField("Target steps", draft.targetSteps);
        draft.learningRate = FloatField("Learning rate", draft.learningRate);
        draft.batchSize = IntField("Batch size", draft.batchSize);
        draft.bufferSize = IntField("Buffer size", draft.bufferSize);
        draft.hiddenUnits = IntField("Hidden units", draft.hiddenUnits);
        draft.layers = IntField("Network layers", draft.layers);
        draft.trainingEpisodeSeconds = FloatField("Training episode seconds", draft.trainingEpisodeSeconds);
        draft.evaluationMatches = IntField("Evaluation matches", draft.evaluationMatches);
        GUILayout.EndVertical();
        GUILayout.BeginVertical();
        draft.winReward = FloatField("Win", draft.winReward);
        draft.lossReward = FloatField("Loss", draft.lossReward);
        draft.timeoutReward = FloatField("Both lose on timeout", draft.timeoutReward);
        draft.damageDealtReward = FloatField("Per HP dealt", draft.damageDealtReward);
        draft.damageTakenReward = FloatField("Per HP taken", draft.damageTakenReward);
        draft.healedReward = FloatField("Per HP healed", draft.healedReward);
        draft.dodgeReward = FloatField("Per attack dodged", draft.dodgeReward);
        draft.facingReward = FloatField("Facing bonus / decision", draft.facingReward);
        GUILayout.Label("Defaults are experimental starting values, not an optimal reward recommendation.", Wrapped());
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Save experiment plan")) Try(() =>
        {
            draft.mode = "planned-experiment";
            string id = ArenaExperimentStore.Create(draft); Refresh(); Select(id);
            status = "Saved plan. No trainer started.";
        });
        GUI.enabled = !ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy;
        if (GUILayout.Button("Record practice vs Baseline Bot")) Try(() =>
        {
            draft.mode = "gameplay-recording";
            ArenaExperimentStore.Create(draft);
            play(true);
        });
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        GUILayout.Label("Smoke: PPO, 1 arena / 2 agents, 10,000 steps, 15s episodes, 64x2 network, LR .0003, batch 128, buffer 1024. Rewards +1 win / -1 loss / -1 timeout, no shaping. Uses your seed and code label.", Wrapped());
        GUI.enabled = !ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy && Application.isEditor;
        if (GUILayout.Button("Start 10k-step self-play smoke test")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartSmoke(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting self-play automatically. No scene switch or second Play click needed.";
        });
        GUILayout.Label($"Baseline: fresh 500,000 TOTAL steps shared across {draft.parallelArenas} arenas. Same rewards, network and 15s episodes. Reports every 5,000; checkpoints every 50,000. Team-switch interval scales with arena count so rounds can finish.", Wrapped());
        if (GUILayout.Button("Start 500k-step terminal-reward baseline")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartBaseline(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting a fresh terminal-only baseline. No reward shaping applied.";
        });
        GUILayout.Label("Angle experiment: fresh 500k steps, seed 4107, ONE arena to match the original reference. Only starting geometry varies; rewards and PPO stay unchanged.", Wrapped());
        if (GUILayout.Button("Start 500k-step varied-angle experiment (1 arena)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartAngles(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh varied-angle experiment; original run preserved.";
        });
        GUILayout.Label("Damage experiment: fresh 500k TOTAL steps, seed 4107, 16 arenas, varied angles; +.003 per HP dealt / -.003 per HP taken. No other shaping.", Wrapped());
        if (GUILayout.Button("Start 500k-step damage-reward experiment (16 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartDamage(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh damage-reward experiment.";
        });
        GUILayout.Label("Long damage experiment: fresh 2,000,000 TOTAL steps, 16 arenas; same rewards, seed and varied starts. Retains checkpoints for 500k / 1M / 2M evaluation.", Wrapped());
        if (GUILayout.Button("Start 2M-step damage-reward experiment (16 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartLongDamage(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh 2M-step run. Earlier experiments preserved.";
        });
        GUILayout.Label("Larger batch experiment: fresh 2M total steps, 16 arenas, batch 512 / buffer 8192. Same damage rewards, seed, starts and network as the prior 2M run.", Wrapped());
        if (GUILayout.Button("Start 2M-step larger-batch experiment (512 / 8192, 16 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartLargerBatch(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh larger-batch comparison; previous models preserved.";
        });
        GUILayout.Label("Overnight research preset: fresh 20M TOTAL steps, 16 arenas, PPO 256x2, batch 1024 / buffer 20480, LR .0002, gamma .999, rollout 512, 30s rounds. Same damage rewards; pure self-play. Saves every 1M. Joint setup experiment, not a guaranteed optimum.", Wrapped());
        if (GUILayout.Button("Start overnight PPO (20M steps, 16 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartOvernight(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh overnight run. Keep Unity in Play Mode; Stop Training saves an early export.";
        });
        GUILayout.Label("Fast matched reward screen: two fresh 500k-step runs, 16 arenas. Same settings; control has -.003/HP taken, comparison has ZERO. Damage dealt +.003/HP; terminal +1/-1/-1.", Wrapped());
        if (GUILayout.Button("Quick control: damage dealt + taken (500k steps, 16 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartQuickControl(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh 500k-step control. Evaluate before comparing with the treatment.";
        });
        if (GUILayout.Button("Quick comparison: damage dealt only (500k steps, 16 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartNoTakenPenalty(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh 500k-step comparison; previous models preserved.";
        });
        GUILayout.Label("Next matched screen: run a fresh quick control above, then 10x damage below. Same 500k steps / 16 arenas; only damage shaping changes to +.03/-.03 per HP. Evaluate both final models against Baseline Bot (200 matches).", Wrapped());
        if (GUILayout.Button("Quick comparison: 10x damage shaping (500k steps, 16 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartStrongDamage(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh damage-scale comparison; evaluate final model against matched control.";
        });
        GUILayout.Label("Combined rewards: win +1, loss -1, timeout -.1 each; damage dealt +.003/HP, successful dodge +.02, facing up to +.001/second (cap .03/round), no damage-taken or heal reward.", Wrapped());
        if (GUILayout.Button("Quick experiment: damage + dodge + facing (500k steps, 16 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartCombined(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting fresh combined-reward experiment. Evaluate final checkpoint against Baseline Bot.";
        });
        GUILayout.Label("Miss-penalty comparison: same combined rewards, plus -.005 once per completed aim/range miss. No penalty for canceled or invulnerability-blocked attacks. Run a fresh combined-reward control for comparison.", Wrapped());
        if (GUILayout.Button("Quick experiment: combined rewards + miss penalty (500k steps, 16 arenas)")) Try(() =>
        {
            string id=ArenaSelfPlaySession.StartMissPenalty(draft);
            Refresh(); Select(id); tab=1;
            status="Starting fresh miss-penalty experiment. Watch for reduced attacking; evaluate final checkpoint in both action modes.";
        });
        GUILayout.Label("New control setup: turning-speed aim, close starts and approach/near-facing guidance. Fresh three-output model; previous models retain their original controls.", Wrapped());
        if (GUILayout.Button("Train turning-speed aim: close self-play (500k steps, 16 arenas)")) Try(() =>
        {
            string id=ArenaSelfPlaySession.StartTurnClose(draft);
            Refresh(); Select(id); tab=1;
            status="Starting fresh turning-speed close-start self-play; previous checkpoints preserved.";
        });
        GUILayout.Label("Pipeline audit: short 50k-step / 4-arena diagnostic. Checks Unity/Python transport, PPO updates and frozen-opponent behavior; not a combat-performance experiment.", Wrapped());
        if (GUILayout.Button("Run Python training pipeline audit (50k steps, 4 arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartPipelineAudit(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting instrumented pipeline audit. Report appears after completion.";
        });
        GUILayout.Label("Throughput test: 100,000 TOTAL steps at the selected arena count. Run separately at 1, 4, 8 and 16 to compare overall steps/second; no speedup is assumed.", Wrapped());
        if (GUILayout.Button("Start 100k-step throughput test (" + draft.parallelArenas + " arenas)")) Try(() =>
        {
            string id = ArenaSelfPlaySession.StartThroughput(draft);
            Refresh(); Select(id); tab = 1;
            status = "Starting a fresh throughput test. Record the rate before choosing an arena count.";
        });
        GUI.enabled = true;
        GUILayout.Label("Smoke always uses 1 arena; baseline and throughput use your selection. Other draft parameters and resume are not connected yet.");
    }

    private void DrawResults()
    {
        if (ids.Length == 0) { GUILayout.Label("No experiments yet. Save a plan or record a practice fight."); return; }
        listScroll = GUILayout.BeginScrollView(listScroll, GUILayout.Height(80));
        foreach (string id in ids)
            if (GUILayout.Button((selected?.id == id ? "● " : "") + id)) Try(() => Select(id));
        GUILayout.EndScrollView();
        if (selected == null) return;
        GUILayout.Label(selected.mode + " | algorithm proposal: " + selected.algorithm + " | checkpoint: " + selected.checkpoint);
        DrawEvaluation();
        if (selected.mode == "self-play-smoke" || selected.mode == "self-play-terminal-baseline" || selected.mode == "self-play-throughput" || selected.mode == "self-play-varied-angles" || selected.mode == "self-play-damage-rewards")
        {
            if (Event.current.type==EventType.Layout && Time.realtimeSinceStartup >= nextResultsPoll)
            {
                nextResultsPoll = Time.realtimeSinceStartup + 1f;
                Try(() =>
                {
                    resultStatus = ArenaExperimentStore.ReadTrainingStatus(selected.id);
                    resultEpisodes = ArenaExperimentStore.ReadLines<ArenaTrainingEpisode>(selected.id, "episodes.jsonl");
                    metrics = ArenaExperimentStore.ReadLines<ArenaMetric>(selected.id, "metrics.jsonl");
                    string path = Path.Combine(ArenaExperimentStore.RunPath(selected.id), "unity-error.txt");
                    resultUnityError = File.Exists(path) ? File.ReadAllText(path) : "";
                });
            }
            GUILayout.Label($"Trainer: {resultStatus.state} | {resultStatus.steps:N0} steps | {resultEpisodes.Length} completed episodes");
            GUILayout.Label(resultStatus.message, Wrapped());
            float rate = resultStatus.elapsedSeconds > 0f ? resultStatus.steps / resultStatus.elapsedSeconds : 0f;
            GUILayout.Label($"Arenas: {selected.parallelArenas} | Overall steps/s: {rate:F1} | Elapsed: {resultStatus.elapsedSeconds / 60f:F1} min (includes startup)");
            GUILayout.Label("Checkpoint: " + (string.IsNullOrEmpty(resultStatus.checkpoint) ? "Not exported yet" : resultStatus.checkpoint), Wrapped());
            if (resultEpisodes.Length > 0)
            {
                GUILayout.Label($"Timeouts: {resultEpisodes.Count(e => e.outcome == "TimeoutBothLose")} | Hits: {resultEpisodes.Sum(e => e.team0Hits + e.team1Hits)} | Last outcome: {resultEpisodes[resultEpisodes.Length - 1].outcome}");
                GUILayout.Label("Episodes per arena: " + string.Join("   ", resultEpisodes.GroupBy(e => e.arenaIndex)
                    .OrderBy(g => g.Key).Select(g => g.Key + ": " + g.Count())), Wrapped());
            }
            if (!string.IsNullOrEmpty(resultStatus.error)) GUILayout.Label(resultStatus.error, Wrapped());
            if (!string.IsNullOrEmpty(resultUnityError)) GUILayout.Label(resultUnityError, Wrapped());
        }
        GUILayout.Label("Hypothesis: " + selected.hypothesis, Wrapped());
        var completed = matches.Where(m => m.status == "completed").ToArray();
        GUILayout.Label($"Completed: {completed.Length}   Aborted/errors: {matches.Length - completed.Length}");
        foreach (var group in completed.GroupBy(m => m.opponent))
        {
            var recent = group.Skip(Math.Max(0, group.Count() - 10)).ToArray();
            GUILayout.Label($"{group.Key} (scripted): human wins {group.Count(m => m.humanWin)}, bot wins {group.Count(m => m.opponentWin)}, " +
                $"double KO {group.Count(m => m.outcome == "DoubleKnockout")}");
            GUILayout.Label($"Mean damage (human / bot): {group.Average(m => m.human.damageDealt):F1} / {group.Average(m => m.bot.damageDealt):F1}   " +
                $"HP left: {group.Average(m => m.humanHp):F1} / {group.Average(m => m.opponentHp):F1}");
            GUILayout.Label($"Last {recent.Length}: {recent.Count(m => m.opponentWin)} scripted-bot wins. This is not a learned-model adaptation result.", Wrapped());
        }
        if (completed.Length > 0)
        {
            GUILayout.Label("Recent matches: remaining HP   ■ human   ■ bot");
            Rect area = GUILayoutUtility.GetRect(700, 85);
            var recent = completed.Skip(Math.Max(0, completed.Length - 20)).ToArray();
            float width = area.width / recent.Length;
            for (int i = 0; i < recent.Length; i++)
            {
                float human = 65f * recent[i].humanHp / Math.Max(1, recent[i].humanMaxHp);
                float bot = 65f * recent[i].opponentHp / Math.Max(1, recent[i].opponentMaxHp);
                Paint(new Rect(area.x + i * width, area.y + 65 - human, width * .4f, human), new Color(.3f, .85f, .75f));
                Paint(new Rect(area.x + i * width + width * .45f, area.y + 65 - bot, width * .4f, bot), new Color(.95f, .45f, .4f));
            }
        }
        DrawMetrics();
        GUILayout.Label("Reasoning: choice, expected benefit, alternative, and fair comparison");
        reasoning = GUILayout.TextArea(reasoning, GUILayout.MinHeight(70));
        GUILayout.Label("Reviewed conclusion: evidence and limitations (leave blank until supported)");
        conclusion = GUILayout.TextArea(conclusion, GUILayout.MinHeight(70));
        if (GUILayout.Button("Save reasoning and conclusion")) Try(() =>
        {
            ArenaExperimentStore.SaveNotes(selected.id, reasoning, conclusion);
            status = "Notes saved. Export the master notebook to include them.";
        });
        GUILayout.Label("Recorded settings (immutable; create a new plan for changes)");
        GUILayout.TextArea(JsonUtility.ToJson(selected, true));
    }

    private void DrawMetrics()
    {
        var names = metrics.Select(m => m.metric).Distinct().OrderBy(n => n).ToArray();
        if (names.Length == 0) { GUILayout.Label("No training metrics recorded. No learning curve available yet."); return; }
        if (!names.Contains(selectedMetric)) selectedMetric = names[0];
        foreach (string name in names)
            if (GUILayout.Button(name)) selectedMetric = name;
        var points = metrics.Where(m => m.metric == selectedMetric && !float.IsNaN(m.value) && !float.IsInfinity(m.value))
            .OrderBy(m => m.step).ToArray();
        if (points.Length == 0) return;
        GUILayout.Label($"{selectedMetric}: {points[points.Length - 1].value:G4} at step {points[points.Length - 1].step}");
        Rect area = GUILayoutUtility.GetRect(700, 120);
        float min = points.Min(p => p.value), max = points.Max(p => p.value);
        GUILayout.Label($"Range {min:G4} to {max:G4}; steps {points[0].step} to {points[points.Length - 1].step}. Raw values.");
        for (int i = 0; i < points.Length; i++)
        {
            float x = area.x + (points[i].step - points[0].step) / (float)Math.Max(1, points[points.Length - 1].step - points[0].step) * (area.width - 4);
            float y = area.y + 110 - (points[i].value - min) / Math.Max(.000001f, max - min) * 105;
            Paint(new Rect(x, y, 3, 3), new Color(.3f, .85f, .75f));
        }
    }

    private static void DrawPlan()
    {
        GUILayout.Label("1. Recording and research foundation (implemented)");
        GUILayout.Label("2. Validate observations, actions and reset behavior; select compatible learning methods.");
        GUILayout.Label("3. Minimal self-play smoke test (connected); verify before reward / parameter experiments.");
        GUILayout.Label("4. Final evaluation: 90% wins over 200 matches, varied starts and both sides.");
        GUILayout.Label("5. Player adaptation: record every fight; update only after AI loss; no more self-play.");
        GUILayout.Label("Human matches are untimed. Double knockouts count as wins for both. Training timeouts will penalize both sides. No baseline gate after player updates.", Wrapped());
        GUILayout.Label("The notebook preserves hypotheses, settings, metrics, notes, failed/aborted records and limitations. It cannot invent evidence or establish that a configuration is universally optimal.", Wrapped());
    }

    private void DrawLive()
    {
        if (layoutEvaluationBusy)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Frozen-model evaluation: {ArenaEvaluationSession.Completed} / 200 matches | Learning OFF");
            if (GUILayout.Button("Stop evaluation", GUILayout.Width(125))) ArenaEvaluationSession.Stop();
            GUILayout.EndHorizontal();
            return;
        }
        if (!layoutTrainingBusy) return;
        if (Event.current.type==EventType.Layout && Time.realtimeSinceStartup >= nextLivePoll)
        {
            nextLivePoll = Time.realtimeSinceStartup + 1f;
            Try(() =>
            {
                live = ArenaExperimentStore.ReadTrainingStatus(ArenaSelfPlaySession.RunId);
                liveEpisodes = ArenaExperimentStore.ReadLines<ArenaTrainingEpisode>(ArenaSelfPlaySession.RunId, "episodes.jsonl").Length;
            });
        }
        GUILayout.BeginHorizontal();
        GUILayout.Label($"{live.state}: {live.steps:N0} / {ArenaSelfPlaySession.TargetSteps:N0} TOTAL steps | Episodes {liveEpisodes} | Arenas {ArenaSelfPlaySession.LoadedArenaCount}/{ArenaSelfPlaySession.ArenaCount}");
        if (GUILayout.Button("Stop & save", GUILayout.Width(110))) ArenaSelfPlaySession.Stop();
        GUILayout.EndHorizontal();
        GUILayout.Label(live.message, Wrapped());
    }

    private void Refresh()
    {
        ids = ArenaExperimentStore.RunIds();
        if (ids.Length > 0) Select(ids.Contains(selected?.id) ? selected.id : ids[0]);
        else { selected = null; matches = Array.Empty<ArenaMatchRecord>(); metrics = Array.Empty<ArenaMetric>(); }
        status = "Results refreshed.";
    }

    private void Select(string id)
    {
        selected = null;
        var settings = ArenaExperimentStore.Load(id);
        var records = ArenaExperimentStore.ReadLines<ArenaMatchRecord>(id, "matches.jsonl");
        var values = ArenaExperimentStore.ReadLines<ArenaMetric>(id, "metrics.jsonl");
        selected = settings; matches = records; metrics = values;
        evaluationCheckpoint = ArenaExperimentStore.ReadTrainingStatus(id).checkpoint ?? "";
        evaluations = ArenaEvaluationStore.ReadAll(id); nextEvaluationPoll = 0f;
        nextResultsPoll = 0f;
        resultStatus = new ArenaTrainingStatus(); resultEpisodes = Array.Empty<ArenaTrainingEpisode>(); resultUnityError = "";
        reasoning = selected.reasoning ?? ""; conclusion = selected.conclusion ?? "";
    }

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException || error is InvalidOperationException)
        { status = "Could not complete action: " + error.Message; }
    }

    private void DrawEvaluation()
    {
        GUILayout.Space(8);
        if(selected.aimControl=="turn-rate-v1")
        {
            GUI.enabled=!ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy;
            if(GUILayout.Button("Continue this turning model: wider starts (+500k steps, 16 arenas)")) Try(() =>
            {
                string id=ArenaSelfPlaySession.StartTurnWide(selected);
                Refresh(); Select(id); tab=1;
                status="Continuing from frozen parent weights with wider starts; original model preserved.";
            });
            GUI.enabled=true;
        }
        GUI.enabled=!ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy && !ArenaLearningInterfaceChecks.Busy && (selected.trainingProfile==ArenaOvernightPreset.CueControlProfile || selected.trainingProfile==ArenaOvernightPreset.CueTreatmentProfile);
        if(GUILayout.Button("Continue selected attack-cue candidate to 2M total steps (16 arenas)")) Try(()=> {
            string id=ArenaSelfPlaySession.ExtendCueScreen(selected); Refresh();Select(id);status="Resuming copied candidate to2M total steps; original preserved.";
        });
        GUI.enabled=true;
        GUI.enabled=!ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy && !ArenaLearningInterfaceChecks.Busy && selected.trainingProfile=="quick-ppo-cue-extended-v2" && selected.targetSteps==2000000;
        if(GUILayout.Button("Continue selected 2M attack-cue model to 5M total steps (16 arenas)")) Try(()=> {
            string id=ArenaSelfPlaySession.ExtendCueToFiveMillion(selected);Refresh();Select(id);status="Continuing copied model to5M total steps; 2M reference preserved.";
        });
        GUI.enabled=true;
        GUILayout.Label("FROZEN MODEL EVALUATION", new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold });
        GUILayout.Label("Validation: 200 matches, 100 paired starts with sides swapped, 60s cap, deterministic inference, 16 isolated arenas. No learning.", Wrapped());
        GUILayout.Label("Checkpoint from this experiment (defaults to final export)");
        evaluationCheckpoint = GUILayout.TextField(evaluationCheckpoint);
        if(selected.aimControl=="turn-rate-v1")
        {
            GUI.enabled=!ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy;
            GUILayout.Label("Learning-rate comparison training seed (use the same value for both rates)");
            comparisonSeed=GUILayout.TextField(comparisonSeed);
            foreach(bool lower in new[]{false,true})
                if(GUILayout.Button(lower ? "Learning-rate comparison: 0.00005 (250k steps, 16 arenas)" : "Learning-rate comparison: 0.0002 control (250k steps, 16 arenas)")) Try(() =>
                {
                    if(!int.TryParse(comparisonSeed,out int seed) || seed<0) throw new ArgumentException("Enter a nonnegative training seed.");
                    string id=ArenaSelfPlaySession.StartRateScreen(selected,evaluationCheckpoint,lower,seed);
                    Refresh(); Select(id); tab=1; status="Matched continuation started from the selected numbered checkpoint; source preserved.";
                });
            GUI.enabled=true;
        }
        GUI.enabled = Application.isEditor && !ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy && File.Exists(evaluationCheckpoint);
        foreach(bool penalty in new[]{false,true})
            if(GUILayout.Button(penalty?"Attack-distance study: range-miss penalty (250k steps, 16 arenas)":"Attack-distance study: unchanged control (250k steps, 16 arenas)")) Try(()=> {
                string id=ArenaSelfPlaySession.StartRangeScreen(selected,evaluationCheckpoint,penalty);
                Refresh(); Select(id); tab=1; status="Matched attack-distance continuation started; parent checkpoint preserved.";
            });
        foreach(bool treatment in new[]{false,true})
            if(GUILayout.Button(treatment?"Approach-depth study: closer target (250k steps, 16 arenas)":"Approach-depth study: unchanged control (250k steps, 16 arenas)")) Try(()=> {
                string id=ArenaSelfPlaySession.StartDepthScreen(selected,evaluationCheckpoint,treatment);
                Refresh(); Select(id); tab=1; status="Matched approach-depth continuation started; parent preserved.";
            });
        if(GUILayout.Button("Measure dodge responses: unchanged self-play diagnostic (100k steps, 16 arenas)")) Try(()=> {
            string id=ArenaSelfPlaySession.StartDodgeAudit(selected,evaluationCheckpoint);
            Refresh(); Select(id); tab=1; status="Dodge-response diagnostic started; rewards and parent unchanged.";
        });
        GUI.enabled=true;
        GUILayout.BeginHorizontal();
#if UNITY_EDITOR
        if (GUILayout.Button("Choose checkpoint"))
        {
            string choice = UnityEditor.EditorUtility.OpenFilePanel("Choose ONNX checkpoint from selected experiment",
                ArenaExperimentStore.RunPath(selected.id), "onnx");
            if (!string.IsNullOrEmpty(choice)) evaluationCheckpoint = choice;
        }
#endif
        GUILayout.Label("Validation seed", GUILayout.Width(100));
        evaluationSeed = GUILayout.TextField(evaluationSeed, GUILayout.Width(95));
        GUILayout.EndHorizontal();
        GUI.enabled = Application.isEditor && !ArenaSelfPlaySession.Busy && !ArenaEvaluationSession.Busy && File.Exists(evaluationCheckpoint);
        if (GUILayout.Button("Evaluate selected checkpoint vs Baseline Bot (200 matches)")) Try(() =>
        {
            if (!int.TryParse(evaluationSeed, out int seed) || seed < 0) throw new ArgumentException("Enter a nonnegative evaluation seed.");
            ArenaEvaluationSession.StartEvaluation(selected.id, evaluationCheckpoint, seed);
            nextEvaluationPoll = 0;
            status = "Evaluation requested. Results will appear here; no weights are updated.";
        });
        GUILayout.Label("Easier diagnostics: same checkpoint and 200 paired scenarios; no learning. These do not count toward the Baseline Bot target.", Wrapped());
        foreach (string opponentMode in new[] { "stationary", "approaching" })
        {
            foreach (bool sampled in new[] { false, true })
            {
                string label = sampled ? "Sampled actions vs " : "Diagnose vs ";
                if (GUILayout.Button(label + ArenaEvaluationRules.OpponentName(opponentMode) + " (200 matches)")) Try(() =>
                {
                    if (!int.TryParse(evaluationSeed, out int seed) || seed < 0) throw new ArgumentException("Enter a nonnegative evaluation seed.");
                    ArenaEvaluationSession.StartEvaluation(selected.id, evaluationCheckpoint, seed, sampled: sampled, opponentMode: opponentMode);
                    nextEvaluationPoll = 0;
                    status = "Frozen opponent diagnostic requested; " + (sampled ? "sampled" : "deterministic") + " actions, no learning.";
                });
            }
        }
        if (GUILayout.Button("Evaluate sampled actions vs Baseline Bot (200 diagnostic matches)")) Try(() =>
        {
            if (!int.TryParse(evaluationSeed, out int seed) || seed < 0) throw new ArgumentException("Enter a nonnegative evaluation seed.");
            ArenaEvaluationSession.StartEvaluation(selected.id, evaluationCheckpoint, seed, false, true);
            nextEvaluationPoll = 0;
            status = "Sampled-action diagnostic requested; same frozen policy and scenarios, no learning.";
        });
        if (GUILayout.Button("Inspect deterministic attack aim and cancellations vs Baseline Bot (200 matches)")) Try(() =>
        {
            if (!int.TryParse(evaluationSeed, out int seed) || seed < 0) throw new ArgumentException("Enter a nonnegative evaluation seed.");
            ArenaEvaluationSession.StartEvaluation(selected.id,evaluationCheckpoint,seed,traceAttacks:true);
            nextEvaluationPoll=0;
            status="Recording deterministic movement, selected commands and strike outcomes; no learning.";
        });
        if (GUILayout.Button("Test mirrored right-start controls vs Baseline Bot (200 diagnostic matches)")) Try(() =>
        {
            if (!int.TryParse(evaluationSeed, out int seed) || seed < 0) throw new ArgumentException("Enter a nonnegative evaluation seed.");
            ArenaEvaluationSession.StartEvaluation(selected.id,evaluationCheckpoint,seed,traceAttacks:true,reflectRightStarts:true);
            nextEvaluationPoll=0;
            status="Separate reflected-input/action diagnostic; fixed per match, same weights, no learning.";
        });
        if (GUILayout.Button("Inspect sampled attack aim and cancellations vs Baseline Bot (200 matches)")) Try(() =>
        {
            if (!int.TryParse(evaluationSeed, out int seed) || seed < 0) throw new ArgumentException("Enter a nonnegative evaluation seed.");
            ArenaEvaluationSession.StartEvaluation(selected.id,evaluationCheckpoint,seed,sampled:true,traceAttacks:true);
            nextEvaluationPoll=0;
            status="Recording attack starts, strike geometry and exact cancellation reasons; no learning.";
        });
        if (GUILayout.Button("Test sampled 10 decisions/sec vs Baseline Bot (200 traced matches)")) Try(() =>
        {
            if (!int.TryParse(evaluationSeed, out int seed) || seed < 0) throw new ArgumentException("Enter a nonnegative evaluation seed.");
            ArenaEvaluationSession.StartEvaluation(selected.id,evaluationCheckpoint,seed,sampled:true,traceAttacks:true,decisionPeriod:5);
            nextEvaluationPoll=0;
            status="Testing held policy commands for five physics ticks; no training or player control changes.";
        });
        if (GUILayout.Button("Watch frozen model: 4 diagnostic matches (normal speed)")) Try(() =>
        {
            if (!int.TryParse(evaluationSeed, out int seed) || seed < 0) throw new ArgumentException("Enter a nonnegative evaluation seed.");
            ArenaEvaluationSession.StartEvaluation(selected.id, evaluationCheckpoint, seed, true);
            nextEvaluationPoll = 0;
        });
        GUI.enabled = true;
        if (Event.current.type==EventType.Layout && Time.realtimeSinceStartup >= nextEvaluationPoll)
        {
            nextEvaluationPoll = Time.realtimeSinceStartup + 1f;
            Try(() => evaluations = ArenaEvaluationStore.ReadAll(selected.id));
        }
        foreach (var evaluation in evaluations)
        {
            var p = evaluation.protocol; var s = evaluation.summary;
            GUILayout.Label(p.opponent + " | " + p.evaluationId + " | " + s.state + " | " + s.completedMatches + " / " + p.matchCount + " matches");
            GUILayout.Label(Path.GetFileName(p.sourceCheckpoint) + " | fingerprint " + p.checkpointSha256.Substring(0, Math.Min(12, p.checkpointSha256.Length)) +
                " | " + p.inference + " | transform " + (p.policyTransform??"none") + " | decision ticks " + Math.Max(1,p.decisionPeriod) + " | purpose " + p.purpose + " | inference seed " + p.inferenceSeed + " | seed " + p.seed + " | cap " + p.matchLimitSeconds + "s", Wrapped());
            GUILayout.Label($"Clean wins {s.cleanWins} | Opponent wins {s.baselineWins} | Double KO {s.doubleKnockouts} | Timeouts {s.timeouts}");
            GUILayout.Label($"Model game-rule win rate {s.gameWinRate:P1} (double KO included) | Clean win rate {s.cleanWinRate:P1}", Wrapped());
            GUILayout.Label($"Mean damage (model / bot): {s.meanPolicyDamage:F1} / {s.meanBaselineDamage:F1} | HP remaining: {s.meanPolicyHp:F1} / {s.meanBaselineHp:F1}");
            GUILayout.Label($"Mean match duration: {s.meanSeconds:F1}s");
            var diagnostics = evaluation.matches.Where(m => m.actionDiagnostics != null && m.actionDiagnostics.ticks > 0).ToArray();
            if (diagnostics.Length > 0)
            {
                double ticks = diagnostics.Sum(m => (double)m.actionDiagnostics.ticks);
                double Percent(Func<ArenaPolicyDiagnostics, int> value) => diagnostics.Sum(m => (double)value(m.actionDiagnostics)) * 100 / ticks;
                GUILayout.Label($"Held commands: idle {Percent(d=>d.idleTicks):F1}% | light {Percent(d=>d.lightTicks):F1}% | heavy {Percent(d=>d.heavyTicks):F1}% | dodge {Percent(d=>d.dodgeTicks):F1}% | heal {Percent(d=>d.healTicks):F1}%", Wrapped());
                GUILayout.Label($"Movement toward {Percent(d=>d.towardTicks):F1}% / away {Percent(d=>d.awayTicks):F1}% | within max attack reach {Percent(d=>d.inReachTicks):F1}% | facing within 30 degrees {Percent(d=>d.facingTicks):F1}% | near wall {Percent(d=>d.nearWallTicks):F1}%", Wrapped());
                GUILayout.Label("Percentages sample physics ticks, not accepted actions; movement categories can include strafing. Attack reach alone does not establish a valid hit.", Wrapped());
            }
            var dodgeRows=evaluation.matches.Where(m=>m.dodgeDiagnosticsRecorded && m.policyDodge!=null && m.baselineDodge!=null).ToArray();
            if(dodgeRows.Length>0) {
                foreach(bool baselineSide in new[]{false,true}) {
                    var ds=dodgeRows.Select(m=>baselineSide?m.baselineDodge:m.policyDodge).ToArray();
                    GUILayout.Label((baselineSide?"Baseline":"Model")+" accepted dodges "+ds.Sum(d=>d.dodges)+" | during imminent threat "+ds.Sum(d=>d.reactiveDodges)+" | invulnerability blocks "+ds.Sum(d=>d.invulnerableBlocks),Wrapped());
                    GUILayout.Label("Accepted light/heavy vs enemy dodge ready: "+ds.Sum(d=>d.lightReady)+" / "+ds.Sum(d=>d.heavyReady)+" | cooling: "+ds.Sum(d=>d.lightCooling)+" / "+ds.Sum(d=>d.heavyCooling),Wrapped());
                }
                GUILayout.Label("Threat means an in-cone, in-range incoming strike within .12s, not intent or guaranteed success. Dodge movement can evade without blocking a strike.",Wrapped());
            }
            if (!ArenaEvaluationRules.IsBenchmark(p)) GUILayout.Label("Diagnostic only; compare with the same checkpoint and scenario seed. No target claim.", Wrapped());
            else if (s.state == "completed") GUILayout.Label("Observed 90% target: " + (s.observedTargetMet ? "reached" : "not reached") + ". This is validation, not the final held-out test.", Wrapped());
            else GUILayout.Label("Partial result; complete all 200 matches before judging the target.", Wrapped());
            if (!string.IsNullOrEmpty(s.error)) GUILayout.Label(s.error, Wrapped());
            GUILayout.Space(8);
        }
        GUILayout.Label("Reserve a separate final test set. Reusing this validation set for tuning does not make it a final test.", Wrapped());
        GUILayout.Space(10);
    }

    // Keep partially typed values so editing 0.0003 or clearing a field is possible.
    private readonly System.Collections.Generic.Dictionary<string, string> edits = new System.Collections.Generic.Dictionary<string, string>();
    private string Field(string label, string initial)
    {
        if (!edits.TryGetValue(label, out string value)) value = initial;
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(165));
        value = GUILayout.TextField(value, GUILayout.MinWidth(80));
        GUILayout.EndHorizontal();
        edits[label] = value;
        return value;
    }
    private int IntField(string label, int value) => int.TryParse(Field(label, value.ToString(CultureInfo.InvariantCulture)), out int parsed) ? parsed : -1;
    private float FloatField(string label, float value) => float.TryParse(Field(label, value.ToString(CultureInfo.InvariantCulture)),
        NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ? parsed : float.NaN;
    private static GUIStyle Wrapped() => new GUIStyle(GUI.skin.label) { wordWrap = true };
    private static void Paint(Rect rect, Color color)
    {
        Color previous = GUI.color; GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = previous;
    }
}

