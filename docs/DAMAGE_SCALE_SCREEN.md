# Short damage-scale comparison

2 December 2026. Hypothesis: the current .003/HP damage feedback may be too weak for useful early combat learning. This test increases its magnitude tenfold while leaving terminal rewards and PPO configuration unchanged. This value is an experimental probe, not an optimality claim.

## Run separately from fresh models

1. Training: **Quick control: damage dealt + taken (500k steps, 16 arenas)**.
2. Training: **Quick comparison: 10x damage shaping (500k steps, 16 arenas)**.
3. Evaluate each final checkpoint against Baseline Bot: 200 matched scenarios, seed 2027, deterministic actions. Retain all per-match results. Do not mix sampled-action diagnostics into the primary comparison.

| Reward | Control | Treatment |
|---|---:|---:|
| Win | +1 | +1 |
| Loss | -1 | -1 |
| Timeout, each fighter | -1 | -1 |
| Actual HP dealt | +.003/HP | +.03/HP |
| Actual HP taken | -.003/HP | -.03/HP |
| Healing / dodge / facing | 0 | 0 |

Profiles are `quick-ppo-control-v1` and `quick-ppo-damage-scale10-v1`. Both use 500k total steps, 16 arenas, seed 4107, uniform-angle starts, 30s rounds, normalized 256x2 MLP, batch 1024 / buffer 20480, LR .0002 linear over 500k, entropy .005 linear, gamma .999, rollout 512, three PPO epochs, identical historical-opponent scheduling and four-thread CPU execution. Save every 125k; retain five checkpoints. Pure self-play, no demonstrations or scripted training opponents. Settings are saved with each run; previous results are preserved.

## Reasoning and risks

A 15-HP hit gives .045 in control and .45 in treatment. Stronger damage feedback may make meaningful exchanges easier to learn before wins are common. The symmetric coefficient is one experimental factor; this is not a repeat of removing only the damage-taken penalty, which failed to improve the earlier short screen. Stronger punishment may also suppress engagement, so a negative result is informative. Damage/healing cycles or reckless trading can improve shaped reward without improving wins.

This changes the objective relative to terminal rewards; it is not a uniform scaling of all rewards and has no guarantee of preserving optimal behavior. Reward-shaping theory motivates checking for unintended objectives, but does not establish .03 as best: [Ng, Harada and Russell (1999)](https://ai.stanford.edu/~ang/papers/shaping-icml99.pdf).

The native 50k-step pipeline audit passed, including observation/reward transport, actions, PPO updates on both teams and frozen opponents. That supports running learning experiments, not assuming all bugs are absent.

## Decision rule

Compare baseline wins first, then damage dealt, remaining HP, hits, side dependence and self-play timeout/knockout rates. Raw returns across these reward functions are not comparable measures of strength. Use the final checkpoint as the primary endpoint; intermediate checkpoints are exploratory. Use a fresh matched control; the earlier 500k control (0/200 baseline wins, 4.8 mean damage) is historical context.

If both final policies have zero baseline wins, damage alone is insufficient reason for an overnight run. Inspect engagement and learning curves, then choose another short test. If treatment improves wins and engagement, repeat both configurations with independent matched training seeds before extending to 2M and eventually overnight. A single-seed 500k screen cannot establish the globally best reward or rule out slower-learning candidates. Keep seed 2027 for validation; reserve unseen final-test scenarios for the selected policy.

Expected budget: roughly 6-15 minutes per run on this PC based on previous runs, plus evaluations; measured durations take precedence. No new training outcome is claimed. Experiment metadata and actual recorded results enter the next master notebook export automatically.
