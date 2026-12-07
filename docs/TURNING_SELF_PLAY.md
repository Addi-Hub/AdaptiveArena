# Turning-speed close-start self-play

Profile `quick-ppo-turn-close-v1`. Fresh 500k total steps, 16 arenas, seed 4107, same quick PPO configuration. Dashboard: **Train turning-speed aim: close self-play (500k steps, 16 arenas)**. The setup changes several design choices together for a time-limited screen; it cannot isolate each cause or guarantee wins.

## Controls and compatibility

35 visible-state observations remain. Three continuous actions replace the previous four: world movement X/Y and signed turn speed, capped at 360 degrees per simulated second. Zero holds facing; positive rotates counterclockwise, negative clockwise. The five combat choices remain idle/light/heavy/dodge/heal. Decisions remain 50Hz. The new adapter still permits mid-swing rotation and dodge cancellation. Player mouse controls, fighter movement/combat stats and Baseline Bot behavior are unchanged. No auto-aim, forced hits, demonstrations or scripted training opponents are introduced.

Saved settings and evaluation protocols carry `aimControl=turn-rate-v1`. Evaluation imports the matching three-output model and adapter; old runs retain four-output absolute-vector aim. Checkpoints remain inside their run folders and mismatched output widths fail preflight. A new model is trained; no old ONNX weights are relabeled or overwritten. The shared ArenaDuel behavior name remains but trainer processes and artifacts are isolated by run.

## Close-start phase

Seeded angles, arena positions and sides still vary. Half the starts are 1.4 units apart (inside sword reach), half 2.2 (just outside), initially facing each other. This gives attacks early opportunities while retaining some approach learning. It is phase one, not a demonstration of general pursuit. Wider starts should be introduced by a later compatible continuation only after engagement is demonstrated; this setup does not automatically advance based on an unverified metric. External evaluations continue to use normal close/normal paired scenarios, not only the easier training starts.

## Rewards

Win +1, defeat -1, timeout -.1 each, actual HP dealt +.003/HP, successful dodge +.02, damage taken/healing/miss 0. Facing retains +.001 per simulated second times positive normalized alignment, cap .03 per episode, but is paid only within maximum attack reach plus .5 units. Approach pays .01 per new best unit of reduced distance outside maximum reach, requires own movement input toward the opponent and is capped .05 per episode. The best distance is updated even without payment, so waiting for the enemy or oscillating cannot bank progress for repeated collection. Opponent motion can still contribute to joint distance reduction; the reward is not perfect causal attribution. Starting already within reach produces no approach credit. Standing close produces none.

Episode logs retain separate damage/dodge/facing/miss/approach/terminal/total components. New metadata and rewards enter the master notebook export. The new approach recording flag distinguishes historical missing data from measured zero.

## Training and evaluation

Pure PPO self-play, normalized 256x2 MLP, batch 1024 / buffer 20480, LR .0002 linear over 500k, entropy .005 linear, gamma .999, rollout 512, three epochs, 30s rounds; snapshot 50k / swap 25k / team change 200k / pool 10 / latest .5. CPU four threads. Save every 125k; keep five. No overnight schedule is started automatically.

Check actual hits, knockouts and timeout trends; then evaluate the final frozen model for 200 Baseline Bot matches, validation seed 2027, both sides, deterministic and sampled actions separately. Pure self-play success is not evidence of baseline strength. If deterministic attacks/hits remain absent, stop escalating the budget and report the failure honestly. A short single-seed joint setup cannot establish the best algorithm, rewards or controls.

## Wider-start continuation

For a completed turning-speed run, Results & reasoning offers **Continue this turning model: wider starts (+500k steps, 16 arenas)**. Profile `quick-ppo-turn-wide-v1` copies the parent's final `checkpoint.pt` into the child as `initial-policy.pt` and verifies SHA256. `initialization.json` records lineage and is embedded in master exports. Python validates the parent's completed status, aim control and architecture before loading it. The parent stays unchanged.

The child runs 500k additional steps with the same controls/rewards/PPO settings and the standard 1.4/3-unit varied-angle starts. ML-Agents initializes saved policy/optimizer modules but resets trainer steps and the LR/entropy schedules, and rebuilds the historical opponent pool. This is a staged curriculum, not an exact resume of one uninterrupted 1M run. Additional experience, changed starts and schedule restart are confounded. Final model selection must use frozen evaluations and retain the parent if continuation regresses. Automatic curriculum advancement is not implemented.

Implementation checks: 23 Python tests passed, including profile validation, frozen parent copying and traversal rejection. Foundation/export fixtures and 28 notebook code cells passed. Editor/player compilation passed. Native Unity interface checks passed 45 cases / 1,876 assertions, including turning and approach guidance. The actual close-start trainer connected and exported a three-continuous-action model; ONNX validation passed. These implementation checks are distinct from gameplay performance.

## Observed results — 2 December 2026

Both runs completed successfully with 16 arenas. Close-start run `20261202-154544-c0ebf8cc` trained 500k steps in 411.9 seconds. Wider-start child `20261202-160023-9c8abcb9` trained another 500k in 427 seconds. Training had 464 / 584 completed episodes, respectively, and timeout shares decreased from 151/464 to 88/584. These are self-play statistics, not baseline win rates.

Frozen Baseline Bot validation used seed 2027, 100 varied scenarios each played from both sides, 200 matches per mode, the same combat/baseline/adapter code, and no learning. Each evaluation's copied model hash matches its source. Parent initialization hashes are unchanged.

| Model | Deterministic wins | Mean damage | Total hits | Sampled wins | Sampled mean damage |
|---|---:|---:|---:|---:|---:|
| Close-start 500k | 12/200 (6%) | 89.625 | 674 | 0/200 | 33.15 |
| Wider-start +500k | 91/200 (45.5%) | 159.225 | 1,093 | 10/200 (5%) | 84.775 |

All four batches completed without timeouts or double knockouts. Damage can exceed 100 because the opponent heals. Mean deterministic facing alignment rose from .719 to .964 (cosine alignment). The child is the stronger candidate on this validation set; keep the parent for reproducibility. The earlier absolute-vector combined-reward model had 0/200 deterministic wins and zero deterministic damage on the same baseline protocol, but the control/start/reward changes are bundled and are not an isolated ablation.

The original no-hit failure is substantially reduced, but the 90% baseline objective is **not met**. Sampled execution remains much weaker than deterministic execution. These are single-training-seed, repeatedly consulted validation results; they do not prove generality, optimal rewards, or final-test performance. More experience, wider starts and schedule restart are confounded. Do not select an overnight setup solely from self-play Elo or mean reward. A defensible next experiment holds these controls/rewards fixed and tests a further bounded continuation, followed by fresh evaluation; final success still needs held-out scenarios and more training seeds.
