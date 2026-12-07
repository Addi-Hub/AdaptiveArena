using System;
using System.Linq;
using Unity.InferenceEngine;
using Unity.MLAgents;
using UnityEngine;

// Human play only. Reuses the frozen evaluation adapter; never configures training rewards.
public sealed class ArenaTrainedOpponent : MonoBehaviour
{
    public const string SourceRun = "20261202-223014-e29d74fa";
    public const string ModelSha256 = "d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b";
    public const string Transform = "reflect-right-start-v1";
    public const string ResourcePath = "Policies/ArenaDuelBaseline";
    private static ModelAsset model;
    private ArenaRound round;
    private MeleeFighter human, bot;
    private ArenaSelfPlayAgent agent;
    private DecisionRequester requester;
    public bool Reflected { get; private set; }

    public static bool TryPrepare(out string error)
    {
        error = null;
        try
        {
            if (ArenaSelfPlaySession.Busy || ArenaEvaluationSession.Busy || ArenaLearningInterfaceChecks.Busy)
                throw new InvalidOperationException("Stop the current research session first.");
            if (Academy.IsInitialized && Academy.Instance.IsCommunicatorOn)
                throw new InvalidOperationException("Re-enter Play Mode to disconnect the trainer first.");
            model = Resources.Load<ModelAsset>(ResourcePath);
            if (model == null) throw new InvalidOperationException("The frozen model asset is missing.");
#if UNITY_EDITOR
            string path = UnityEditor.AssetDatabase.GetAssetPath(model);
            if (ArenaEvaluationStore.Hash(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath),path)) != ModelSha256)
                throw new InvalidOperationException("The packaged model does not match the validated checkpoint.");
#endif
            ArenaEvaluationSession.ValidateModel(ModelLoader.Load(model), 3, 39);
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    public static ArenaExperimentSettings GameplaySettings() => new ArenaExperimentSettings {
        mode = "gameplay-recording", algorithm = "PPO (frozen inference)",
        checkpoint = "Resources/" + ResourcePath, policyRunId = SourceRun,
        policySha256 = ModelSha256, policyTransform = Transform,
        aimControl = "turn-rate-v1", observationFrame = "world-v1",
        observationSchema = ArenaSelfPlayAgent.AttackCueObservations,
        trainingProfile = "human-vs-frozen-policy-v1", parallelArenas = 1,
        hypothesis = "Record human matches against the frozen validated model plus mirrored controls.",
        reasoning = "Deterministic inference, 39 observations, 50Hz decisions, untimed human matches. No trainer, demonstrations or weight updates. The baseline evaluation score is not a human win-rate claim.",
        adaptationPolicy = "Recording only. No player adaptation or weight updates."
    };

    public void Initialize(ArenaRound arenaRound, MeleeFighter player, MeleeFighter opponent)
    {
        if (model == null) throw new InvalidOperationException("Choose Trained AI from the menu first.");
        round = arenaRound; human = player; bot = opponent;
        var scripted = bot.GetComponent<TrainingTarget>();
        if (scripted != null) scripted.enabled = false;
        CommunicatorFactory.Enabled = false;
        Time.timeScale = 1f; Time.fixedDeltaTime = .02f;
        var floor = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
            .Single(s => s.name == "Floor" && s.gameObject.scene == gameObject.scene);
        agent = ArenaSelfPlayAgent.Attach(bot, human, floor.bounds, 0, model,
            deterministic: true, decisionPeriod: 1, turnRateAim: true,
            observationFrame: "world-v1", observationSchema: ArenaSelfPlayAgent.AttackCueObservations);
        requester = agent.GetComponent<DecisionRequester>();
        ResetPolicy();
        round.RoundReset += ResetPolicy;
        round.RoundEnded += StopPolicy;
        if (Academy.Instance.IsCommunicatorOn)
            throw new InvalidOperationException("Frozen human play must not connect to a trainer.");
    }

    private void ResetPolicy()
    {
        Reflected = bot.GetComponent<Rigidbody2D>().position.x > human.GetComponent<Rigidbody2D>().position.x;
        agent.SetEvaluationReflection(Reflected);
        agent.enabled = true;
        agent.ClearEpisode();
        requester.enabled = true;
    }

    private void StopPolicy(ArenaRound.Outcome outcome)
    {
        requester.enabled = false;
        agent.enabled = false;
    }

    private void OnDestroy()
    {
        if (round != null) { round.RoundReset -= ResetPolicy; round.RoundEnded -= StopPolicy; }
    }
}
