# Frozen-model decision-rate comparison

2 December 2026. Run `20261202-142400-33e378d6`, unchanged checkpoint SHA256 `56ed905bbc3c44f4b5bffdc42109aed665c3ea31295653228bc94cabab2a8c75`. This is an evaluation-only test of an already trained 50Hz policy, not a fresh 10Hz training comparison.

## Protocol

Fresh 200-match sampled control: `eval-20261202-145958-081ac59f`, DecisionPeriod 1 at fixed .02s (50 decisions/s). Treatment: `eval-20261202-150046-372499de`, DecisionPeriod 5 (10 decisions/s). The latest policy command is repeated between decisions, including movement, absolute aim and combat action, using the existing DecisionRequester semantics. No action masks, auto-aim, forced attack completion or reward changes were introduced. Player controls and combat rules retain rotation during swings and dodge cancellation. Normal training/default evaluation remain period 1.

Both used the same frozen model, scenario seed 2027, inference seed 12345, 100 paired scenarios with both sides, 16 arenas, 60s cap and sampled actions with attack tracing. Scene, combat, baseline and adapter code hashes matched between reports. Each completed 200 unique matches; frozen file hashes were verified unchanged. Every traced policy attack had exactly one start and one resolution/cancellation.

## Results

| Metric | 50 decisions/s | 10 decisions/s |
|---|---:|---:|
| Wins | 0/200 | 0/200 |
| Mean damage dealt | 16.875 | 9.825 |
| Hits | 146 | 86 |
| Attack starts | 3,655 | 3,018 |
| Canceled by own dodge | 691 (18.9%) | 425 (14.1%) |
| Wrong aim at strike, including range misses | 2,200 (60.2% of starts) | 1,975 (65.4%) |
| Median facing change from start to strike | 89.3 degrees | 91.7 degrees |
| Median target-angle error at strike | 88.2 degrees | 86.9 degrees |
| Mean duration | 13.52s | 13.17s |

All matches ended in losses; no timeout or double knockout. Mean model damage on left/right starts was 17.7/16.05 at 50Hz versus 9.45/10.2 at 10Hz. Healing increased in the treatment (3,805 total HP restored versus 245); holding commands changes all action timing, not only aiming. Damage received may therefore exceed 100 per match.

## Interpretation and limits

Holding commands longer reduced self-cancellation but did not make the existing model aim effectively or beat baseline. Damage and hits fell in this single matched-seed diagnostic. Endpoint facing changes remained large: a 100ms hold still allows direction changes during 150ms light and 450ms heavy windups. The trace measures endpoints, not total angular motion.

Do not adopt 10Hz as a proven improvement or start an overnight run based on this test. Conversely, this does not establish that training a new policy at 10Hz would fail: the frozen model learned under 50Hz dynamics, and the timing change affects movement, dodging, healing, observation frequency and action opportunities. A future training comparison must match physical simulation experience and explicitly handle decision-dependent gamma, rollout, update and opponent schedules. No new training run or training preset was added here.

The next investigation should address how the policy represents and selects aim, rather than assuming decision repetition alone solves it. Existing reward values and gameplay mechanics remain intact. One inference seed and parallel stochastic sampling limit generalization; this is a screening result, not a universal optimum claim.

## Implementation checks

Editor and player C# compilation passed. Foundation tests verify legacy/default benchmark classification and prevent the slower-cadence diagnostic from counting toward the original baseline target. The two actual Unity evaluations completed without reported errors. A dashboard button repeats the 10Hz traced diagnostic. Protocol exports include decisionPeriod and distinguish its diagnostic purpose; raw traces remain alongside each evaluation. Previous models and reports are preserved.
