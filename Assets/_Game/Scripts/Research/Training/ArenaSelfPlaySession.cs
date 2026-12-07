using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.MLAgents;
using UnityEngine;
using UnityEngine.SceneManagement;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

public sealed class ArenaSelfPlaySession : MonoBehaviour
{
    private static ArenaSelfPlaySession current;
    public static bool Busy => current != null;
    public static string RunId => current == null ? null : current.settings.id;
    public static int TargetSteps => current == null ? 0 : current.settings.targetSteps;
    public static int ArenaCount => current == null ? 0 : current.settings.parallelArenas;
    public static int LoadedArenaCount => current == null ? 0 : current.trainingArenas.Count(a => a != null);
    private ArenaExperimentSettings settings;
    private Process process;
    private bool arenaRequested, cleaning;
    private float beganAt, nextPoll, stoppedAt = -1f;
    private readonly List<Scene> arenaScenes = new List<Scene>();
    private AsyncOperation loading;
    private float oldScale, oldFixedDelta;
    private int oldCaptureRate, oldTargetRate;
    private bool oldBackground;
    private float nextHeartbeat;
    private readonly List<ArenaSelfPlayArena> trainingArenas = new List<ArenaSelfPlayArena>();

    [Serializable]
    private sealed class Heartbeat
    {
        public string updatedUtc;
        public int simulationStep;
        public int requestedArenas, loadedArenas;
        public int[] arenaSteps;
        public int academyStep;
        public float simulationTime, timeScale;
        public bool focused, editorPaused, arenaLoaded, runInBackground;
        public bool automaticStepping;
    }
    public static string PythonPath
    {
        get => PlayerPrefs.GetString("Arena.TrainingPython", Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "anaconda3", "envs", "adaptive-arena", "python.exe"));
        set => PlayerPrefs.SetString("Arena.TrainingPython", value);
    }

    public static string StartPipelineAudit(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "pipeline-audit");
    public static string StartTurnWide(ArenaExperimentSettings source)
    {
        if(ArenaSelfPlayAgent.CountForSchema(source.observationSchema)!=35) throw new InvalidOperationException("Legacy continuation requires combat-v1 weights.");
        if(source.observationFrame==ArenaObservationFrame.Opponent) throw new InvalidOperationException("This legacy continuation requires world-frame weights; preserve opponent-frame models separately.");
        if(source.aimControl!="turn-rate-v1" || ArenaExperimentStore.ReadTrainingStatus(source.id).state!="completed")
            throw new InvalidOperationException("Select a completed turning-speed training run.");
        string checkpoint=Path.Combine(ArenaExperimentStore.RunPath(source.id),"trainer","checkpoint","ArenaDuel","checkpoint.pt");
        if(!File.Exists(checkpoint)) throw new FileNotFoundException("Missing compatible PyTorch checkpoint.");
        return StartTerminalRun(source,"quick-turn-wide");
    }
    public static string StartTurnClose(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "quick-turn-close");
    public static string ExtendCueToFiveMillion(ArenaExperimentSettings source) {
        if(source.targetSteps!=2000000 || source.trainingProfile!="quick-ppo-cue-extended-v2" || source.observationSchema!=ArenaSelfPlayAgent.AttackCueObservations || ArenaExperimentStore.ReadTrainingStatus(source.id).state!="completed")
            throw new InvalidOperationException("Select the completed 2M attack-cue candidate.");
        return StartTerminalRun(source,"cue-five-million");
    }
    public static string ExtendCueScreen(ArenaExperimentSettings source) {
        if(source.targetSteps!=500000 || (source.trainingProfile!=ArenaOvernightPreset.CueControlProfile && source.trainingProfile!=ArenaOvernightPreset.CueTreatmentProfile) || ArenaExperimentStore.ReadTrainingStatus(source.id).state!="completed")
            throw new InvalidOperationException("Select a completed 500k attack-cue comparison run.");
        return StartTerminalRun(source,"cue-extend");
    }
    public static string StartCueScreen(ArenaExperimentSettings proposal,bool cues)=>StartTerminalRun(proposal,cues?"cue-treatment":"cue-control");
    public static string StartFrameScreen(ArenaExperimentSettings proposal,bool relative)=>StartTerminalRun(proposal,relative?"frame-opponent":"frame-world");
    public static string StartRateScreen(ArenaExperimentSettings source, string onnxPath, bool lower, int seed = 4107)
        => StartCheckpointScreen(source,onnxPath,lower?"rate-low":"rate-control",seed);
    public static string StartDodgeAudit(ArenaExperimentSettings source,string onnxPath)
        => StartCheckpointScreen(source,onnxPath,"dodge-audit",4112);
    public static string StartDepthScreen(ArenaExperimentSettings source,string onnxPath,bool treatment)
        => StartCheckpointScreen(source,onnxPath,treatment?"depth-treatment":"depth-control",4111);
    public static string StartRangeScreen(ArenaExperimentSettings source,string onnxPath,bool penalty)
        => StartCheckpointScreen(source,onnxPath,penalty?"range-penalty":"range-control",4110);
    private static string StartCheckpointScreen(ArenaExperimentSettings source,string onnxPath,string preset,int seed)
    {
        if(ArenaSelfPlayAgent.CountForSchema(source.observationSchema)!=35) throw new InvalidOperationException("Legacy continuation requires combat-v1 weights.");
        if(source.observationFrame==ArenaObservationFrame.Opponent) throw new InvalidOperationException("The learning-rate screen requires world-frame weights.");
        if(seed<0) throw new ArgumentException("Enter a nonnegative training seed.");
        if(source.aimControl!="turn-rate-v1" || ArenaExperimentStore.ReadTrainingStatus(source.id).state!="completed")
            throw new InvalidOperationException("Select a completed turning-speed run and its intermediate checkpoint.");
        string folder=Path.GetFullPath(Path.Combine(ArenaExperimentStore.RunPath(source.id),"trainer","checkpoint","ArenaDuel"))+Path.DirectorySeparatorChar;
        string path=Path.GetFullPath(Path.ChangeExtension(onnxPath,".pt"));
        if(!string.Equals(Path.GetExtension(onnxPath),".onnx",StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetDirectoryName(path)+Path.DirectorySeparatorChar,folder,StringComparison.OrdinalIgnoreCase) || !File.Exists(onnxPath) || !File.Exists(path) ||
            !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),@"^ArenaDuel-\d+\.pt$"))
            throw new ArgumentException("Choose a saved numbered ONNX checkpoint inside this run; its matching PyTorch file is required.");
        var proposal=JsonUtility.FromJson<ArenaExperimentSettings>(JsonUtility.ToJson(source));
        proposal.initializeFromCheckpoint=Path.GetFileName(path);
        proposal.seed=seed;
        return StartTerminalRun(proposal,preset);
    }
    public static string StartMissPenalty(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "quick-miss-penalty");
    public static string StartCombined(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "quick-combined");
    public static string StartStrongDamage(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "quick-strong-damage");
    public static string StartQuickControl(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "quick-control");
    public static string StartNoTakenPenalty(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "quick-no-taken");
    public static string StartOvernight(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "overnight");
    public static string StartSmoke(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "smoke");
    public static string StartBaseline(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "baseline");
    public static string StartLargerBatch(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "damage-batch");
    public static string StartLongDamage(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "damage-long");
    public static string StartDamage(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "damage");
    public static string StartAngles(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "angles");
    public static string StartThroughput(ArenaExperimentSettings proposal) => StartTerminalRun(proposal, "throughput");

    private static string StartTerminalRun(ArenaExperimentSettings proposal, string preset)
    {
#if !UNITY_EDITOR
        throw new InvalidOperationException("This first training connection is supported in the Unity Editor.");
#else
        if (Busy || ArenaEvaluationSession.Busy || ArenaLearningInterfaceChecks.Busy) throw new InvalidOperationException("Stop the current training/evaluation session first.");
        if (preset != "smoke" && !new[] { 1, 4, 8, 16 }.Contains(proposal.parallelArenas))
            throw new ArgumentException("Choose 1, 4, 8 or 16 arenas for this parallel implementation.");
        if (SceneManager.GetSceneByName("Arena").isLoaded)
            throw new InvalidOperationException("Return to MainMenu before starting self-play.");
        if (!File.Exists(PythonPath)) throw new FileNotFoundException("Select the Python executable from your adaptive-arena environment.");
        string project = Path.GetDirectoryName(Application.dataPath);
        string script = Path.Combine(project, "training", "run_self_play.py");
        if (!File.Exists(script)) throw new FileNotFoundException("Missing training/run_self_play.py in the project.");
        var run = JsonUtility.FromJson<ArenaExperimentSettings>(JsonUtility.ToJson(proposal));
        bool damagePreset = preset == "damage" || preset == "damage-long" || preset == "damage-batch";
        run.mode = damagePreset ? "self-play-damage-rewards" : preset == "angles" ? "self-play-varied-angles" : preset == "baseline" ? "self-play-terminal-baseline" : preset == "throughput" ? "self-play-throughput" : "self-play-smoke";
        run.initializeFromRunId=""; run.initializeFromCheckpoint=""; run.aimControl="absolute-vector-v1"; run.observationFrame=ArenaObservationFrame.World; run.approachReward=0f; run.facingOnlyNear=false;
        run.rangeOnlyMissPenalty=false; run.approachTargetFraction=1f; run.observationSchema=ArenaSelfPlayAgent.LegacyObservations; run.resumeFromRunId="";
        run.trainingProfile = "legacy-presets";
        run.algorithm = "PPO";
        run.parallelArenas = damagePreset ? 16 : preset == "smoke" || preset == "angles" ? 1 : proposal.parallelArenas;
        run.startDistribution = preset == "angles" || damagePreset ? "uniform-angle-v1" : "horizontal-v1";
        if (preset == "angles" || damagePreset) run.seed = 4107;
        run.targetSteps = preset == "damage-long" || preset == "damage-batch" ? 2000000 : preset == "baseline" || preset == "angles" || damagePreset ? 500000 : preset == "throughput" ? 100000 : 10000;
        run.simulationBackend = "isolated-2d-scenes-v1";
        run.batchSize = 128; run.bufferSize = 1024; run.hiddenUnits = 64; run.layers = 2;
        if (preset == "damage-batch") { run.batchSize = 512; run.bufferSize = 8192; }
        run.learningRate = .0003f; run.trainingEpisodeSeconds = 15f;
        run.winReward = 1f; run.lossReward = -1f; run.timeoutReward = -1f;
        run.damageDealtReward = run.damageTakenReward = run.healedReward = run.dodgeReward = run.facingReward = run.missedSwingReward = 0f;
        if (damagePreset) { run.damageDealtReward = .003f; run.damageTakenReward = -.003f; }
        run.hypothesis = preset == "damage-batch"
            ? "Update-size experiment against 20261130-180334-c64c24c9: fresh 2M total steps, batch 512 / buffer 8192 instead of 128 / 1024. Same seed 4107, 16 arenas, varied starts, damage rewards, network and schedules. Evaluate checkpoints near 500k, 1M and 2M on validation seed 2027; test stability without assuming improvement."
            : preset == "damage-long"
            ? "Budget experiment: fresh 2M total steps with 16 arenas, seed 4107, same varied starts and damage rewards as 20261130-175116-69810a2c. Evaluate retained checkpoints near 500k, 1M and 2M on validation seed 2027. Linear schedules stretch to the new horizon, so the 500k checkpoint is not an exact replication of the shorter run."
            : damagePreset
            ? "Against varied-angle control 20261130-165337-aa9869ea: test +.003 per actual HP dealt and -.003 per HP taken with fresh 500k total steps, seed 4107, 16 arenas and varied starts. No other shaping. Arena count also differs from the one-arena control, so effects cannot be attributed to rewards alone."
            : preset == "angles"
            ? "Compared with reference 20261130-141715-b8cd3b87: vary only starting geometry (uniform angles); fresh 500k steps, seed 4107, one arena, unchanged terminal rewards and PPO configuration. Test side dependence with validation seed 2027."
            : preset == "throughput"
            ? "Throughput comparison: measure overall trainer steps/second at fixed 100,000 total steps; do not assume linear speedup."
            : preset == "baseline"
            ? "Terminal-only reference: test whether a longer training budget produces knockouts and more combat before adding shaping."
            : "Smoke test: verify self-play actions, terminal episodes, metrics and ONNX export; not a performance comparison.";
        if (preset == "overnight") ArenaOvernightPreset.Apply(run);
        if (preset == "quick-control" || preset == "quick-no-taken") ArenaOvernightPreset.ApplyQuick(run, preset == "quick-no-taken");
        if (preset == "quick-turn-wide") { ArenaOvernightPreset.ApplyTurnWide(run); run.initializeFromRunId=proposal.id; }
        if (preset == "rate-control" || preset == "rate-low") { ArenaOvernightPreset.ApplyRateScreen(run,preset=="rate-low"); run.seed=proposal.seed; run.initializeFromRunId=proposal.id; run.initializeFromCheckpoint=proposal.initializeFromCheckpoint; }
        if (preset == "range-control" || preset == "range-penalty") { ArenaOvernightPreset.ApplyRangeScreen(run,preset=="range-penalty"); run.initializeFromRunId=proposal.id; run.initializeFromCheckpoint=proposal.initializeFromCheckpoint; }
        if (preset == "depth-control" || preset == "depth-treatment") { ArenaOvernightPreset.ApplyDepthScreen(run,preset=="depth-treatment"); run.initializeFromRunId=proposal.id; run.initializeFromCheckpoint=proposal.initializeFromCheckpoint; }
        if (preset == "dodge-audit") { ArenaOvernightPreset.ApplyDodgeAudit(run); run.initializeFromRunId=proposal.id; run.initializeFromCheckpoint=proposal.initializeFromCheckpoint; }
        if (preset == "cue-control" || preset == "cue-treatment") ArenaOvernightPreset.ApplyCueScreen(run,preset=="cue-treatment");
        if (preset == "cue-extend") {
            ArenaOvernightPreset.ApplyCueScreen(run,proposal.observationSchema==ArenaSelfPlayAgent.AttackCueObservations);
            run.targetSteps=2000000; run.resumeFromRunId=proposal.id;
            run.trainingProfile=proposal.observationSchema==ArenaSelfPlayAgent.AttackCueObservations?"quick-ppo-cue-extended-v2":"quick-ppo-cue-extended-v1";
            run.reasoning="Matched continuation to2M TOTAL trainer steps from the completed500k candidate;16 arenas,seed4113. " +
                "Restore weights,normalization,optimizer and global step using --resume in an isolated copy; preserve original run. " +
                "Only budget extends; same observations,rewards,starts,actions,PPO coefficients and history schedule. Linear LR/entropy schedules use the new2M horizon, reopening exploration; this is not uninterrupted2M training. " +
                "In-memory historical policies,partial rollouts and RNG state are not restored by the pinned trainer; history rebuilds after restart in both runs. " +
                "Evaluate preselected final exports on200 identical deterministic Baseline Bot scenarios,seed2027,traced attacks/dodges. Wins primary; no demonstrations or scripted training opponents. " +
                "Single training seed,reused validation scenarios,no guaranteed improvement or90% mastery. Preserve63.5% reference and all failures.";
        }
        if (preset == "cue-five-million") {
            ArenaOvernightPreset.ApplyCueScreen(run,true);
            run.targetSteps=5000000; run.resumeFromRunId=proposal.id; run.trainingProfile="quick-ppo-cue-5m-v2";
            run.hypothesis="Does continuing the 2M attack-cue policy to5M total steps improve baseline wins and attack spacing?";
            run.reasoning="Budget continuation from the frozen2M attack-cue candidate to5M TOTAL trainer steps,16 arenas,seed4113. " +
                "Restore weights,normalization,optimizer and actual step in an isolated copied run. Preserve the2M model,its65.5% validation and61.5% unseen-start result. " +
                "Same39 visible inputs,world frame,turn-rate actions,starts,rewards,PPO coefficients and opponent schedule. Save every125k,retain latest5;do not select an intermediate checkpoint after seeing scores. " +
                "Only the training horizon extends;linear LR/entropy schedules reopen against5M. In-memory history,partial rollouts and RNG state rebuild after restart. This is not uninterrupted5M training or proof that extra time alone causes improvement. " +
                "Preselect final export for200 deterministic baseline validation matches seed2027,then200 fresh paired starts seed910327. Learning OFF during both;traced attacks/dodges. " +
                "Wins primary;track damage,remaining HP,hits and range-only misses. Pure self-play,no demonstrations or scripted training opponents. " +
                "One training seed;no guaranteed90% mastery. Preserve all references and failures;no automatic run beyond5M.";
        }
        if (preset == "quick-turn-close") ArenaOvernightPreset.ApplyTurnClose(run);
        if (preset == "frame-world" || preset == "frame-opponent") ArenaOvernightPreset.ApplyFrameScreen(run,preset=="frame-opponent");
        if (preset == "quick-miss-penalty") ArenaOvernightPreset.ApplyMissPenalty(run);
        if (preset == "quick-combined") ArenaOvernightPreset.ApplyCombined(run);
        if (preset == "quick-strong-damage") ArenaOvernightPreset.ApplyStrongDamage(run);
        if (preset == "pipeline-audit") ArenaPipelineAuditPreset.Apply(run);
        string id = ArenaExperimentStore.Create(run);
        run = ArenaExperimentStore.Load(id);
        var owner = new GameObject("Self-play session");
        current = owner.AddComponent<ArenaSelfPlaySession>();
        current.settings = run;
        current.oldScale = Time.timeScale; current.oldFixedDelta = Time.fixedDeltaTime;
        current.oldCaptureRate = Time.captureFramerate; current.oldTargetRate = Application.targetFrameRate;
        current.oldBackground = Application.runInBackground;
        Application.runInBackground = true;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.pauseStateChanged += current.PauseChanged;
#endif
        current.beganAt = Time.realtimeSinceStartup;
        try
        {
            ArenaPipelineTrace.Begin(run);
            current.process = Process.Start(new ProcessStartInfo
            {
                FileName = PythonPath,
                Arguments = "\"" + script + "\" --run-dir \"" + ArenaExperimentStore.RunPath(id) + "\"",
                WorkingDirectory = project, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            });
            if (current.process == null) throw new IOException("Python trainer did not start.");
            string console = Path.Combine(ArenaExperimentStore.RunPath(id), "trainer-console.log");
            object logLock = new object();
            void Capture(object sender, System.Diagnostics.DataReceivedEventArgs args)
            {
                if (args.Data == null) return;
                try { lock (logLock) File.AppendAllText(console, args.Data + "\n"); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            current.process.OutputDataReceived += Capture;
            current.process.ErrorDataReceived += Capture;
            current.process.BeginOutputReadLine(); current.process.BeginErrorReadLine();
        }
        catch
        {
            Destroy(owner); current = null; throw;
        }
        return id;
#endif
    }

    private void Update()
    {
        if (Time.realtimeSinceStartup >= nextHeartbeat)
        {
            nextHeartbeat = Time.realtimeSinceStartup + 1f;
            WriteHeartbeat();
        }
        if (cleaning || process == null || Time.realtimeSinceStartup < nextPoll) return;
        nextPoll = Time.realtimeSinceStartup + .4f;
        try
        {
            if (process.HasExited) { StartCoroutine(Cleanup()); return; }
            var status = ArenaExperimentStore.ReadTrainingStatus(settings.id);
            if (status.state == "audit-awaiting-unity") ArenaPipelineTrace.Stop();
            if (status.state == "waiting-for-unity" && !arenaRequested && stoppedAt < 0f)
            {
                arenaRequested = true;
                StartCoroutine(LoadArenas());
            }
            if (!arenaRequested && stoppedAt < 0f && Time.realtimeSinceStartup - beganAt > 90f)
                Stop();
        }
        catch (Exception error) when (error is IOException || error is ArgumentException)
        { Debug.LogWarning("Training status: " + error.Message); }
    }

    private IEnumerator LoadArenas()
    {
        SceneManager.sceneLoaded += ConfigureArena;
        for (int i = 0; i < settings.parallelArenas; i++)
        {
            if (cleaning || stoppedAt >= 0f) break;
            loading = SceneManager.LoadSceneAsync("Arena", new LoadSceneParameters(LoadSceneMode.Additive, LocalPhysicsMode.Physics2D));
            yield return loading;
        }
        SceneManager.sceneLoaded -= ConfigureArena;
        if (cleaning || stoppedAt >= 0f) yield break;
        try
        {
            if (arenaScenes.Count != settings.parallelArenas)
                throw new InvalidOperationException("Not all requested arenas were loaded.");
            if (arenaScenes.Select(s => s.GetPhysicsScene2D()).Distinct().Count() != settings.parallelArenas)
                throw new InvalidOperationException("Two arenas share a physics scene.");
            // Attach policies only after every scene is loaded, so no partial cohort trains during setup.
            for (int i = 0; i < arenaScenes.Count; i++)
            {
                var scene = arenaScenes[i];
                var roots = scene.GetRootGameObjects();
                var fighters = roots.SelectMany(r => r.GetComponentsInChildren<MeleeFighter>()).OrderBy(f => f.name).ToArray();
                var floor = roots.SelectMany(r => r.GetComponentsInChildren<SpriteRenderer>()).First(s => s.name == "Floor");
                if (fighters.Length != 2) throw new InvalidOperationException("Expected two fighters in each arena.");
                var owner = new GameObject("Self-play arena " + i);
                SceneManager.MoveGameObjectToScene(owner, scene);
                var arena = owner.AddComponent<ArenaSelfPlayArena>();
                trainingArenas.Add(arena);
                arena.Initialize(fighters[0], fighters[1], floor.bounds, settings, i);
            }
        }
        catch (Exception error) { FailSetup(error); }
    }

    private void ConfigureArena(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Arena") return;
        arenaScenes.Add(scene);
        try
        {
            var roots = scene.GetRootGameObjects();
            foreach (var root in roots)
            {
                foreach (var component in root.GetComponentsInChildren<ArenaRound>()) component.enabled = false;
                foreach (var component in root.GetComponentsInChildren<ArenaPlayerController>()) component.enabled = false;
                foreach (var component in root.GetComponentsInChildren<TrainingTarget>()) component.enabled = false;
                foreach (var component in root.GetComponentsInChildren<Camera>()) component.enabled = false;
                foreach (var component in root.GetComponentsInChildren<AudioListener>()) component.enabled = false;
                foreach (var component in root.GetComponentsInChildren<Renderer>()) component.enabled = false;
                foreach (var component in root.GetComponentsInChildren<FighterEffects>()) component.enabled = false;
            }
            if (scene.GetPhysicsScene2D() == Physics2D.defaultPhysicsScene)
                throw new InvalidOperationException("Arena loaded into the shared physics world.");
        }
        catch (Exception error) { FailSetup(error); }
    }

    private void FailSetup(Exception error)
    {
        Debug.LogException(error);
        ArenaExperimentStore.AtomicWrite(Path.Combine(ArenaExperimentStore.RunPath(settings.id), "unity-error.txt"), error.ToString());
        Stop();
    }

    public static void Stop()
    {
        if (current == null || current.process == null || current.stoppedAt >= 0f) return;
        current.stoppedAt = Time.realtimeSinceStartup;
        try { current.process.StandardInput.WriteLine("stop"); current.process.StandardInput.Flush(); }
        catch (Exception error) when (error is IOException || error is InvalidOperationException)
        { Debug.LogWarning("Could not send stop request: " + error.Message); }
    }

    private IEnumerator Cleanup()
    {
        cleaning = true;
        ArenaPipelineTrace.Stop();
        if (loading != null && !loading.isDone) yield return loading;
        SceneManager.sceneLoaded -= ConfigureArena;
        foreach (var scene in arenaScenes)
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        if (Academy.IsInitialized) Academy.Instance.Dispose();
        Time.timeScale = oldScale; Time.fixedDeltaTime = oldFixedDelta;
        Time.captureFramerate = oldCaptureRate; Application.targetFrameRate = oldTargetRate;
        Application.runInBackground = oldBackground;
        process?.Dispose(); process = null;
        current = null;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        ArenaPipelineTrace.Stop();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.pauseStateChanged -= PauseChanged;
#endif
        SceneManager.sceneLoaded -= ConfigureArena;
        // EOF asks Python to save on exit from Play Mode or application shutdown.
        if (process != null)
        {
            try { process.StandardInput.Close(); }
            catch (Exception error) when (error is InvalidOperationException || error is IOException) { }
            process.Dispose(); process = null;
        }
        Time.timeScale = oldScale; Time.fixedDeltaTime = oldFixedDelta;
        Time.captureFramerate = oldCaptureRate; Application.targetFrameRate = oldTargetRate;
        Application.runInBackground = oldBackground;
        if (current == this) current = null;
    }

#if UNITY_EDITOR
    private void PauseChanged(UnityEditor.PauseState state) => WriteHeartbeat();
#endif

    private void OnApplicationFocus(bool focus) => WriteHeartbeat();

    private void WriteHeartbeat()
    {
        if (settings == null || cleaning) return;
        bool paused = false;
#if UNITY_EDITOR
        paused = UnityEditor.EditorApplication.isPaused;
#endif
        try
        {
            ArenaExperimentStore.AtomicWrite(Path.Combine(ArenaExperimentStore.RunPath(settings.id), "unity-heartbeat.json"),
                JsonUtility.ToJson(new Heartbeat { updatedUtc = DateTime.UtcNow.ToString("O"),
                    simulationStep = trainingArenas.Where(a => a != null).Sum(a => a.SimulationStep),
                    requestedArenas = settings.parallelArenas, loadedArenas = trainingArenas.Count,
                    arenaSteps = trainingArenas.Where(a => a != null).Select(a => a.SimulationStep).ToArray(),
                    academyStep = Academy.IsInitialized ? Academy.Instance.StepCount : 0,
                    automaticStepping = Academy.IsInitialized && Academy.Instance.AutomaticSteppingEnabled,
                    simulationTime = Time.fixedTime, timeScale = Time.timeScale,
                    focused = Application.isFocused, editorPaused = paused,
                    arenaLoaded = arenaScenes.Count == settings.parallelArenas && arenaScenes.All(s => s.IsValid() && s.isLoaded),
                    runInBackground = Application.runInBackground }));
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        { Debug.LogWarning("Could not save training heartbeat: " + error.Message); }
    }
}
