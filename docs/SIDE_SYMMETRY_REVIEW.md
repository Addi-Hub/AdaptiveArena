# Left/right performance investigation — 2 December 2026

The checks found a learned directional difference, with no reproduced left/right gameplay defect in the tested cases. The candidate usually opens by retreating when starting on the left and advancing when starting on the right. The weaker side takes more damage and heals more often. This is consistent with a learned tactical weakness, but does not prove that it explains every lost match.

Rewards, observations, controls, gameplay, scene and model weights were not changed. The only Unity code change extends the scripted interface verification with a mirrored baseline-bot case. These scripted inputs are tests, not demonstrations or training opponents. No training was started.

## Scene, controls and observation checks

The actual Unity scene has equal fighter rigidbody properties, collider radius, health and attack settings. West/east and north/south walls have mirrored positions and matching sizes. Both fighters use the same `MeleeFighter` implementation. Movement, distance/cone hit detection, knockback, healing and dodge calculations do not branch on starting side. The baseline uses opponent-relative direction for aiming, approach, retreat and dodging; no side-specific branch was found.

The 35 observations use arena-relative world positions, world velocities and world facing directions, plus distance, signed orientation, visible combat state and wall distances. They are correctly signed, but are not an opponent-relative canonical representation. The neural network is therefore free to learn distinct behavior for opponents to its left versus right; symmetry is not built into the architecture. Signed turn actions rotate consistently in world space. Do not silently change observation coordinates for an existing checkpoint: its learned input meanings and normalization depend on the current interface.

Training starts were already balanced in the completed records: source run `20261202-161500-332ec194` has 424 team-0 left starts and 426 right starts; candidate continuation `20261202-172002-5e3db767` has 210 left and 208 right. This rules out a large side-count imbalance in these recorded episodes, not differences in which trajectories the PPO updates emphasized.

## Runtime verification

Before extending the tests, the actual Unity interface suite passed 45 cases and 1,876 assertions. Existing cases cover both fighter roles, observations and light/heavy hits across eight directions, movement axes/speed, signed orientation, attack rotation, cancellation, dodge, heal, rewards and terminal/reset behavior.

Added `BaselineSymmetryCase` in `ArenaLearningInterfaceChecks.cs`. It runs the actual baseline controller against a scripted test opponent for 300 fixed ticks (six game seconds) per orientation, with left/right reflection and both full-health and 40-HP starting fixtures. It compares every tick's mirrored positions, velocities, facing, HP, heal charges, combat flags and all 35 observations; action event counts must match. Coverage assertions require actual baseline light attacks, dodging and healing rather than accepting an idle pass. Reflection negates x-vector components and signed cross products and swaps left/right wall observations. Tolerance for continuous state is .003; discrete state and counts must agree exactly.

The extended suite passed **46/46 cases and 27,682 assertions**. Actual report: `check-20261202-180151-8ff65893.json`, copied to workspace `outputs/side-symmetry-interface-check.json`. Editor compilation and actual Unity execution passed. This is strong evidence for the tested mappings and baseline cases, not an exhaustive proof of all collisions, simultaneous attacks or execution-order behavior. Existing same-role update order can affect near-simultaneous knockouts; it does not switch just because positions are reflected.

## Observed policy behavior

Per-side values below come from the already completed fresh seed-2028 evaluation, 100 matches per starting side, deterministic inference, fixed Baseline Bot, no learning.

| Candidate measure | Starts left | Starts right |
|---|---:|---:|
| Wins | 81/100 | 48/100 |
| Mean damage dealt | 192.15 HP | 164.45 HP |
| Mean HP remaining | 29.4 | 15.4 |
| Total damage taken | 7,135 HP | 10,845 HP |
| Healing started | 5 | 62 |
| Attacks cancelled | 16 | 44 |
| Successful attack dodges | 0 | 0 |

Damage can exceed initial health because fighters heal. Cancellation counts include knockouts, so the greater cancellation count is not evidence that the policy is cancelling all those attacks through its own dodge.

Also probed each model's exact exported deterministic ONNX graph on 200 recorded starting states, then on x-reflected and 180-degree-rotated copies. An ONNX reference CPU evaluator executes only the dependencies of the deterministic outputs, preserving all trained weights and normalization; unused stochastic branches are excluded in memory. This is an offline initial-state diagnostic, not a Unity match rollout or an additional win-rate evaluation. Repeat execution gave identical outputs.

The candidate's mean initial movement toward the opponent is **-.398 on left starts** (retreat) and **+.548 on right starts** (advance), on a normalized input scale. The source shows a similar difference (-.367 versus +.563), so this pattern predates the latest continuation. These side averages use varied starting states; controlled reflection probes additionally hold state geometry equal up to reflection.

For x-reflected states, the candidate selected a different discrete action in 85/200 cases; its continuous movement differed from the correctly reflected original output by .531 mean absolute component error. A 180-degree rotation changed its discrete choice in 97/200 cases. The original source also lacked symmetry (28/200 reflection and 76/200 rotation disagreements). The MLP is not constrained to be equivariant, so this is not itself an implementation bug. It demonstrates that the policy responds differently to equivalent orientations.

At full-health starts, the candidate requested heal in 10/100 left cases and 43/100 right cases. Such requests are rejected by the unchanged gameplay rule requiring missing HP; these are attempted initial actions, not completed heals. This is another policy weakness, distinct from the actual heal counts above. No action masks or rewards were changed to hide it.

## Decision

Keep the preserved 64.5% candidate as the best-supported current checkpoint. There is no evidenced production bug to patch from this investigation. Further reward changes are not justified by this side check.

The next controlled learning experiment should address orientation generalization: compare the current world-coordinate interface with a versioned opponent-relative or consistently canonical observation/action frame, keeping rewards and other PPO settings fixed. That interface change requires a new compatible training run; existing checkpoints must retain their current adapter. Balanced random starts alone are already present and did not eliminate the weakness. Preserve side-specific evaluation and measure approaching/retreating, valid attack timing and invalid heal requests. Do not assume more steps alone will remove the bias. The 90% target remains unfinished.

Reproducible artifacts: `outputs/review_side_symmetry.py`, `side-symmetry-results.json`, `side-symmetry-scene-audit.json` and the copied Unity report. The initial-state probe uses the existing scenario set for diagnosis; seed 2028 remains consumed and must not be presented as an untouched final test after future tuning.

The candidate's prior dashboard conclusion was preserved exactly and this investigation appended. The master notebook was re-exported and verified to contain the new 46-case report and reviewed findings. All 14 code cells executed successfully with 29 recorded runs. Existing chart rendering/layout/figure-count warnings remain; there were no execution exceptions. Previous notebook and interface-check source snapshots are preserved. No training or evaluation remains active.
