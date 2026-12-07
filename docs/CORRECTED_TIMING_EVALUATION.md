# Frozen checkpoint evaluation after combat clock correction

2 December 2026. No training or reward changes.

Checkpoint: run `20261202-172002-5e3db767`, `ArenaDuel-149630.onnx`. SHA256 `8f824f4eed41efd6e4409803d163b7755a90ca39a7f743a0051be1d08ce34bdc`.

Protocol: deterministic CPU inference, world-v1 observations, turn-rate-v1 aiming, 50 Hz decisions, seed 2027, 100 varied paired scenarios / 200 matches, swapped sides, 16 isolated arenas, 60-second cap. Combat and baseline code fingerprints are in each protocol.

| Measure | Result in each repeat |
|---|---:|
| Wins / losses | 127 / 73 |
| Win rate | 63.5% |
| Timeouts / double knockouts | 0 / 0 |
| Mean damage dealt / taken | 177.825 / 89.65 |
| Mean policy / baseline HP remaining | 22.85 / 17.425 |
| Mean duration | 17.286 seconds |
| Accepted attacks / hits | 3630 / 1345 |
| Hit rate | 37.05% |
| Range-only misses | 2178 (60.0% of accepted attacks) |

Evaluations `eval-20261202-194608-9b9506c7` and `eval-20261202-194734-85216465` completed without errors. All 200 match records matched exactly across repeats excluding evaluation IDs and UTC timestamps, including action statistics and starting positions. This supports reproducibility of these tested runs; it is not proof of universal determinism. The repeats reuse the same 200 matches, not 400 independent test scenarios.

The policy faced within 30 degrees on 96.98% of physics ticks, commanded movement away on 85.05%, and stayed near a wall on 81.70%. Tick shares are correlated state diagnostics, not independent decisions. Attack event accounting reconciles all accepted swings: 1345 hits, 2178 range-only misses, 20 wrong-aim misses, 32 enemy-dodge blocks and 55 knockout cancellations; damage sum reconciles with match totals.

The timing correction did not resolve learned retreat and range timing. Retain the checkpoint; 90% target remains unmet. The reused validation seed and previously selected checkpoint do not provide new held-out or training-seed evidence. Historical scores describe older timing code and remain preserved. Next isolate attack-distance timing in a short matched pure-self-play study before another long run. No further training was started.

Full reviewed conclusion and both evaluation records are included in the exported master notebook.
