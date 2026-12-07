# Frozen checkpoint vs Baseline Bot

## Run it

1. Open MainMenu, enter Play Mode, then **Training → Results & reasoning**.
2. Select the **500k terminal-baseline experiment** for the initial research reference. The final ONNX export is selected automatically. **Choose checkpoint** can select an intermediate ONNX inside that same run.
3. Keep validation seed **2027** for comparable development evaluations. Click **Evaluate selected checkpoint vs Baseline Bot (200 matches)**.
4. Watch the match counter. Evaluation uses 16 isolated arenas and stays in the dashboard. No Python trainer starts and no weights are updated.
5. On completion, inspect clean wins, Baseline Bot wins, double knockouts, timeouts, damage, HP remaining and duration. Export the master notebook to include the protocol and all match records.

**Stop evaluation** retains partial results as cancelled. Leaving Play Mode also cancels an unfinished evaluation. A partial result never satisfies the success target. Training, practice matches and evaluation cannot run concurrently through the dashboard.

## Protocol chosen before measurement

| Setting | Value / rationale |
| --- | --- |
| Purpose | Validation for development, not a final held-out test |
| Match count | 200: 100 scenarios each played twice, swapping model and bot positions |
| Seed | 2027 by default, separate from training seed 4107 |
| Starts | Alternating close (1.4) / normal (3) horizontal separation; seeded arena center/vertical variation with safe wall margins |
| Side pairing | Identical left/right positions per scenario; second match swaps which fighter occupies each position |
| Limit | 60 simulation seconds; permits longer fights than 15s training episodes while bounding stalled evaluations |
| Outcomes | Knockouts take priority at the cap. Double KO awards both a game-rule win. Timeout is a non-win for both. |
| Primary score | Model game-rule wins / all completed matches, including timeouts in the denominator |
| Additional score | Clean model knockout wins / all matches, so double knockouts cannot hide ambiguous outcomes |
| Target | At least 180 game-rule wins in a completed 200-match run; report double KOs separately |
| Policy | Frozen ONNX, inference-only, deterministic actions, Burst CPU, same 35-observation / 4-continuous + 5-choice action interface |
| Environment | 16 independent local 2D physics scenes; fixed timestep .02s, requested simulation speed 10x |
| Opponent | Existing Baseline Bot, forced into its light/heavy/dodge/heal tactics, reset before each match |

The 60s evaluation cap differs from training and must remain fixed across compared models. The model receives no remaining-time observation. Deterministic inference is a declared deployment choice, not proof that deterministic actions are stronger than stochastic sampling; compare that separately if needed. Paired scenarios reduce side bias but the two matches within a pair are correlated. Different physics/Unity versions can still produce numerical variation.

Do not use the same validation scenarios as the final test after tuning. Reserve new seeds for the final frozen configuration. A 90% observed rate does not establish that the true win probability is at least 90%.

## Freezing and provenance

Each evaluation creates a new subfolder under the selected experiment:

```text
evaluations/<evaluation-id>/
  protocol.json
  policy.onnx
  matches.jsonl
  summary.json
```

The checkpoint is copied to `policy.onnx` and SHA-256 verified before import. Its hash is checked again at completion. The original training checkpoint is never changed. The protocol records the source path/hash, seed, cap, inference mode, Unity version, and hashes of the arena scene, combat script, baseline controller and policy adapter. Results are scoped to this exact frozen artifact and protocol.

Unity temporarily imports a uniquely named model under ignored `Assets/_Game/LocalEvaluation/`. Normal cleanup unloads the evaluation scenes, disposes inference, restores previous settings and removes that import. The frozen copy in the report folder remains for reproducibility. Abrupt Editor shutdown may leave an ignored temporary import.

The communicator is disabled before Academy initialization, and every model agent uses `InferenceOnly`; there is no trainer process or reward update. A preflight checks observation/action shapes and runs one CPU inference before scheduling games. Import/runtime errors fail the evaluation rather than silently substituting a heuristic.

## Records and interpretation

Each match has a unique index, scenario pair/index seed, side, arena ID, exact starting positions, outcome, elapsed time, remaining HP and combat statistics for both fighters. Damage is actual HP removed; healed HP excludes overhealing. Attack counts are accepted starts. Healing/attack cancellations and attacks dodged are also recorded.

The dashboard recomputes summaries from match records and distinguishes complete, cancelled, failed and incomplete reports. Timeouts do not become wins because one fighter has more HP. Both-win outcomes are separate and can make the two fighters' game-rule win counts sum above the number of matches.

Notebook export embeds protocols, summaries and individual results; prints per-side scores and combat statistics; plots outcomes/damage/HP; and computes a descriptive paired-bootstrap interval for complete reports by resampling scenarios rather than individual side-swapped games. That interval has limitations: it reflects the observed scenario sample, and an all-win sample can produce a degenerate interval. It does not establish generalization or remove selection bias from repeated validation.

## Next research decision

Use the frozen terminal-only model's result as the reference before reward experiments. Compare future models under the same validation protocol, record independent training seeds, and keep training arena count/cadence fixed within reward comparisons. Preserve unsuccessful results. Human play against learned models and loss-triggered player adaptation remain later milestones.

References: [ML-Agents inference](https://github.com/Unity-Technologies/ml-agents/blob/develop/com.unity.ml-agents/Documentation~/Inference-Engine.md), [agent behavior modes](https://github.com/Unity-Technologies/ml-agents/blob/develop/com.unity.ml-agents/Runtime/Policies/BehaviorParameters.cs), and [empirical design in reinforcement learning](https://www.jmlr.org/papers/v25/23-0183.html). Implementation uses the installed ML-Agents 4.0.0 and Inference Engine APIs.

## Investigating side dependence

Use **Watch frozen model: 4 diagnostic matches (normal speed)** with the same selected checkpoint and seed. This runs one visible arena, two scenario pairs with swapped sides, no trainer and no weight updates. The overlay identifies the policy side and shows HP, combat action, aim vector and mean facing alignment (+1 toward the opponent, -1 away). Match records include mean aim, alignment and distance. These diagnostic reports are kept separately by purpose and cannot satisfy the 200-match validation target.

Code inspection: movement and aim are world-space XY for both agents; opponent offsets are other minus own; attacks test angle against the current facing direction; training already alternates sides. Training starts are horizontal, whereas validation also varies vertical offset. This is a distribution difference, not evidence of a coordinate bug. The observed 1/200 result (left: 42.2 mean damage, right: 0) warrants checking frozen-policy behavior before changing rewards or extending training. No observation/action semantics or training rewards were changed for this diagnostic.

## Sampled-action diagnostic

Select the larger-batch run `20261130-204605-83f98f70`, leave its final ArenaDuel.onnx checkpoint selected, and keep scenario seed 2027. Click **Evaluate sampled actions vs Baseline Bot (200 diagnostic matches)**. This uses the same policy, 100 paired scenarios, 16 arenas, 60s cap and CPU inference, but asks ML-Agents to sample the policy distribution rather than use deterministic outputs. No trainer starts and no learning occurs.

The report records `sampled-burst-cpu`, purpose `action-mode-diagnostic`, and inference seed 12345, set before attaching agents. The random stream is shared through the toolkit model runner; sample assignments can depend on batched agent order and completion timing. Scenario seed controls positions, while inference seed controls sampling initialization. Exact cross-platform repeatability is not promised. One sampling seed is exploratory evidence, not proof of superiority; repeat seeds would be needed for robust claims.

Compare wins, damage, hits and facing alignment with the same checkpoint's deterministic evaluation. A large gap would motivate investigating action distribution and inference behavior; poor results in both modes would suggest the policy itself is weak. These are hypotheses. Sampled diagnostic reports cannot satisfy the 90% validation target, and old results are preserved. Master notebook exports include both modes and their labels.

## Easier opponent diagnostics

Results & reasoning now offers **Diagnose vs Stationary target (200 matches)** and **Diagnose vs Approaching target (no attacks) (200 matches)**. Select the same final checkpoint and seed 2027 for both. Each uses the existing 100 paired close/normal starts, both sides, 60s cap and 16 isolated arenas. No weights or rewards are updated; training remains pure self-play.

The stationary target requests zero movement, attacks, dodges and heals. Normal collision/knockback still applies; it is not an immovable object. The approaching target faces and approaches the model at normal movement stats, stops at 85% of light-attack reach, and never attacks, dodges or heals. Both retain normal HP and damage rules. The baseline default controller and benchmark remain available.

Protocol files record opponent name/mode and diagnostic purpose. Summaries, per-match records and notebook plots remain separated by evaluation and opponent. Neither easy opponent can satisfy the Baseline Bot target, even with 200 wins. Existing legacy baseline protocols remain compatible. Internal historical fields named `baselineWins`, `baseline` and `meanBaselineDamage` represent the selected opponent; use the protocol name when interpreting diagnostic reports.

Interpret damage/hits, win/timeout frequency and side-specific aiming before drawing conclusions. Success on easier targets but failure against baseline suggests pressure matters; failure on both suggests basic control remains weak. It does not by itself establish the cause. Inactive-target timeouts are expected when a model cannot finish a fight; don't mistake surviving 60 seconds for fighting skill. These are evaluation-only diagnostics, not curriculum training or evidence of human adaptation.

Validation (2 December 2026): native Unity interface check `check-20261202-143820-3f9b7f8d` passed 43 cases / 1,724 assertions, including both controller behaviors and absence of combat actions. Editor/player compilation passed. Foundation fixtures cover legacy baseline compatibility, invalid mode rejection and refusal to count 200 easy-opponent wins as the baseline target. Notebook export fixtures executed 28 code cells, including separately named opponents. These are implementation checks, not new frozen-policy evaluation results.

### Sampled actions against easier opponents

Each easier target also has a **Sampled actions vs ... (200 matches)** button. Use the same frozen checkpoint and scenario seed as its deterministic counterpart. This uses the existing sampled inference path (inference seed 12345); the protocol records sampled inference, selected opponent and diagnostic purpose. No training occurs. Compare attack/hit counts, damage, wins and side-specific behavior to determine whether deterministic action selection hides behavior present in the distribution. A single stochastic evaluation seed does not establish a robust success rate; all such results remain separate from the deterministic baseline target.

Sampled diagnostic result (2 December 2026), combined-reward run `20261202-142400-33e378d6`: stationary 0/200 wins, 10.875 mean damage, 95 total hits; approaching non-attacker 200/200 wins, 100 mean damage, 918 hits, mean 15.48s. Both deterministic counterparts had zero wins/damage/hits. Checkpoint hash and scenario seed matched; frozen hashes were verified unchanged. This establishes action-mode sensitivity, not baseline strength or learned skill over random actions. No untrained control was tested. Sampled baseline evaluation is the next diagnostic; preserve deterministic and sampled protocols separately.
