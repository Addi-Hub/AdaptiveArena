# Frozen-policy action diagnosis

Completed 2 December 2026. Six 200-match evaluations, 16 isolated arenas, scenario seed 2027, fixed 0.02-second ticks, decision period 1. No learning or reward changes. Each checkpoint was frozen and hashed before evaluation.

| Model | Deterministic wins | Sampled wins | Deterministic damage/match | Deterministic hit rate |
|---|---:|---:|---:|---:|
| previous-candidate | 118/200 | 75/200 | 178.3 HP | 36.9% |
| fresh-world | 0/200 | 0/200 | 0.0 HP | No attacks |
| fresh-relative | 0/200 | 1/200 | 24.1 HP | 9.7% |

## Findings

Action-choice diagnosis: six complete frozen evaluations, 1200 matches total, seed 2027, 16 arenas, 50Hz decisions; no training or reward changes. Previous candidate scored 118/200 deterministic and 75/200 sampled; fresh world 0/200 in both modes; fresh relative 0/200 deterministic and 1/200 sampled. Previous 64.5% seed-2028 result and all models remain preserved. The candidate repeat is 59% on seed 2027; previous seed-2027 result was 63.5%. Deterministic action selection does not guarantee bit-identical simulator reruns; preserve both results. 

### previous-candidate

This candidate faces within 30 degrees on 97.0% of ticks but commands retreat on 84.5%, stays near walls on 81.7%, and misses 59.9% of accepted swings on range alone. Deterministic hit rate 36.9%; sampled 20.4%, with 20.6% of swings cancelled by its own dodge. Its main measured weakness is distance/attack timing, not missing opponent orientation. Held-command shares count physics ticks, not accepted actions or independent decisions; max reach is not a valid-hit test. All six checkpoints/scenarios/code hashes and attack outcome accounting audited. Reused validation set and one inference seed per mode; no universal causal claim. Preserve stronger candidate and isolate distance/attack-timing changes in the next short experiment before a longer run.

### fresh-world

Deterministic combat command is idle on 100% of sampled ticks, with 0 accepted attacks. Initial-state ONNX probes choose idle for all 200 states although idle probability averages only 34-40%; attacks remain possible when sampling. Sampled model accepted 4128 attacks and dealt 42.7 HP/match but won 0/200: this is an ineffective learned action distribution, not evidence that the attack input is disconnected. Facing within 30 degrees only 14.3% deterministically; retreat commands 80.6%. Held-command shares count physics ticks, not accepted actions or independent decisions; max reach is not a valid-hit test. All six checkpoints/scenarios/code hashes and attack outcome accounting audited. Reused validation set and one inference seed per mode; no universal causal claim. Preserve stronger candidate and isolate distance/attack-timing changes in the next short experiment before a longer run.

### fresh-relative

Deterministic model is within max attack reach on 83.1% of ticks but faces within 30 degrees on only 20.3%. Of accepted swings, 58.6% fail on aim alone and 1.1% on both aim and range; 20.3% fail on range alone; hit rate 9.7%. Sampled hit rate falls to 5.9%, with 20.0% of swings cancelled by its own dodge and 346/356 heals cancelled. Being close alone does not ensure a hit. Held-command shares count physics ticks, not accepted actions or independent decisions; max reach is not a valid-hit test. All six checkpoints/scenarios/code hashes and attack outcome accounting audited. Reused validation set and one inference seed per mode; no universal causal claim. Preserve stronger candidate and isolate distance/attack-timing changes in the next short experiment before a longer run.

## Interpretation and next experiment

There is no single demonstrated input failure that explains all three policies. The fresh world policy chooses idle; the fresh relative policy approaches but aims poorly; the previous candidate tracks the opponent but retreats beyond striking range. The existing scripted interface checks plus successful attacks by the same frozen models in sampled mode argue against a disconnected attack control. They do not prove every implementation detail is correct.

Use the preserved stronger candidate and its compatible world frame as the reference for a short controlled distance/attack-timing experiment. Measure successful strike geometry, retreat time, healing completion and baseline wins together; retain the unchanged-reward control. Do not remove dodge cancellation, auto-aim, force approach, or declare more training a guaranteed fix. Do not switch to sampled inference on these scores. New reward values or longer training were not tested in this task.

## Measurement and validation

Command percentages count held commands per physics tick after the first reset tick, not attempted API calls or accepted actions; cooldowns and windups can prevent execution. Toward/away thresholds are +/-0.1 of movement dot opponent direction; strafing may fall in neither category. Facing uses 30 degrees; attack traces use each attack's actual half-cone/reach at resolution. Near-wall means within 0.75 arena units of floor bounds. Tick summaries weight simulation time; per-match means weight matches equally. Actual velocity can include dodge and knockback.

Accepted swings have one start and one terminal trace. Mutually exclusive outcome categories use cancellation first, then hit/enemy dodge, then wrong aim/range. Percentages use all accepted swings, not only misses. Audits verify all 1200 match identities, paired starts, model hashes, relevant combat/adapter/scene hashes, command tick accounting, accepted start counts, hits, and damage sums. Initial-state ONNX probabilities use the correct frame and all-action masks; they describe only full-health, zero-velocity starting states, not full-match action frequencies.

The new counters live only in evaluation code; gameplay, observation/action adapters, trained weights and rewards are unchanged. Editor and player scripts compiled. Dashboard cards and master notebook expose the new tick summaries; raw attacks.jsonl remains beside each evaluation. The report and action-diagnostic-results.json preserve exact evaluation IDs and per-side results.

Six diagnostic evaluations are a comparison on reused validation scenarios, not a held-out final test or a universal algorithm ranking. One sampled inference seed is not an uncertainty estimate. Repeated deterministic evaluation of the old candidate differed from its earlier score; deterministic policy outputs do not establish simulator reproducibility. Do not silently replace earlier results.

![Comparison](../../../outputs/action-diagnostic-comparison.png)
