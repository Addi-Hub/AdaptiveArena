# Fast reward screening: damage taken vs no penalty

Date: 2 December 2026. Profiles: `quick-ppo-control-v1` and `quick-ppo-no-damage-taken-v1`.

## Verify accounting first

In overnight control `20261202-011359-f8b381c5`, all 12,791 episode records contained terminal, damage and total components. There were zero mismatches between total and terminal plus damage, within .00001. In 1,921 timeout episodes, at least one fighter retained a positive net damage component. Example: arena 0 episode 233 recorded +.315 damage reward plus -1 timeout = -.685 total. These are recorded undiscounted totals, not a trace of what Python received or the discounted PPO returns.

The hypothesis is that immediate punishment for taking damage could discourage engagement when winning is rarely discovered. It has not been established as the cause. Negative total reward does not mean damage reward was erased.

## Two short, matched runs

In Training, run these separately:

1. **Quick control: damage dealt + taken (500k steps, 16 arenas)**.
2. **Quick comparison: damage dealt only (500k steps, 16 arenas)**.

Both start fresh with 500,000 total steps, 16 arenas, seed 4107, normalized 256x2 MLP, batch 1024, buffer 20480, LR .0002 linear over 500k, gamma .999, rollout 512, 30s rounds, the same historical opponent schedule and CPU/thread settings. Checkpoints are every 125k, keeping five. The only gameplay/training coefficient difference within this matched pair is damage taken:

| Reward | Quick control | Quick comparison |
|---|---:|---:|
| Win | +1 | +1 |
| Loss | -1 | -1 |
| Timeout, each fighter | -1 | -1 |
| Actual HP dealt | +.003/HP | +.003/HP |
| Actual HP taken | -.003/HP | **0** |
| Heal/dodge/facing bonuses | 0 | 0 |

The recipient still loses health and can lose the fight. Successful hits still earn the attacker actual-HP rewards. Removing damage-taken punishment may encourage engagement but could also cause reckless trading or repeated damage/healing rather than finishing the fight.

At the last measured rate of about 730 steps/s, each run would take about 11.4 minutes; 10-15 minutes is an estimate, not a guaranteed duration. Total screening time is roughly 20-30 minutes plus evaluation. Earlier models and results are preserved. The existing overnight button remains available, but it is not the button for this screen.

## Evaluate and escalate

Evaluate each final checkpoint for 200 paired matches against the unchanged Baseline Bot, seed 2027, deterministic actions as the primary mode. Compare wins, HP, damage, hits, side dependence and self-play timeout/knockout frequency. Do not select solely on raw return: the reward functions differ. More attacks or damage without more wins does not satisfy the goal.

This short comparison cannot establish the globally best rewards or rule out setups that need more experience. If a candidate shows useful engagement and stronger external results, extend matched candidates to 2M, repeat promising configurations with additional matched seeds, and only then validate with an overnight budget. If both screens fail, investigate the learning pipeline instead of declaring either reward design disproven.

Both quick runs have a schedule that decays over 500k, so compare them with each other. They are not exact replications of the first 500k steps from the 20M run. Keep sampled-action diagnostics separate and reserve unseen scenario seeds for final testing.

The C# settings comparison verifies matching fields other than the selected coefficient and research metadata. The Python test verifies identical generated trainer configurations. Hypotheses, profiles, actual trainer configuration and results are included in master export. No new training outcome is claimed here.
