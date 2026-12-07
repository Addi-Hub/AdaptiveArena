# Fresh-start validation of the fixed reflected policy

## Predeclared test

The 200-match controlled diagnostic improved right-start wins from 78/100 to 91/100, with left-start results unchanged at 95/100. Those inspected scenarios guided the intervention and cannot establish generalization. Freeze the resulting policy condition before collecting a new test set.

Use the unchanged final model from `20261202-223014-e29d74fa`, SHA256 `d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b`, with the exact existing `reflect-right-start-v1` wrapper. No code, reward, weights or training changes. The six installed source hashes were checked against the diagnostic manifest before testing.

Reserve seeds 2210423, 2310439, 2410451, 2510467 and 2610481 before running any batch. Each produces 100 varied close/normal arrangements with sides swapped, for 1,000 matches and 500 arrangement pairs total. Include all batches regardless of interim results. Evaluate deterministically in 16 isolated arenas, decision every fixed tick, 60-second cap, attack/dodge traces and learning disabled. Count timeouts as non-wins and show any double knockouts separately.

Primary result: clean wins divided by 1,000. Bootstrap 500 arrangement pairs (20,000 resamples) for a 95% interval, preserving side-swapped dependence. Report batches, both sides, close/normal starts, damage, HP, healing, accepted dodges, blocks and attack outcomes. Audit all 500 arrangements and scenario seeds against the 98 prior evaluation records and against each other. Do not mix earlier diagnostic matches into this estimate.

The application still records `purpose=reflection-diagnostic` and excludes the wrapper from the original untransformed benchmark flag. This document and the saved review distinguish the predeclared fresh test from the earlier tuning diagnostic. Results apply to this exact combined model/wrapper, opponent and start distribution, not human adaptation or universally optimal training. No automatic promotion is part of this test.

## Results

All five batches completed. **914/1,000 clean wins (91.4%)**, 83 baseline wins, 3 timeouts and no double knockouts. Pair bootstrap 95% interval: **89.7-93.1%**. This clears the observed aggregate target, while the interval still crosses 90%.

| Seed | Clean wins | Win rate | Timeouts |
|---|---:|---:|---:|
| 2210423 | 183/200 | 91.5% | 0 |
| 2310439 | 182/200 | 91.0% | 1 |
| 2410451 | 183/200 | 91.5% | 1 |
| 2510467 | 186/200 | 93.0% | 1 |
| 2610481 | 180/200 | 90.0% | 0 |

Left: **458/500 (91.6%)**; right: **456/500 (91.2%)**. Exploratory paired side-gap interval: -3.2 to +3.8 points. Close starts: **473/500 (94.6%)**; normal starts: **441/500 (88.2%)**. Normal starts remain below the observed target.

Mean damage dealt/taken: 187.855/62.780 HP; healed: 25.145 HP; remaining own/enemy HP: 62.365/3.645; duration: 27.029 seconds. Damage above 100 is possible through healing. There were 10,518 accepted dodges, 4,828 invulnerability blocks and 5,610 reactive dodges. Hits: 10,944/40,139 accepted swings (27.27%). Range-only misses remain the largest category (59.35%); aim-only 4.59%, aim plus range 3.03%, enemy dodge 2.75%, own dodge cancellation 2.94%, knockout interruption 0.08%.

All 500 arrangements/scenario seeds are disjoint from the 98 previous evaluations and each other. Every evaluation completed without error and retained the frozen model hash, protocol, combat, baseline, adapter, scene and timing. All match HP/damage/healing balances and terminal attack traces reconcile. Reflection is enabled exactly for right starts and fixed throughout each match. Source hashes are unchanged.

The original untransformed model remains separately recorded at 857/1,000 (85.7%). Earlier tests are not pooled with this estimate. This test supports this exact combined model/wrapper on this opponent/start distribution, with no claim about training-seed robustness, human adaptation, optimal rewards or universally best algorithms. No automatic promotion, new training or gameplay change was made.

The detailed review is appended to the run's earlier conclusions, preserving their exact text. Raw batch protocols, summaries and match records are retained in `outputs/reflected-fresh-1000-records`; the audit and aggregate are in `outputs/reflected-fresh-1000-results.json`.

## Delivery verification

Saved the appended review through the Unity dashboard and checked the persisted conclusion character for character after newline normalization. All other run settings are unchanged. Exported `AdaptiveArena-master.ipynb` through the dashboard and copied the 116,508,246-byte notebook to the workspace outputs folder. Notebook schema validation and all 16 analysis cells executed successfully. The export retains 41 runs, all 14 evaluations on the 5M run, the exact new review, the original 1,000-match confirmation, both controlled transform comparisons, all 1,000 fresh transformed-policy matches, earlier 400 tests, parent notes and historical passed/failed interface reports. The unchanged reflection interface report has 52 passing cases. Existing noninteractive plotting/layout warnings did not prevent execution. Six installed source hashes remain identical to the frozen manifest. No source changes, commits, pushes or default-policy promotion were made for this validation.
