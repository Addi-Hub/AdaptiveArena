# Frozen 5M model: left/right investigation

## Outcome

The model responds asymmetrically to equivalent orientations. Runtime checks found no reproduced control or combat mapping defect in the tested paths. Preserve the existing model, rewards and input contract; the next intervention requires a separately labelled controlled diagnostic.

| Measure | Starts left | Starts right |
|---|---:|---:|
| Wins / 500 | 466 (93.2%) | 391 (78.2%) |
| Mean first accepted attack | 0.017 s | 1.115 s |
| Initial offline light requests | 500 / 500 | 10 / 500 |
| Initial offline heal requests at full HP | 0 / 500 | 489 / 500 |
| Overall hit percentage | 27.44% | 23.94% |
| Mean HP remaining | 62.69 | 49.07 |
| Hit percentage in 90 left-only-win pairs | 27.64% | 14.45% |
| Away command ticks in those pairs | 36.34% | 59.20% |
| Aim-only misses in those pairs | 136 | 1,331 |

Side-swapped evaluation pairs and horizontal-reflection probes are distinct controls: swapped starts exchange both fighter positions, while offline probes reflect all x coordinates and associated vector/angle/wall inputs. The frozen policy SHA256 is `d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b`.

## Reviewed reasoning and limitations

Frozen 5M side-gap investigation, reviewed 3 December 2026.

The 1,000-match confirmation has 376 arrangements won from both sides, 90 won only from the left, 15 won only from the right and 19 with neither side winning. This localizes the imbalance within the same 500 side-swapped arrangements, rather than comparing unrelated start samples.

The frozen model has a strong directional difference before combat. Exact deterministic ONNX dependency-graph probes on reconstructed 39-input starting states request light attack on all 500 left starts; on right starts they request heal in 489/500, light in 10 and heavy in one. Healing at full HP is rejected by the existing game rule: these requests are not accepted heals. Actual Unity traces show mean first accepted attack time of 0.017 seconds left versus 1.115 seconds right. This supports an opening-policy weakness but does not prove that the opening alone causes the final losses.

Controlled horizontal-reflection probes preserve all scalar state and visible attack cues, negate x-vector components and signed cross products, and swap west/east wall distances. They independently match reconstructed reflected observations and reverse correctly when applied twice. Expected actions reflect movement x and reverse turn sign; combat actions stay unchanged. One-step rotation algebra agrees with this rule. The network chooses a different combat action for 981/1,000 reflected neutral states; applied movement-component error averages 0.159 and turn error 0.419 on the normalized action scale. Injured and incoming-attack sensitivity probes are also saved. These are offline CPU probes using the exact trained graph and normalization, not Unity model rollouts, newly collected win-rate evidence or modified weights. Synthetic variants are sensitivity tests, not necessarily states visited during play.

In the 90 left-win/right-non-win pairs, right-side hit rate is 14.45% versus 27.64% left. Right-side away commands occupy 59.20% of ticks and near-wall occupancy 68.57%, versus 36.34% and 49.07% left. Aim-only misses total 1,331 right versus 136 left. Facing-threshold occupancy is similar (73.31% right, 74.24% left), so a general facing bonus would not directly address this difference. Across all matches, the right side requests fewer heavy attacks and more heals. Range misses are frequent on both sides; many swings start within reach but resolve after the opponent retreats. These associations do not isolate one causal fix.

The unchanged actual Unity interface suite passed 51/51 cases and 55,596 assertions: check-20261203-000253-c02e0c7f. It includes turning controls, signed observations, visible attack cues and mirrored baseline movement, strikes, dodge, heal and health/state checks at two clock phases. All 2,400 runtime mirror frames are preserved. The runtime baseline mirror fixture checks the 35-input prefix; the four added cues are separately tested scalar type/progress inputs and remain unchanged under reflection. This is coverage of the tested paths, not an exhaustive proof that every engine path is symmetric. Combat, baseline, adapter and scene hashes match the frozen evaluation. No side-specific production branch was found in the reviewed controls or combat paths.

Recorded training starts were balanced: 500k cue run 195/193, 2M continuation 861/866 and 5M continuation 1,516/1,528 team-0 left/right starts. This rules out a large side-count imbalance in completed recorded episodes, not imbalance in PPO updates or unrecorded partial episodes. The world-coordinate MLP is not constrained to act symmetrically, so equal numbers of starts do not guarantee equivalent tactics.

Conclusion: the evidence establishes learned directional asymmetry and supports it as a contributor to the right-side weakness; no mapping defect was reproduced that justifies a gameplay patch. Preserve this 85.7% model and its original input meanings. Do not silently canonicalize inputs for the existing checkpoint or add blanket aim/heal rewards. The next controlled diagnostic would apply a versioned reflected observation/action wrapper to the frozen model and compare the same scenarios, to test whether using its stronger orientation improves combat. That would be a separate policy/evaluation condition, not an improvement already demonstrated here. No wrapper, retraining, reward change, demonstration or new win-rate evaluation was applied in this investigation. All earlier evidence and notes remain intact.

## Reproduction artifacts

Workspace outputs contain `review_5m_side_gap.py`, `side-gap-5m-results.json`, `side-gap-5m-discordant-pairs.json`, the exact runtime check report and its 2,400-row mirror trace. The offline probe uses ONNX 1.15.0 / NumPy 1.23.5 in the existing adaptive-arena environment; deterministic dependencies are extracted in memory to exclude unused stochastic nodes, preserving trained normalization and parameters. Raw combat traces remain in the original five confirmation evaluation folders. Repeated inference gave identical outputs.

## Delivery verification

The reviewed conclusion was appended to the dashboard with all prior notes preserved exactly. The re-exported master notebook validated and all 16 analysis cells executed successfully. It retains all 41 runs, the original 1,000-match confirmation and earlier 400 final-model tests, parent notes, prior failures and the new 51-case runtime report. Source and model hashes are unchanged. No production code, rewards or training settings changed; no new model training or win-rate evaluation ran.
