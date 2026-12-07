# Matched learning-rate continuation screen

2 December 2026. Start both runs from the exact numbered PyTorch checkpoint corresponding to `20261202-161500-332ec194/ArenaDuel-249876.onnx` (51.5% deterministic baseline validation wins). Keep all earlier checkpoints intact. Baseline target remains 90%; this single-seed screen does not establish optimal parameters.

Control: LR .0002. Treatment: LR .00005 (four times lower). Both train 250k additional PPO self-play steps across 16 arenas, seed 4107, linear LR schedules over the same budget, identical entropy schedule and historical-opponent settings. Controls, observations, rewards, 30s rounds, starts, normalized 256x2 network, batch 1024 / buffer 20480, rollout 512 and three epochs remain equal. Both reset trainer steps/schedules and rebuild the opponent pool in the same way. The one configured treatment difference is learning rate. CPU execution remains four threads.

Select the original run in Results & reasoning and put the numbered ONNX checkpoint in the checkpoint field. The two learning-rate comparison buttons create separate runs; each loads its matching numbered `.pt`, freezes a copy and records SHA256 provenance. They do not load the source run's final checkpoint accidentally. Paths outside the source run and missing/mismatched filenames are rejected. The trainer validates both profiles, 250k budgets and rates.

Save every 50k steps; retain six checkpoints. Evaluate frozen snapshots nearest 50k, 100k, 150k, 200k and the final export, with 200 matched Baseline Bot scenarios each, validation seed 2027, both sides, deterministic actions primary and no learning. Step filenames can be slightly below the configured interval due to ML-Agents' batched rollout bookkeeping; record exact filenames/hashes. Evaluate after training completes so evaluation does not interrupt or alter the training process. No automatic early stop based on baseline results. Sampled execution remains a separate diagnostic and must not be mixed into deterministic success claims.

Compare full checkpoint trajectories, final performance, best observed performance, damage, HP, hits, heal/dodge use and cancellations; do not select by self-play Elo or return alone. Preserve the starting checkpoint if neither improves. Repeated validation and checkpoint selection introduce selection bias. A promising result requires repeat training seeds and held-out final scenarios before claiming reliable mastery.

Implementation checks: 24 Python tests, including equal configs except learning rate and exact intermediate-weight loading, passed; Unity editor/player code compilation passed. Actual trainer initialization and saved settings are verified for each run. These are implementation checks, distinct from learning success.

## Observed screen results

Both runs completed successfully. Control `20261202-164848-37459b5e` took 206.875s; lower-rate `20261202-165335-5699cc7a` took 205.25s. Source checkpoint SHA256 was identical for both frozen initialization copies.

| Additional steps | Control .0002 wins / 200 | Lower .00005 wins / 200 |
|---|---:|---:|
| ~50k | 112 (56%) | 95 (47.5%) |
| ~100k | 66 (33%) | 99 (49.5%) |
| ~150k | 92 (46%) | 96 (48%) |
| ~200k | 39 (19.5%) | 108 (54%) |
| Final 250k | 100 (50%) | 101 (50.5%) |

The lower rate was steadier on this single observed trajectory and preserved damage/heal behavior more closely to the starting policy, but did not materially improve final win rate. Control had the highest individual result, 56% at `ArenaDuel-49955.onnx`; lower-rate best was 54% at `ArenaDuel-199619.onnx`. Preserve both and the 51.5% source. Their observed improvements are uncertain on reused validation data, and no 90% or final-test claim is supported. A lower learning rate is a provisional stability choice, not an established optimum. All 2,000 new evaluation matches completed without errors, timeouts or double knockouts; source/model hashes, scenarios, paired sides and actual configuration equality were verified. Repeat training seeds before treating the rate effect as reliable.

## Replication with training seed 4108

Repeat both arms from the same original `ArenaDuel-249876.pt`, rather than the best model selected from seed 4107. Preserve the 250k budget, 16 arenas, settings and five evaluations per arm. Change the training seed to 4108 for both. Validation seed remains 2027 so evaluation scenario variation does not confound the training-seed comparison. The dashboard now exposes a comparison training-seed field, and the bridge validates nonnegative integer seeds for these two profiles. Prior fixed-seed profiles remain fixed. Both source copies must have the same hash as the first pair. Two training seeds provide a useful replication check, not a robust estimate across all random seeds; checkpoint selection and repeated validation remain limitations.


### Replication results

Both seed-4108 runs completed 250k steps in about 206 seconds. Control `20261202-172002-5e3db767` scored 55.5/59.5/63.5/56/56.5% at ~50/100/150/200/final250k. Lower-rate `20261202-172701-015d1568` scored 42.5/41.5/43/41.5/41.5%. Each checkpoint used 200 matched deterministic Baseline Bot validation matches, seed 2027, no learning. All 2,000 new matches ended with a single winner, without errors, timeouts or double knockouts.

The lower rate had narrower observed checkpoint ranges in both tested seeds (6.5 vs 36.5 points and 1.5 vs 8 points), but did not reliably preserve strength: all lower-rate seed 4108 snapshots regressed from the 51.5% source. Withdraw the provisional preference for .00005 as a strength-preserving default. Neither rate is proven optimal. Control remains the comparison reference, with checkpoint preservation and evaluation required.

The leading observed candidate is control `ArenaDuel-149630.onnx`, 127/200 wins (63.5%), 177.525 mean HP dealt, 22.85 mean HP remaining, 1,343 hits. SHA256: `8f824f4eed41efd6e4409803d163b7755a90ca39a7f743a0051be1d08ce34bdc`. Preserve it alongside the original source and earlier candidates. Its +12-point difference from source has a descriptive paired-scenario bootstrap 95% interval +2.5 to+21.5 points (20,000 resamples, 100 pairs, seed 2027). This is post-selection on reused validation and does not establish held-out success or account for training-seed uncertainty. Two seeds are insufficient to claim general superiority. No 90% claim is supported.

Next focused step: evaluate the 63.5% candidate and source on an unused scenario seed before extending training. Do not mix reward changes into this rate experiment. Reviewed conclusions were saved to both new run records and exported with the master notebook. The full audit verified 5,600 match records, unchanged source hashes and configuration equality apart from rate/seed/frozen path. Detailed metadata, plots and limitations are in the workspace replication artifacts.

The exported master notebook was validated and all 14 code cells executed successfully, with 29 recorded runs and both new reviewed conclusions. Existing chart layout/non-interactive/figure-count warnings remain; there were no execution exceptions. All models and historical records remain preserved.
