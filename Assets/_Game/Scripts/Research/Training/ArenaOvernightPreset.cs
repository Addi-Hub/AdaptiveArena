public static class ArenaOvernightPreset
{
    public const string CueControlProfile="quick-ppo-cue-control-v1", CueTreatmentProfile="quick-ppo-cue-treatment-v2";
    public static void ApplyCueScreen(ArenaExperimentSettings run,bool cues) {
        ApplyTurnClose(run); run.trainingProfile=cues?CueTreatmentProfile:CueControlProfile;
        run.observationSchema=cues?ArenaSelfPlayAgent.AttackCueObservations:ArenaSelfPlayAgent.LegacyObservations;
        run.seed=4113; run.startDistribution="uniform-angle-v1";
        run.hypothesis="Do visible light/heavy identity and windup progress improve combat and reactive dodging?";
        run.reasoning="Matched fresh 500k-step pure PPO self-play runs, 16 arenas, seed4113. " +
            "Control keeps combat-v1's35 inputs; attack-cues-v2 appends own type/progress and opponent type/progress (39 total). " +
            "Type is +1 light, -1 heavy, 0 when not winding; progress is elapsed fraction0..1 during windup, otherwise0. These are visible sword-animation cues, not future intent. " +
            "Existing35 inputs are unchanged. Both use fresh weights/normalization because input shapes differ; no incompatible parent loading. Input dimensions also change initialization, so same seed does not mean identical initial weights. " +
            "Same world frame, turn-rate actions, uniform-angle starts, rewards, normalized256x2 PPO, LR.0002 linear, batch1024/buffer20480, gamma.999, horizon512 and self-play history. " +
            "Evaluate preselected final exports on200 identical deterministic Baseline Bot scenarios, seed2027, traced attacks/dodges. Wins primary; report damage, HP, misses and reactive dodges. " +
            "Single training seed and short budget are screening evidence, not proof of optimality or90% mastery. Preserve63.5% reference and all prior results. No automatic overnight run.";
    }
    public const string DodgeAuditProfile="quick-ppo-dodge-audit-v1";
    public static void ApplyDodgeAudit(ArenaExperimentSettings run) {
        ApplyRateScreen(run,false); run.trainingProfile=DodgeAuditProfile; run.seed=4112; run.targetSteps=100000;
        run.approachTargetFraction=1f; run.rangeOnlyMissPenalty=false; run.missedSwingReward=0f;
        run.hypothesis="Measure accepted self-play dodges, reactive threats and attacks against dodge readiness before changing opponents.";
        run.reasoning="Diagnostic100k-step continuation, seed4112, 16 arenas, unchanged parent rewards/PPO/history. Parent weights copied and preserved. " +
            "Read-only counters separate accepted dodges, dodges during a geometrically valid incoming strike within .12s, actual invulnerability blocks, backward-dodging ticks and accepted light/heavy attacks against ready/cooling opponents. " +
            "A reactive dodge here means coincident with an imminent threat, not proof of intent or successful evasion; dodge movement may evade without an invulnerability-block event. " +
            "Tick counts are correlated samples, not independent opportunities. Completed-episode counters omit partial/reset episodes. " +
            "Existing histories already contain hundreds of blocked strikes, so absent dodging is not assumed. No reward/pool treatment or mastery claim. " +
            "Compare aggregate contexts with a frozen200-match parent Baseline Bot diagnostic, and synthetic paired readiness probes; neither establishes causality. " +
            "Only investigate a different history pool if evidence supports an exposure gap and useful alternative opponents exist. Pure self-play; no demonstrations or scripted training opponents. No automatic overnight run.";
    }
    public const string DepthControlProfile="quick-ppo-depth-control-v1", DepthTreatmentProfile="quick-ppo-depth-treatment-v1";
    public static void ApplyDepthScreen(ArenaExperimentSettings run,bool treatment) {
        ApplyRateScreen(run,false);
        run.trainingProfile=treatment?DepthTreatmentProfile:DepthControlProfile;
        run.seed=4111; run.rangeOnlyMissPenalty=false; run.approachTargetFraction=1f; run.missedSwingReward=0f;
        run.approachTargetFraction=treatment?.7f:1f;
        run.hypothesis="Does rewarding new-best approach progress to 70% of attack reach improve attack-distance timing against evasion?";
        run.reasoning="Matched 250k-step continuations, 16 arenas, seed4111, exact frozen ArenaDuel-149630.pt parent. " +
            "Only the approach potential target changes: control stops at max attack reach; treatment stops at .7 times reach (1.225 units for 1.75 reach). " +
            "Same +.01 per new-best unit, .05 episode cap, own toward input required. No reward for waiting, oscillating or automatic chasing; opponent motion can contribute. " +
            "Target is an experimental hypothesis, not optimal spacing. Diagnostic found 951 in-range heavy starts later missed; mean own retreat .093 vs opponent retreat1.017 along start axis. Displacements include physics, not pure intent. " +
            "Same normalized256x2 PPO, LR.0002 linear, batch1024/buffer20480, gamma.999, horizon512, starts and self-play history. " +
            "Both reset schedules/steps and rebuild history identically. Pure self-play only. Save50k retain6; evaluate preselected FINAL exports, 200 deterministic paired Baseline Bot matches seed2027, traced attacks. " +
            "Primary metric baseline wins; inspect hit rate, range misses per swing and per second, accepted attacks, movement and inactivity. Preserve parent; no automatic overnight run or mastery claim. " +
            "One training seed and reused validation scenarios do not prove generality. Reject if extra shaped reward does not translate to wins/combat.";
    }
    public const string RangeControlProfile="quick-ppo-range-control-v1", RangePenaltyProfile="quick-ppo-range-penalty-v1";
    public static void ApplyRangeScreen(ArenaExperimentSettings run,bool penalty) {
        ApplyRateScreen(run,false);
        run.trainingProfile=penalty?RangePenaltyProfile:RangeControlProfile;
        run.seed=4110; run.rangeOnlyMissPenalty=true; run.missedSwingReward=penalty?-.01f:0f;
        run.hypothesis="Does a small penalty for completed, correctly aimed but out-of-range misses improve attack distance/timing without suppressing attacks?";
        run.reasoning="Matched 250k-step continuations, 16 arenas, seed4110, exact same frozen numbered parent PyTorch checkpoint. " +
            "Control keeps existing rewards; treatment adds only -.01 per completed miss that is in cone but out of range at resolution. No penalty for hits, wrong aim, enemy invulnerability or cancellations. " +
            "The value is a screening hypothesis: 20 such misses cost .2 versus terminal win/loss +/-1; it is not an optimum. " +
            "Same world-v1 observations, turn-rate controls, varied-angle starts, normalized256x2 PPO, LR.0002 linear, batch1024/buffer20480, gamma.999, horizon512 and opponent schedule. " +
            "Both reset trainer schedules/steps and rebuild the self-play pool identically. Pure self-play only; no demonstrations or scripted training opponents. " +
            "Save50k and retain6; evaluate preselected FINAL exports in200 matched deterministic Baseline Bot scenarios, seed2027, traced attacks and held-command diagnostics. " +
            "Primary metric is baseline wins; inspect range misses, hits, retreat and inactivity to detect suppression. Do not select a best intermediate snapshot after seeing results. " +
            "One short seed is not proof of optimality or guaranteed90% mastery. Preserve parent and all results; no automatic overnight run.";
    }
    public const string FrameWorldProfile="quick-ppo-frame-world-v1", FrameOpponentProfile="quick-ppo-frame-opponent-v1";
    public static void ApplyFrameScreen(ArenaExperimentSettings run,bool relative) {
        ApplyTurnClose(run);
        run.trainingProfile=relative?FrameOpponentProfile:FrameWorldProfile;
        run.observationFrame=relative?ArenaObservationFrame.Opponent:ArenaObservationFrame.World;
        run.seed=4109;
        run.hypothesis="Does an opponent-relative observation/movement frame improve pure self-play and reduce side dependence versus a matched fresh world-frame control?";
        run.reasoning="Fresh matched 500k-step screen, 16 arenas, seed4109, close-angle-v1 starts, same35 visible observations and3 continuous plus5 discrete controls. " +
            "Only the observation/movement coordinate representation differs: world-v1 control versus opponent-v1 treatment. Opponent-frame x points toward the opponent, y is its CCW perpendicular; position/velocity/facing and directional wall rays use that basis. " +
            "Movement is rotated back to world coordinates, preserving speed and available actions. Signed turn remains explicit360deg/sec; no auto-aim or forced approach. " +
            "Both start with fresh weights and normalization; no incompatible old checkpoint loading. Rewards and all PPO settings match the turning close-start setup: LR.0002 linear, normalized256x2, batch1024/buffer20480, gamma.999, horizon512, same self-play history schedule. " +
            "Evaluate both final models for200 identical Baseline Bot scenarios, validation seed2027, deterministic actions and side-specific results. Retain intermediate checkpoints125k; do not select a winner by self-play Elo or return alone. " +
            "This single-seed short screen tests the joint coordinate representation, not an optimal setup or guaranteed90% mastery. Existing models keep their original adapter; no demonstrations or scripted training opponents.";
    }
    public const string QuickControlProfile = "quick-ppo-control-v1";
    public const string TurnWideProfile = "quick-ppo-turn-wide-v1";
    public const string RateControlProfile = "quick-ppo-rate-control-v1";
    public const string RateLowProfile = "quick-ppo-rate-low-v1";
    public const string TurnCloseProfile = "quick-ppo-turn-close-v1";
    public const string MissPenaltyProfile = "quick-ppo-miss-penalty-v1";
    public const string CombinedProfile = "quick-ppo-combined-rewards-v1";
    public const string StrongDamageProfile = "quick-ppo-damage-scale10-v1";
    public const string NoTakenProfile = "quick-ppo-no-damage-taken-v1";
    public const string Profile = "overnight-ppo-v1";
    public const string Reasoning =
        "Research-backed candidate, not an established optimum (2026-11-30). Pure PPO self-play; no demonstrations or scripted training opponents. " +
        "20M total steps gives a substantially longer exploration budget. 16 local arenas use the already measured fast configuration. " +
        "A 256x2 normalized feed-forward network is a CPU-conscious capacity increase for structured visible observations. " +
        "Batch 1024 / buffer 20480 pools more experience per update; LR .0002 linear, entropy .005 linear, clip .2 constant, GAE .95 and 3 epochs. " +
        "At one decision per .02s, gamma .999 has an approximate 20s discount timescale; gamma .99 had only about 2s. " +
        "512-step rollouts cover 10.24s before value bootstrapping. 30s rounds allow more engagement/heal cycles; both still lose on timeout. " +
        "Keep terminal +1/-1/-1 and actual-HP damage +.003/-.003; no action bonuses that could be farmed. " +
        "Historical opponents: snapshot 50k, swap 25k, team change 200k, window 10, latest ratio .5. " +
        "Keep decision frequency, observations/actions and gameplay stats unchanged. CPU with four PyTorch compute threads avoids dependency changes; hardware optimality is untested. " +
        "Sources: Unity configuration https://unity-technologies.github.io/ml-agents/Training-Configuration-File/ ; " +
        "PPO paper https://arxiv.org/abs/1707.06347 ; " +
        "2D duel https://github.com/avbiswas/shadow-rogue-self-play ; " +
        "sparring https://github.com/kseto06/NeuroStrike ; " +
        "boss-combat study https://doi.org/10.33039/ami.2025.10.017 . " +
        "See docs/OVERNIGHT_TRAINING.md for source limitations, numerical discount reasoning and exact protocol. " +
        "This changes several settings jointly: compare whole configurations, not individual causal effects. " +
        "Checkpoint every 1M; evaluate near 2M, 5M, 10M and 20M with 200 paired validation matches, seed 2027, deterministic actions as the primary mode. " +
        "Report sampled diagnostics separately, retain failures, and use unseen final-test seeds after model selection. No guaranteed 90% result.";

    public static void ApplyQuick(ArenaExperimentSettings run, bool noTakenPenalty)
    {
        Apply(run);
        run.targetSteps = 500000;
        run.trainingProfile = noTakenPenalty ? NoTakenProfile : QuickControlProfile;
        run.damageTakenReward = noTakenPenalty ? 0f : -.003f;
        run.hypothesis = noTakenPenalty
            ? "Matched 500k-step screen: remove only the -.003/HP damage-taken penalty; test engagement and baseline wins against the quick control."
            : "Matched 500k-step control for the damage-taken reward ablation; not a claim that 500k suffices for combat mastery.";
        run.reasoning = "Fast screening experiment, fresh 500k TOTAL steps, 16 arenas, seed 4107. Compare this with the other quick preset, not directly with a 20M run. " +
            "Both quick presets use the same normalized 256x2 MLP, batch 1024 / buffer 20480, LR .0002 linear over 500k, gamma .999, rollout 512, 30s rounds, historical opponent schedule and four-thread CPU execution. " +
            "The sole gameplay/training coefficient difference within the matched pair is damage taken: control -.003/HP, treatment 0. Both keep damage dealt +.003/HP and terminal +1/-1/-1, with no other bonuses. " +
            "Checkpoints every 125k; retain five. The 500k linear schedule differs from the original 20M schedule, so this is not an exact replication of its first 500k steps. " +
            "Accounting audit of all 12,791 control episodes found no lost damage components at termination. This test instead asks whether taking-damage punishment suppresses engagement. " +
            "Evaluate final checkpoints for 200 matched scenarios, seed 2027, deterministic actions. Use wins, damage, HP and timeouts, not raw returns across reward functions. " +
            "A short single-seed screen cannot identify the universally best settings or rule out configurations that learn more slowly. Extend promising candidates to 2M, repeat seeds, then validate overnight. " +
            "Source context: docs/OVERNIGHT_TRAINING.md; experiment protocol: docs/DAMAGE_TAKEN_ABLATION.md. No improvement is guaranteed.";
    }

    public static void ApplyTurnWide(ArenaExperimentSettings run)
    {
        ApplyTurnClose(run); run.trainingProfile=TurnWideProfile; run.startDistribution="uniform-angle-v1";
        run.hypothesis="Can a compatible continuation of the close-start turning policy generalize engagement to wider starts?";
        run.reasoning="Continue the selected completed turn-rate model for 500k additional TOTAL steps with 16 arenas, using a frozen copy of its PyTorch checkpoint. " +
            "Keep controls, observations, rewards and quick PPO parameters. Broaden starts to the standard 1.4/3-unit varied-angle distribution. " +
            "The trainer loads saved policy/optimizer modules but resets its step counter and starts a fresh 500k learning-rate/entropy schedule; this is a staged continuation, not a single uninterrupted 1M run. " +
            "Historical opponent pool is rebuilt from the initialized policy. Record source run and SHA256; preserve the parent model as fallback. " +
            "Evaluate final deterministic and sampled models against Baseline Bot, 200 matched scenarios per mode, seed 2027. Do not claim 90% mastery without observing it.";
    }

    public static void ApplyRateScreen(ArenaExperimentSettings run, bool lower)
    {
        ApplyTurnWide(run);
        run.trainingProfile=lower ? RateLowProfile : RateControlProfile;
        run.targetSteps=250000; run.learningRate=lower ? .00005f : .0002f;
        run.hypothesis="Does a four-times lower learning rate preserve frozen baseline strength during matched 250k-step continuations?";
        run.reasoning="Matched continuations from the exact selected intermediate PyTorch checkpoint, frozen and SHA256-verified. " +
            "250k additional steps, 16 arenas, selected training seed recorded in settings (use the same seed for both arms). Compare LR .0002 control with .00005 treatment, both linear over 250k. " +
            "Controls, rewards, observations, starts, network, batch/buffer, rollout and opponent schedule remain equal. " +
            "Both reset trainer steps/schedules and rebuild the opponent pool identically. Save every 50k; retain six. " +
            "Evaluate all five saved checkpoints for 200 matched Baseline Bot scenarios, seed 2027, deterministic actions primary; sampled diagnostics separate. " +
            "This single-seed validation screen is not proof of optimality or final held-out success. Preserve source and all results.";
    }

    public static void ApplyTurnClose(ArenaExperimentSettings run)
    {
        ApplyCombined(run);
        run.trainingProfile=TurnCloseProfile;
        run.aimControl="turn-rate-v1"; run.startDistribution="close-angle-v1";
        run.approachReward=.01f; run.facingOnlyNear=true;
        run.hypothesis="Can turning-speed aim and close self-play starts bootstrap reliable combat while modest approach/near-facing guidance supports engagement?";
        run.reasoning="Fresh 500k TOTAL steps, 16 arenas, seed 4107. Three continuous actions: move X/Y and signed turn speed (360 degrees/sec maximum, zero holds facing); same five combat choices and 35 observations. " +
            "Player controller, sword stats, mid-swing rotation and dodge cancellation remain unchanged. Old four-output checkpoints stay on their original adapter; new models require three outputs. " +
            "Starts alternate 1.4/2.2 units apart at seeded varied angles (inside/just outside reach), initially facing each other. This is phase one of a curriculum; wider starts require demonstrated engagement and a later continuation, not a presumed success. " +
            "Approach earns .01 per new best unit closer outside attack reach, only with own movement input toward the opponent, capped .05/episode. Opponent motion can contribute; this is guidance, not a causal credit claim. No reward for remaining close or oscillating. " +
            "Facing retains .001/s cap .03 but only within max attack reach plus .5 units. Win/loss +1/-1, timeout -.1, damage +.003/HP, dodge +.02, damage taken/heal/miss 0. " +
            "Same quick PPO hyperparameters and 50Hz decisions. Joint setup change, not isolated causal evidence. Evaluate fresh final checkpoint against normal varied Baseline Bot scenarios, deterministic and sampled separately. No success guarantee, no automatic overnight run.";
    }

    public static void ApplyMissPenalty(ArenaExperimentSettings run)
    {
        ApplyCombined(run);
        run.trainingProfile=MissPenaltyProfile; run.missedSwingReward=-.005f;
        run.hypothesis="Does a small completed-miss penalty improve hit selection without suppressing attacks, compared with the combined-reward control?";
        run.reasoning="Fresh 500k TOTAL steps, 16 arenas, seed 4107, 50 decisions/s. Same quick PPO settings and all combined rewards; only completed missed swings add -.005 each. " +
            "A resolved swing outside the cone or range is penalized once, including when both fail. Hits keep +.003 per actual HP; a 15-HP hit earns +.045. " +
            "No extra penalty for own dodge cancellation, knockout, round end, dead opponent or enemy invulnerability. Never penalize attack requests that were rejected. " +
            "Win +1, loss -1, timeout -.1, dodge +.02, facing up to .001/s capped .03, damage taken/healing 0 remain unchanged. " +
            "Risk: the model may avoid attacking. Compare fresh control and treatment using attacks, completed misses, hits, damage, wins and timeouts, not raw returns. " +
            "Evaluate final checkpoints in both deterministic and sampled modes against Baseline Bot, 200 matches each, seed 2027; report modes separately. " +
            "One short seed is a screen, not proof of optimal rewards. No overnight run is started. See docs/MISS_PENALTY.md.";
    }

    public static void ApplyCombined(ArenaExperimentSettings run)
    {
        ApplyQuick(run, false);
        run.trainingProfile = CombinedProfile;
        run.damageTakenReward = 0f; run.timeoutReward = -.1f;
        run.dodgeReward = .02f; run.facingReward = .001f;
        run.hypothesis = "Can damage dealt, successful dodge and gentle facing guidance with a mild timeout penalty improve early self-play combat?";
        run.reasoning = "Fresh 500k TOTAL steps, 16 arenas, seed 4107, same quick PPO hyperparameters. " +
            "Win +1, defeat -1, timeout -.1 each; actual HP dealt +.003/HP, HP taken 0, avoided enemy strike +.02, healing 0. " +
            "Facing earns .001 per simulation second times max(0, normalized facing dot opponent direction), capped at .03 per fighter per episode. " +
            "Dodge rewards require an in-range, in-cone enemy strike blocked by invulnerability; empty dodges earn zero. " +
            "This jointly changes several rewards, so compare the combination without attributing effects to one bonus. " +
            "Standing/staring, damage-healing cycles and evasion may still exploit shaping. Evaluate final frozen model for 200 Baseline Bot matches, seed 2027, both sides. " +
            "Use wins, damage, HP and timeout rates rather than raw returns. No demonstrations, no automatic overnight run. See docs/COMBINED_REWARDS.md.";
    }

    public static void ApplyStrongDamage(ArenaExperimentSettings run)
    {
        ApplyQuick(run, false);
        run.trainingProfile = StrongDamageProfile;
        run.damageDealtReward = .03f; run.damageTakenReward = -.03f;
        run.hypothesis = "At a matched 500k-step budget, does increasing only symmetric damage shaping from .003 to .03 per HP improve engagement and frozen baseline performance?";
        run.reasoning = "Fresh 500k TOTAL steps, 16 arenas, seed 4107. Same settings and linear schedules as quick-ppo-control-v1; the only experimental factor is damage shaping magnitude (10x). " +
            "Win +1, loss -1 and timeout -1 per fighter remain unchanged; heal/dodge/facing bonuses stay zero. " +
            "For illustration, 15 actual HP dealt gives +.45 instead of +.045. This tests early damage feedback, not an established optimum. " +
            "Damage shaping can change the preferred behavior, including trading or damage/healing cycles. Do not select by raw reward. " +
            "Evaluate final frozen models for 200 matched scenarios, seed 2027, deterministic actions; compare wins, damage, HP, hits, side dependence and timeouts. " +
            "Use a fresh quick control, retain historical results, and repeat promising configurations with independent matched seeds before a longer run. " +
            "The native pipeline audit passed, but that does not prove learning quality. See docs/DAMAGE_SCALE_SCREEN.md and Ng et al. (1999), https://ai.stanford.edu/~ang/papers/shaping-icml99.pdf .";
    }

    public static void Apply(ArenaExperimentSettings run)
    {
        run.rangeOnlyMissPenalty=false; run.approachTargetFraction=1f;
        run.initializeFromRunId=""; run.initializeFromCheckpoint=""; run.aimControl="absolute-vector-v1"; run.observationFrame=ArenaObservationFrame.World; run.approachReward=0f; run.facingOnlyNear=false;
        run.trainingProfile = Profile;
        run.mode = "self-play-damage-rewards"; run.algorithm = "PPO";
        run.seed = 4107; run.parallelArenas = 16; run.targetSteps = 20000000;
        run.batchSize = 1024; run.bufferSize = 20480; run.hiddenUnits = 256; run.layers = 2;
        run.learningRate = .0002f; run.trainingEpisodeSeconds = 30f;
        run.startDistribution = "uniform-angle-v1";
        run.winReward = 1f; run.lossReward = run.timeoutReward = -1f;
        run.damageDealtReward = .003f; run.damageTakenReward = -.003f;
        run.healedReward = run.dodgeReward = run.facingReward = run.missedSwingReward = 0f;
        run.evaluationMatches = 200;
        run.hypothesis = "A longer reward/rollout horizon, slower opponent turnover, greater network capacity and 20M-step budget may yield useful combat under pure self-play. Compare the joint setup with earlier exploratory runs, not a single-parameter ablation.";
        run.reasoning = Reasoning; run.conclusion = ""; run.checkpoint = "none";
    }
}

// Rate is per simulated second; the episode budget is independent of decision frequency.
public static class ArenaFacingReward
{
    public static float Increment(float alignment, float seconds, float rate, float earned)
    {
        return (float)System.Math.Max(0, System.Math.Min(.03f - earned,
            System.Math.Max(0, System.Math.Min(1, alignment)) * System.Math.Max(0, seconds) * System.Math.Max(0, rate)));
    }
}
