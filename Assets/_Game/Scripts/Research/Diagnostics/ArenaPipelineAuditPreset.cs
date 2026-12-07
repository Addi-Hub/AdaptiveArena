public static class ArenaPipelineAuditPreset
{
    public static void Apply(ArenaExperimentSettings run)
    {
        ArenaOvernightPreset.Apply(run);
        run.trainingProfile = ArenaPipelineTrace.Profile;
        run.parallelArenas = 4; run.targetSteps = 50000;
        run.batchSize = 128; run.bufferSize = 1024; run.hiddenUnits = 64;
        run.learningRate = .0003f; run.trainingEpisodeSeconds = 15f;
        run.hypothesis = "Diagnostic only: verify Unity/Python observations, actions, rewards, PPO weight changes and historical-opponent routing across both learning teams.";
        run.reasoning = "Short instrumented 50k-step / four-arena run, not a reward or combat-performance comparison. Uses real Arena scenes and standard PPO/self-play with no scripted actions. " +
            "Diagnostic cadence: team changes 12k, snapshots/swaps 2k, window 4; PPO batch/buffer 128/1024, normalized 64x2 network, gamma .999, rollout 128, CPU four threads. " +
            "Raw Unity observation/reward/action traces are compared with Python protobuf and converted buffers. Read-only wrappers check optimizer changes, frozen-opponent invariance, snapshot membership and learning-team trajectory routing. " +
            "Toolkit 1.1.0 files are not changed. No audit outcome is presumed. Diagnostic settings differ from research presets; do not infer combat strength from its exported policy.";
    }
}
