# Attack-distance and timing screen

## Reason for this experiment

Frozen diagnosis found the strongest saved candidate facing within 30 degrees on 97% of ticks, retreating on 84.5%, and missing 59.9% of accepted swings on range alone. The fresh relative model has a different aiming problem and is not the source of this continuation.

## Fixed protocol

Continue the exact numbered ArenaDuel-149630.pt from run 20261202-172002-5e3db767. Both arms freeze and hash the same source; preserve the parent. Run 250k additional steps each, seed 4110, 16 arenas. Use world-v1, turn-rate aim, varied-angle starts, the same observations, controls, movement speed and combat mechanics. Both reset trainer steps/schedules and rebuild the historical self-play pool identically. Pure self-play, without demonstrations or scripted training opponents.

Control keeps the existing reward design. Treatment adds -0.01 only when a completed swing is aimed inside its cone but out of range at resolution. Hits, wrong-aim misses, enemy invulnerability, own-dodge cancellations and knockout cancellations are excluded. There is no positive reward for staying close or repeatedly attacking. Twenty such misses cost 0.2 versus terminal win/loss +/-1. This magnitude is a testable hypothesis, not an optimal value. It may suppress attacking; monitor that explicitly. Existing completed-miss statistics still count all geometry misses; the miss reward ledger contains only qualifying penalties.

All other settings match: normalized256x2 MLP, batch1024/buffer20480, LR0.0002 linear, gamma0.999, horizon512, three epochs, 30-second rounds; win+1/loss-1/timeout-0.1, actual HP dealt+0.003, taken/healed0, successful dodge+0.02, near-facing0.001/sec cap0.03, approach0.01/new-best unit outside reach cap0.05. Historical snapshots50k, swap25k, team200k, pool10, latest0.5. Save every50k, retain6.

Evaluate the preselected final exports only: 200 matched deterministic Baseline Bot matches each, seed2027, both sides, 16 isolated arenas, decision period1, traced attacks, no learning. Retain intermediate checkpoints without substituting a better-looking one after evaluation. Primary outcome is wins; inspect range-only misses per simulated second, hit fraction, accepted attacks per second, retreat/idle shares, damage and remaining HP. A higher hit fraction with fewer attacks and no win improvement is not enough. Parent scores are descriptive reference values, not the matched unchanged continuation.

## Limits and verification

A one-seed 250k-step comparison on reused validation scenarios is a short screen. It does not prove a universal best reward, guarantee improvement, or meet the90% target. Any promising result needs repeated training seeds and fresh evaluation scenarios before a longer run. Preserve failed attempts and original models.

Python tests require identical trainer configurations and reject changed rewards, frame, seed, parent or checkpoint contract. Unity runtime checks exercise actual completed swings, exclusions, reward delivery, ledger resets and the zero-penalty control. Editor and player scripts must compile before training. Save model fingerprints and source provenance, audit episode reward sums, and publish negative results as clearly as positive ones.

## Verification exception retained

Both fresh full interface runs (check-20261202-190950-a65af4fe and check-20261202-191145-c0cbd01a) passed47/48 cases,24980 assertions reached. The new range-only reward case passed in both. The existing300-tick mirrored baseline fixture failed on other-position mismatch0.1000397 at tick215; prior47-case reports had passed before this new fixture was inserted. Combat and action code were not changed by this experiment. Test-order/clock-phase sensitivity is a hypothesis, not a confirmed cause. The discrepancy was reproduced, retained, and not hidden by relaxing tolerances or reordering tests. It limits claims about exact mirrored reproducibility. The matched short screen uses the same combat code and paired sides in both arms; treat its outcome as preliminary and require replication before promotion. Python26 tests and editor/player compilation passed.

The enemy-dodge exemption refers to a strike recorded as invulnerable while otherwise inside its cone and reach. A dodge that moves the opponent outside reach can still yield a qualifying range miss; the penalty classifies resolution geometry, not opponent intent.

## Completed results

| Final model | Baseline wins | Damage/match | Hit fraction | Accepted swings/sec | Range-only misses/sec | Retreat command ticks | Heal command ticks |
|---|---:|---:|---:|---:|---:|---:|---:|
| Unchanged continuation |36/200 (18%)|88.35 HP|33.51%|0.859|0.534|70.48%|75.44%|
| Range-miss penalty |95/200 (47.5%)|168.53 HP|35.30%|1.172|0.707|81.50%|14.94%|

Both completed250k steps: control204.34 seconds/378 episodes; penalty206.61 seconds/425 episodes; no training timeouts. All400 final-model evaluation matches completed without timeouts or double knockouts. Primary evaluation IDs: control eval-20261202-192838-9fc06058; penalty eval-20261202-192403-a4a6dee6.

The observed difference is+29.5 percentage points. The descriptive95% paired-scenario bootstrap interval is[21.0,37.5] points (20000 resamples of100 scenario pairs). This interval conditions on these two trained policies, not independent training-seed replication or an unseen final test.

The penalty model attacked more and beat the degraded unchanged continuation. Its range-only miss percentage fell slightly62.19% to60.35%, but range misses per second and retreating both increased. The control selected heal on75.44% of command ticks, versus14.94% for the penalty model; this does not mean it spent that share of time healing. Requests can be unavailable. These observations do not support claiming the distance/timing problem was solved. The preserved parent remains the reference:59% in its latest traced seed2027 evaluation, earlier63.5% on seed2027 and64.5% on seed2028. Neither continuation establishes a new strongest model. No overnight extension or default reward promotion was made.

The first control evaluation (eval-20261202-192544-58c27b78) failed after8 matches due to an IMGUI layout refresh error. It remains saved and is excluded from the primary comparison. Dashboard polling now updates collections only during Layout events and holds busy-branch selection stable through Repaint; editor/player compilation and a full200-match control rerun verified the repair. This dashboard-only repair occurred after training; no combat, action or observation change was introduced. The original training source fingerprints and post-training UI fingerprint are separately recorded in the plan.

The results audit verifies equal frozen PT source, identical trainer configs except initialization-copy path, settings differences limited to IDs/timestamps/profile/miss coefficient, episode reward conservation, 400 paired match identities, final ONNX and relevant code hashes, and every accepted swing's terminal trace/hit/damage accounting. Both failed mirror-check reports remain visible in the master notebook. The next priority is understanding simulator/mirror reproducibility and then replicating promising reward evidence, rather than automatically adding training time.
