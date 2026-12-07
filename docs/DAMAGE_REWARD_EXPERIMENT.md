# Damage-reward experiment

The varied-angle control `20261130-165337-aa9869ea` completed 500k steps but scored 0/200 baseline wins, 0.3 mean damage, and only two knockouts in 624 self-play episodes. This motivates testing a denser combat signal; it does not prove sparse rewards are the sole cause.

Click **Start 500k-step damage-reward experiment (16 arenas)**. This is a fresh model with seed 4107, 16 arenas, uniform-angle starts and the same PPO configuration as the varied-angle control. Rewards: +1 win, -1 loss, -1 each on timeout, +.003 per actual HP dealt, -.003 per actual HP taken. No healing, dodge or facing bonuses. Checkpoints every 50k, final budget 500k. Earlier runs and models are preserved.

Actual HP change is capped at remaining health; missed attacks and invulnerable dodges give no damage reward. A 15-HP hit gives +.045 to its attacker and -.045 to its recipient; a 30-HP hit gives +.09/-.09. Dealing 100 HP totals +.3 before discounting. This scale is a hypothesis, not an established optimum: healing permits damage beyond 100 HP, and discounted step timing also matters. Damage exchange can become attractive without winning, so track knockouts, timeouts, damage and final wins, not training reward alone.

Terminal rewards use AddReward so a terminal hit's damage reward is preserved. Each episode records terminal rewards in existing team0Reward/team1Reward fields, plus damage components and undiscounted totals in separate fields. Inference evaluation never configures training reward coefficients and never updates weights.

After training, evaluate the final checkpoint with 200 matches, validation seed 2027. Compare against the varied-angle control, split by side. Keep the starting geometry fixed for this comparison. One seed is preliminary; repeat matched seeds before strong claims and reserve unseen scenarios for final testing. Do not select a winning intermediate checkpoint using the final held-out evaluation set.

The requested preset now uses 16 simultaneous arenas sharing the same 500,000-step budget (not 500,000 each). Team-switch cadence follows the existing 4000 × arena-count rule. Compared with the one-arena control, arena count and reward design both change; any improvement cannot be attributed to reward design alone. A matched 16-arena terminal-only varied-angle control would be needed to isolate that effect.

## Longer-budget experiment

Click **Start 2M-step damage-reward experiment (16 arenas)** for a fresh model. Seed 4107, varied starts, rewards and PPO settings match the 16-arena 500k run `20261130-175116-69810a2c`. It uses 2,000,000 total steps, not per arena, and retains up to 41 checkpoints at the existing 50k interval so early comparison points survive pruning. All old models remain untouched.

After training, select this run under Results & reasoning. Use Choose checkpoint to evaluate the numbered ArenaDuel ONNX files nearest 500,000 and 1,000,000 steps, then evaluate the final ArenaDuel.onnx near 2,000,000 steps. Run each for 200 matches with validation seed 2027; record the actual step in each filename because trainer batch sizes can overshoot boundaries. The chooser starts inside the selected run; numbered exports are under trainer/checkpoint/ArenaDuel. Model copies and fingerprints make each evaluation identifiable.

This tests a longer optimization horizon, including its schedule effect: the linear learning-rate schedule now decays over 2M steps, so learning rate at 500k differs from a completed 500k run. Do not describe the intermediate checkpoint as an exact replication. Compare baseline wins, damage, HP, side dependence and self-play knockout/timeout trends; training return alone is insufficient. Use separate unseen seeds for final testing after development choices.

## Larger-batch comparison

Click **Start 2M-step larger-batch experiment (512 / 8192, 16 arenas)**. This trains a fresh model using batch 512 and buffer 8192 instead of 128/1024. All other preset settings match run `20261130-180334-c64c24c9`: seed 4107, 16 arenas, 2M total steps, 64x2 network, uniform-angle starts, terminal +1/-1/-1 and damage +.003/-.003 per HP. The same 50k checkpoint interval and retention apply.

The hypothesis is that experience pooled over a larger buffer may yield more consistent learning. These two parameters are changed together as an update-size configuration; this cannot identify their separate effects. A larger buffer means fewer policy-update cycles per fixed step budget, and the number of minibatches per cycle also changes. No improvement is guaranteed.

Control evaluations at approximately 500k / 1M / 2M scored 4 / 1 / 1 wins out of 200, with mean damage 26.875 / 59.95 / 25.975. This non-monotonic pattern motivates investigation but does not by itself establish PPO instability: deterministic evaluation, changing self-play opponents and sampling variation also matter. Evaluate the same three new checkpoints with 200 matches and seed 2027. Compare external win rate, damage and side dependence alongside self-play outcomes, not raw reward alone. Repeat matched training seeds before claiming general superiority. Previous runs remain intact.
