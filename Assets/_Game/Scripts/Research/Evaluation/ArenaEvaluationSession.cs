using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.InferenceEngine;
using Unity.MLAgents;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ArenaEvaluationSession : MonoBehaviour
{
    private static ArenaEvaluationSession current;
    public static bool Busy => current != null;
    public static string RunId => current == null ? null : current.protocol.runId;
    public static string EvaluationId => current == null ? null : current.protocol.evaluationId;
    public static bool Watching => current != null && current.protocol != null && current.protocol.visualDiagnostic;
    public static int Completed => current == null ? 0 : current.matches.Count;
    private ArenaEvaluationProtocol protocol;
    private readonly List<Scene> scenes = new List<Scene>();
    private readonly List<ArenaEvaluationArena> arenas = new List<ArenaEvaluationArena>();
    private readonly List<ArenaEvaluationMatch> matches = new List<ArenaEvaluationMatch>();
    private ModelAsset model;
    private string assetPath, pendingError;
    private AsyncOperation loading;
    private bool cleaning, ended, restored, oldCommunicator, oldBackground;
    private float oldScale, oldFixed;
    private int oldCapture, oldFrameRate, nextMatch;

    public static string StartEvaluation(string runId, string checkpoint, int seed, bool watch = false, bool sampled = false, string opponentMode = "baseline", bool traceAttacks = false, int decisionPeriod = 1, bool reflectRightStarts = false)
    {
#if !UNITY_EDITOR
        throw new InvalidOperationException("Model import for dashboard evaluation currently requires the Unity Editor.");
#else
        if (Busy || ArenaSelfPlaySession.Busy || ArenaLearningInterfaceChecks.Busy) throw new InvalidOperationException("Stop the current session before evaluating.");
        if (Academy.IsInitialized) throw new InvalidOperationException("Re-enter Play Mode to clear the previous Academy before evaluating.");
        if (SceneManager.GetSceneByName("Arena").isLoaded) throw new InvalidOperationException("Return to MainMenu before evaluating.");
        if(decisionPeriod != 1 && decisionPeriod != 5) throw new ArgumentException("Decision period must be 1 or 5 fixed ticks.");
        ArenaEvaluationRules.OpponentName(opponentMode); // Validate before creating any files.
        var settings=ArenaExperimentStore.Load(runId);
        if(!ArenaObservationFrame.IsValid(settings.observationFrame)) throw new ArgumentException("Unknown observation frame in saved experiment.");
        if(reflectRightStarts && (watch || sampled || decisionPeriod!=1 || opponentMode!="baseline" || settings.observationFrame!="world-v1" || settings.aimControl!="turn-rate-v1"))
            throw new ArgumentException("Reflected diagnostic requires deterministic world-frame turning controls against the baseline.");
        var protocol = ArenaEvaluationStore.Create(runId, checkpoint, seed);
        if(reflectRightStarts) { protocol.policyTransform="reflect-right-start-v1"; protocol.purpose="reflection-diagnostic"; }
        protocol.aimControl=settings.aimControl;
        protocol.observationFrame=settings.observationFrame; protocol.observationSchema=settings.observationSchema;
        ArenaEvaluationRules.ConfigureOpponent(protocol, opponentMode);
        if (watch)
        {
            protocol.visualDiagnostic = true; protocol.purpose = "diagnostic";
            protocol.matchCount = 4; protocol.parallelArenas = 1; protocol.timeScale = 1f;
            protocol.scenarios = "Two paired close/normal scenarios, sides swapped; diagnostic only";
        }
        protocol.decisionPeriod = decisionPeriod;
        if(decisionPeriod != 1) protocol.purpose = "decision-cadence-diagnostic";
        protocol.traceAttacks = traceAttacks;
        protocol.sampledActions = sampled;
        if (sampled)
        {
            protocol.inference = "sampled-burst-cpu";
            protocol.purpose = decisionPeriod == 1 ? "action-mode-diagnostic" : "decision-cadence-diagnostic";
        }
        var owner = new GameObject("Frozen model evaluation");
        current = owner.AddComponent<ArenaEvaluationSession>();
        current.protocol = protocol;
        current.oldCommunicator = CommunicatorFactory.Enabled;
        current.oldBackground = Application.runInBackground;
        current.oldScale = Time.timeScale; current.oldFixed = Time.fixedDeltaTime;
        current.oldCapture = Time.captureFramerate; current.oldFrameRate = Application.targetFrameRate;
        Application.logMessageReceived += current.CaptureError;
        try
        {
            // Disable the communicator before Academy initialization: no trainer or fallback policy.
            CommunicatorFactory.Enabled = false;
            Application.runInBackground = true;
            Time.timeScale = protocol.timeScale; Time.fixedDeltaTime = protocol.fixedDeltaTime;
            Time.captureFramerate = 60; Application.targetFrameRate = -1;
            current.assetPath = "Assets/_Game/LocalEvaluation/" + protocol.evaluationId + ".onnx";
            string project = Path.GetDirectoryName(Application.dataPath);
            protocol.arenaSceneSha256 = ArenaEvaluationStore.Hash(Path.Combine(project, "Assets/_Game/Scenes/Arena.unity"));
            protocol.combatCodeSha256 = ArenaEvaluationStore.Hash(Path.Combine(project, "Assets/_Game/Scripts/Combat/MeleeFighter.cs"));
            protocol.baselineCodeSha256 = ArenaEvaluationStore.Hash(Path.Combine(project, "Assets/_Game/Scripts/Combat/TrainingTarget.cs"));
            protocol.adapterCodeSha256 = ArenaEvaluationStore.Hash(Path.Combine(project, "Assets/_Game/Scripts/AI/Policy/ArenaSelfPlayAgent.cs"));
            ArenaExperimentStore.AtomicWrite(Path.Combine(ArenaEvaluationStore.Folder(runId, protocol.evaluationId), "protocol.json"), JsonUtility.ToJson(protocol, true));
            string imported = Path.Combine(project, current.assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(imported));
            File.Copy(Path.Combine(ArenaEvaluationStore.Folder(runId, protocol.evaluationId), "policy.onnx"), imported);
            UnityEditor.AssetDatabase.ImportAsset(current.assetPath, UnityEditor.ImportAssetOptions.ForceSynchronousImport | UnityEditor.ImportAssetOptions.ForceUpdate);
            current.model = UnityEditor.AssetDatabase.LoadAssetAtPath<ModelAsset>(current.assetPath);
            if (current.model == null) throw new InvalidDataException("Unity could not import the frozen model.");
            var graph = ModelLoader.Load(current.model);
            string[] required = { "continuous_actions", "discrete_actions", "deterministic_continuous_actions", "deterministic_discrete_actions" };
            if (!graph.inputs.Any(i => i.name == "obs_0") || required.Any(n => !graph.outputs.Any(o => o.name == n)))
                throw new InvalidDataException("Choose an Adaptive Arena hybrid-action ML-Agents checkpoint.");
            ValidateModel(graph,settings.aimControl=="turn-rate-v1" ? 3 : 4,ArenaSelfPlayAgent.CountForSchema(settings.observationSchema));
            if (current.pendingError != null) throw new InvalidOperationException(current.pendingError);
            current.StartCoroutine(current.LoadArenas());
        }
        catch (Exception error) { current.Fail(error); }
        return protocol.evaluationId;
#endif
    }

    private IEnumerator LoadArenas()
    {
        SceneManager.sceneLoaded += PrepareScene;
        for (int i = 0; i < protocol.parallelArenas; i++)
        {
            if (ended || cleaning) break;
            loading = SceneManager.LoadSceneAsync("Arena", new LoadSceneParameters(LoadSceneMode.Additive, LocalPhysicsMode.Physics2D));
            yield return loading;
        }
        SceneManager.sceneLoaded -= PrepareScene;
        if (ended || cleaning) yield break;
        try
        {
            if (scenes.Count != protocol.parallelArenas || scenes.Select(s => s.GetPhysicsScene2D()).Distinct().Count() != protocol.parallelArenas)
                throw new InvalidOperationException("Evaluation scenes did not load with independent physics.");
            Academy.Instance.InferenceSeed = protocol.inferenceSeed;
            for (int i = 0; i < scenes.Count; i++)
            {
                var roots = scenes[i].GetRootGameObjects();
                var fighters = roots.SelectMany(r => r.GetComponentsInChildren<MeleeFighter>()).ToArray();
                var policy = fighters.Single(f => f.GetComponent<TrainingTarget>() == null);
                var baseline = fighters.Single(f => f.GetComponent<TrainingTarget>() != null);
                var floor = roots.SelectMany(r => r.GetComponentsInChildren<SpriteRenderer>()).First(r => r.name == "Floor");
                var owner = new GameObject("Evaluation arena " + i);
                SceneManager.MoveGameObjectToScene(owner, scenes[i]);
                var arena = owner.AddComponent<ArenaEvaluationArena>();
                arenas.Add(arena);
                arena.Initialize(policy, baseline, floor.bounds, model, protocol, i, Claim, Complete, Fail);
            }
            if (Academy.Instance.IsCommunicatorOn) throw new InvalidOperationException("Evaluation unexpectedly connected to a trainer.");
            Save("running", "Evaluating frozen model against " + protocol.opponent + "; learning is disabled.");
        }
        catch (Exception error) { Fail(error); }
    }

    private void PrepareScene(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Arena") return;
        scenes.Add(scene);
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var c in root.GetComponentsInChildren<ArenaRound>()) c.enabled = false;
            foreach (var c in root.GetComponentsInChildren<ArenaPlayerController>()) c.enabled = false;
            foreach (var c in root.GetComponentsInChildren<TrainingTarget>()) c.enabled = false;
            foreach (var c in root.GetComponentsInChildren<Camera>()) c.enabled = protocol.visualDiagnostic;
            foreach (var c in root.GetComponentsInChildren<AudioListener>()) c.enabled = false;
            foreach (var c in root.GetComponentsInChildren<Renderer>()) c.enabled = protocol.visualDiagnostic;
            foreach (var c in root.GetComponentsInChildren<FighterEffects>()) c.enabled = protocol.visualDiagnostic;
            foreach (var c in root.GetComponentsInChildren<Behaviour>())
                if (c.GetType().FullName == "UnityEngine.Rendering.Universal.Light2D") c.enabled = protocol.visualDiagnostic;
        }
    }

    private void OnGUI()
    {
        if (!Watching) return;
        GUILayout.BeginArea(new Rect(15, 15, 800, 145), GUI.skin.box);
        GUILayout.Label("FROZEN MODEL DIAGNOSTIC | " + matches.Count + " / 4 finished | learning OFF");
        GUILayout.Label("Player fighter = trained policy; enemy fighter = " + protocol.opponent + ". Sides alternate.");
        if (arenas.Count > 0) GUILayout.Label(arenas[0].DiagnosticText);
        if (GUILayout.Button("Stop watching")) Stop();
        GUILayout.EndArea();
    }

    private int Claim() => ended || nextMatch >= protocol.matchCount ? -1 : nextMatch++;

    internal static void ValidateModel(Model graph,int continuousCount,int observationCount)
    {
        var observation = graph.inputs.First(i => i.name == "obs_0");
        var masks = graph.inputs.FirstOrDefault(i => i.name == "action_masks");
        if (graph.inputs.Count != 2 || observation.shape.isRankDynamic || observation.shape.rank != 2 ||
            observation.shape.Get(1) != observationCount || masks.name == null ||
            masks.shape.isRankDynamic || masks.shape.rank != 2 || masks.shape.Get(1) != 5)
            throw new InvalidDataException("Checkpoint does not match the saved observation schema and hybrid action specification.");
        using var input = new Tensor<float>(new TensorShape(1, observationCount), new float[observationCount]);
        using var mask = new Tensor<float>(new TensorShape(1, 5), new[] { 1f, 1f, 1f, 1f, 1f });
        using var worker = new Worker(graph, BackendType.CPU);
        worker.SetInput("obs_0", input); worker.SetInput("action_masks", mask); worker.Schedule();
        var continuous = worker.PeekOutput("deterministic_continuous_actions");
        var discrete = worker.PeekOutput("deterministic_discrete_actions");
        if (continuous.shape.rank != 2 || continuous.shape[1] != continuousCount || discrete.shape.rank != 2 || discrete.shape[1] != 1)
            throw new InvalidDataException("Checkpoint action outputs do not match movement, aim and combat controls.");
        if (((Tensor<float>)continuous).DownloadToArray().Any(v => float.IsNaN(v) || float.IsInfinity(v)))
            throw new InvalidDataException("Checkpoint produced non-finite actions in the inference preflight.");
    }

    private void Complete(ArenaEvaluationMatch match)
    {
        if (ended) return;
        if (matches.Any(m => m.matchIndex == match.matchIndex)) throw new InvalidDataException("Duplicate evaluation match.");
        ArenaEvaluationStore.Append(protocol, match);
        matches.Add(match);
        if (matches.Count == protocol.matchCount)
        {
            string frozen = Path.Combine(ArenaEvaluationStore.Folder(protocol.runId, protocol.evaluationId), "policy.onnx");
            if (ArenaEvaluationStore.Hash(frozen) != protocol.checkpointSha256)
                throw new InvalidDataException("Frozen checkpoint changed during evaluation.");
            Save("completed", "All " + protocol.matchCount + " " + protocol.purpose + " matches completed. No learning was performed.");
            ended = true;
            StartCoroutine(Cleanup());
        }
        else Save("running", "Completed " + matches.Count + " / " + protocol.matchCount + " matches; learning disabled.");
    }

    private void Save(string state, string message, string error = "")
    {
        var summary = ArenaEvaluationRules.Summarize(matches.ToArray(), protocol.matchCount, state);
        if (!ArenaEvaluationRules.IsBenchmark(protocol)) summary.observedTargetMet = false;
        summary.message = message; summary.error = error;
        if (state != "running") summary.finishedUtc = DateTime.UtcNow.ToString("O");
        ArenaEvaluationStore.SaveSummary(protocol, summary);
    }

    private void CaptureError(string condition, string stack, LogType type)
    {
        if (!ended && (type == LogType.Error || type == LogType.Exception)) pendingError = condition + "\n" + stack;
    }

    private void Update()
    {
        if (!ended && pendingError != null) Fail(new InvalidOperationException(pendingError));
    }

    private void Fail(Exception error)
    {
        if (ended) return;
        ended = true;
        try { Save("failed", "Evaluation failed; partial results are not a complete score.", error.ToString()); }
        catch (IOException io) { Debug.LogWarning(io.Message); }
        Debug.LogException(error);
        StartCoroutine(Cleanup());
    }

    public static void Stop()
    {
        if (current == null || current.ended) return;
        current.ended = true;
        try { current.Save("cancelled", "Stopped early. Partial results retained; no complete performance claim."); }
        catch (IOException error) { Debug.LogWarning(error.Message); }
        current.StartCoroutine(current.Cleanup());
    }

    private IEnumerator Cleanup()
    {
        if (cleaning) yield break;
        cleaning = true;
        foreach (var arena in arenas) if (arena != null) arena.Stop();
        if (loading != null && !loading.isDone) yield return loading;
        SceneManager.sceneLoaded -= PrepareScene;
        foreach (var scene in scenes)
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        try { if (Academy.IsInitialized) Academy.Instance.Dispose(); }
        catch (Exception error) { Debug.LogWarning("Evaluation inference cleanup: " + error.Message); }
        Restore();
        current = null;
        Destroy(gameObject);
    }

    private void Restore(bool deferAssetDeletion = false)
    {
        if (restored) return;
        restored = true;
        CommunicatorFactory.Enabled = oldCommunicator;
        Application.runInBackground = oldBackground;
        Time.timeScale = oldScale; Time.fixedDeltaTime = oldFixed;
        Time.captureFramerate = oldCapture; Application.targetFrameRate = oldFrameRate;
#if UNITY_EDITOR
        if (!string.IsNullOrEmpty(assetPath))
        {
            string path = assetPath;
            if (deferAssetDeletion)
                UnityEditor.EditorApplication.delayCall += () => { if (!UnityEditor.EditorApplication.isPlaying) UnityEditor.AssetDatabase.DeleteAsset(path); };
            else UnityEditor.AssetDatabase.DeleteAsset(path);
        }
#endif
        assetPath = null;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= PrepareScene;
        Application.logMessageReceived -= CaptureError;
        if (!ended && protocol != null)
        {
            try { Save("cancelled", "Play Mode or application ended before evaluation completed."); }
            catch (IOException) { }
        }
        Restore(true);
        if (current == this) current = null;
    }
}
