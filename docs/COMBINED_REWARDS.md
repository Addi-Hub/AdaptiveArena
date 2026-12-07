# Combined rewards short experiment

Profile `quick-ppo-combined-rewards-v1`, 500k total steps, 16 arenas, fresh model, seed 4107. Start from Training with **Quick experiment: damage + dodge + facing**. The preset automatically starts the trainer and arenas through the existing bridge. Earlier models/results remain untouched.

| Event | Reward |
|---|---:|
| Win | +1 |
| Defeat | -1 |
| Timeout | -.1 each fighter |
| Actual HP dealt | +.003 per HP |
| HP taken | 0 |
| Enemy strike avoided through dodge invulnerability | +.02 per strike |
| Facing opponent | up to +.001 per simulated second, cap +.03 per fighter/episode |
| Healing | 0 |

A successful dodge is the existing combat event emitted when a resolved enemy swing passes its reach/cone check but finds the defender invulnerable. Each attack resolves once; pressing dodge, moving away from a missed swing, or an out-of-range swing earns no dodge reward. This operational definition measures invulnerability blocks, not all skillful evasions.

Facing uses max(0, normalized facing dot normalized opponent direction), multiplied by fixed simulation seconds and the saved per-second coefficient. Perpendicular/away or coincident positions earn zero. No reward is added after either fighter dies. The cap resets every episode. This is intentionally a small guide: perfect alignment for 30s earns .03, which by itself cannot offset the -.1 timeout penalty. Other bonuses can still make a timeout return positive. Actual defeat remains -1. All accrued components remain part of the terminal return.

PPO settings match the earlier quick screen: normalized 256x2 MLP, batch 1024 / buffer 20480, LR .0002 linear over 500k, entropy .005 linear, gamma .999, rollout 512, three epochs, 30s rounds, snapshot 50k / swap 25k / team change 200k / pool 10 / latest .5, CPU four threads. Checkpoints every 125k, keep five. No demonstrations or scripted opponents for training.

This jointly changes damage-taken punishment, dodge/facing guidance and timeout penalty. It tests a combination, not the isolated cause of improvement. The values were agreed for a short test, not established as optimal. Shaping may encourage damage/healing cycles, passive facing or repeated evasion. Keep raw return separate from combat performance.

After training, evaluate the final frozen checkpoint for 200 Baseline Bot matches, validation seed 2027, deterministic actions and both sides. Compare wins first, then damage, remaining HP, side dependence and self-play timeout rate. Intermediate checkpoints are exploratory. Do not schedule an overnight run merely because return rises. If promising, repeat with independent seeds and remove individual bonuses in later ablations. Reserve unseen scenarios for final testing.

Episodes record separate terminal, damage, dodge, facing and total rewards plus successful-dodge counts. Notebook exports display those components where recorded; old missing fields are not treated as measured zeros. No outcome is presumed.

## Validation

Native Unity interface check `check-20261202-142214-324dcbfb` passed 42 cases / 1,720 assertions, including successful-dodge bonus, facing rate/cap and guidance ledger resets. Twenty Python tests passed, including profile coefficient validation and identical PPO settings to the quick control. Formula checks cover multiple fixed timesteps, partial/away alignment, budget exhaustion and mild-timeout routing. Editor/player source compilation and 28 notebook code cells passed. This validates implementation behavior; no trained-policy improvement is claimed.
