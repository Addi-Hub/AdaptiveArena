# Frozen five-million-step model: 1,000-match confirmation

## Question and protocol

Does the saved five-million-step model reliably achieve the 90% baseline target across more starting arrangements? Earlier scores were 169/200 (84.5%) on reused validation starts and 180/200 (90%) on a reserved fresh set. Those results remain historical evidence and are excluded from this confirmation estimate.

Before testing, reserve five unused seeds: 1210313, 1310329, 1410347, 1510361 and 1610379. Run 200 matches per seed, comprising 100 close/normal arrangements with sides swapped. Include all five batches regardless of interim scores. This uses the existing 200-match evaluator without changing gameplay or evaluation code.

Run `20261202-223014-e29d74fa`; fixed final ONNX SHA256 `d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b`. Deterministic inference, 39 visible inputs, 16 isolated arenas, decision every fixed tick, 60-second match cap, unchanged Baseline Bot. Learning stays disabled. Timeouts count as non-wins; report double knockouts separately if any occur. Preserve models, prior notes, failures and evaluation records.

The primary outcome is clean wins divided by 1,000. Bootstrap 500 scenario pairs, keeping the side-swapped matches together, for a 95% interval with 20,000 resamples. Report each batch, both sides, close/normal starts, damage, HP, healing, accepted dodges, invulnerability blocks and attack outcomes. These intervals describe variation among starting scenarios, not variability across training seeds. The test addresses the same opponent and start distribution, not human adaptation or new opponents.

## Results

| Seed | Wins / 200 | Timeouts |
|---|---:|---:|
| 1210313 | 173 (86.5%) | 2 |
| 1310329 | 168 (84.0%) | 4 |
| 1410347 | 169 (84.5%) | 5 |
| 1510361 | 174 (87.0%) | 0 |
| 1610379 | 173 (86.5%) | 2 |

1,000-match confirmation, reviewed 3 December 2026.

The frozen final 5M model won 857/1,000 new matches (85.7%): 130 baseline wins, 13 timeouts and no double knockouts. The 95% scenario-pair bootstrap interval is 83.4-88.0% (500 paired arrangements, 20,000 resamples). This larger test does not confirm the 90% target. The earlier 180/200 fresh-start result remains valid evidence from a smaller sample, not the combined estimate. Neither earlier 200-match set is included in this primary 1,000-match result.

All five seeds were reserved before testing and every batch counted: 1210313 = 173/200 (86.5%); 1310329 = 168/200 (84.0%); 1410347 = 169/200 (84.5%); 1510361 = 174/200 (87.0%); 1610379 = 173/200 (86.5%). Each batch used 100 arrangements with sides swapped, 16 arenas, deterministic inference, 39 visible inputs and a 60-second cap. Learning stayed OFF. All 500 arrangements and scenario seeds were distinct from each other and from the 91 prior evaluation records. The copied evaluation models and original final export share SHA256 d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b. Combat, baseline, observation/action adapter, scene and timing hashes/settings matched the previous test. No gameplay, reward or training settings changed.

Mean damage dealt was 178.38, damage taken 72.34, remaining HP 55.88, opponent HP 7.82 and duration 28.554 seconds. The policy healed 28.22 HP per match, accepted 10,935 dodges and blocked 5,578 incoming attacks across the 1,000 matches. Damage, healing and end-HP ledgers reconcile for both fighters in every match. Opponent healing explains why damage can exceed 100. There were 10,701 hits in 41,807 accepted swings (25.60%). Range-only misses accounted for 57.56%, aim-only misses 7.65%, combined aim/range misses 3.20%, enemy invulnerability 3.27%, own-dodge cancellations 2.66% and knockout/round-end cancellations 0.06%. Every accepted swing has a terminal trace; hit and damage totals reconcile.

The important diagnostic is side sensitivity. Left starts won 466/500 (93.2%), right starts 391/500 (78.2%): a 15-point difference. An exploratory paired bootstrap interval for that gap is about 11.4-18.8 points. Mean remaining HP was 62.69 left versus 49.07 right; hit percentages were 27.44% versus 23.94%. Close starts won 427/500 (85.4%) and normal starts 430/500 (86.0%). Starting distance alone therefore does not describe the main observed performance difference. This is diagnostic evidence, not proof of an engine bug or of the cause of the losses.

Keep the 5M model as the leading saved candidate and preserve the original 2M and legacy references. The next focused research step is to inspect matched left/right failures and mirrored observations/actions with learning disabled, then decide whether the difference comes from the learned policy or an interface inconsistency. Attack spacing is still inefficient. Do not change several rewards or launch more training before that comparison; this test alone cannot identify the best fix. No additional training or automatic reruns were performed.

Limits: one frozen policy from one continued training seed, the same Baseline Bot and the same start distribution. Side and distance breakdowns are exploratory diagnostics. Bootstrap resampling keeps the two matches in each arrangement together; it measures scenario variation, not training randomness or performance against other opponents or humans. Command-tick shares are not accepted action counts and reactive dodge labels describe timing coincidence, not intent. The five reserved sets are now inspected evidence, so future final tests require new seeds. All historical results and the prior conclusion are retained above.

## Evaluation records

- `eval-20261202-234432-60d33dc5`: seed 1210313
- `eval-20261202-234712-e5d7b6aa`: seed 1310329
- `eval-20261202-235001-677e0506`: seed 1410347
- `eval-20261202-235221-6532daae`: seed 1510361
- `eval-20261202-235459-351044a6`: seed 1610379


## Delivery verification

The dashboard conclusion exactly matches the reviewed combined note and retains the prior conclusion. All 16 master-notebook analysis cells executed successfully; all 41 runs, the 1,000 new matches, earlier 400 final-model tests, parent notes and historical passed/failed interface checks are retained. The final model hash and all training settings are unchanged. No game code was changed, no further training ran and no commit or push was performed. Raw attack traces remain in their original evaluation folders; the workspace audit records contain protocols, summaries, matches and aggregated trace diagnostics.
