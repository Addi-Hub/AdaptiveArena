# Frozen-policy reflected-control comparison

## Question and fixed protocol

The saved five-million-step model won 93.2% from the left versus 78.2% from the right in the 1,000-match confirmation. Offline reflected-state probes established learned directional asymmetry, while the existing interface checks reproduced no mapping defect. Test whether reusing its stronger input orientation helps actual right-start fights.

Preselect the same final model (`20261202-223014-e29d74fa`, SHA256 `d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b`). Run a contemporary untransformed control first, then `reflect-right-start-v1`, each on 200 deterministic matches with seed 1210313, 100 paired arrangements, 16 arenas, attack traces, decision every fixed tick and the existing 60-second cap. Include every match. These previously inspected starts are diagnostic scenarios, not a fresh final test. No learning or reward changes.

Primary comparison: right-side wins on the same 100 arrangements. Inspect unchanged left-side outcomes/ledgers, damage, HP, first accepted attack latency and miss types. Use paired scenario resampling for the right-side win difference; report uncertainty and any unexpected left-side changes.

## Transform and compatibility

Choose reflection once from the policy's starting side and hold it for the entire match, even if fighters later cross. For right starts, negate normalized arena-relative x positions, relative x, world velocity/facing x and signed facing cross products. Swap west/east wall distances. Preserve y values, distance, dot products, health, charges, flags and all four visible attack type/progress cues. Map movement x and signed turn back with reversed sign; leave discrete combat commands unchanged. This supplies no new information or automatic aiming/attacking.

The default is `none`; historical protocols keep this default. Training never enables the wrapper. The diagnostic rejects incompatible observation/control modes. Each match records whether it was reflected, and the evaluation records `policyTransform` and `purpose=reflection-diagnostic`. Such records are excluded from the ordinary benchmark target even if their observed score reaches 90%. The original model and its historical results stay intact.

## Verification

Editor and player C# compilation passed. Actual Unity checks passed 52 cases and 58,798 assertions (`check-20261203-001739-4b98139c`), including all original cases and a new fixture across both fighter roles and eight directions. It exercises all 39 reflected inputs, nonzero velocity/signed orientation, light/heavy windup cues, exact input restoration when disabled, signed rotation, world movement and dodge cancellation/direction. The prior 51-case checks and failures are retained.

## Results

| Measure | Unchanged control | Reflected right starts |
|---|---:|---:|
| Total wins / 200 | 173 (86.5%) | 186 (93.0%) |
| Left wins / 100 | 95 | 95 |
| Right wins / 100 | 78 | 91 |
| Right mean remaining HP | 48.25 | 61.75 |
| Right hit percentage | 23.80% | 26.99% |
| Right first accepted attack | 1.126 s | 0.000 s |
| Timeouts | 2 | 0 |

Reflected-control experiment, reviewed 3 December 2026.

The predeclared frozen-model comparison completed both 200-match conditions on seed 1210313 (100 identical side-swapped arrangements, 16 arenas, deterministic inference, full traces, no learning). The contemporary unchanged control won 173/200 (86.5%); the reflected-right-start condition won 186/200 (93.0%). Right starts improved from 78/100 to 91/100; left starts stayed at 95/100. Every left-side outcome, HP value and combat-event ledger matched exactly between conditions. The unchanged control also reproduced all 200 earlier confirmation matches' outcomes, HP, combat totals, durations and starting coordinates exactly.

The right-side improvement is +13 percentage points, with paired bootstrap 95% interval +3 to +23 points (100 matched right-start cases, 20,000 resamples). There were 20 gained wins and seven lost wins, so the wrapper does not improve every scenario. The control had 25 baseline wins and two timeouts; the transformed condition had 14 baseline wins and no timeouts. Neither had double knockouts. Whole-test mean damage rose from 177.05 to 184.775 and remaining HP from 55.125 to 61.875. On the changed right side, hit percentage rose from 23.80% to 26.99%, remaining HP from 48.25 to 61.75, and mean first accepted attack time fell from 1.126 seconds to zero. A zero timestamp means the attack was accepted on the recorded opening tick, not that attack windup was removed.

The selected model weights are unchanged: SHA256 d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b. Each condition freezes an identical copy. Combat, opponent, rewards, scene and timing are unchanged. Only the diagnostic condition reflects right-start observations in x, swaps horizontal wall distances and reverses the returned world movement x and signed turn. Other input scalars and discrete actions are preserved. Reflection is fixed once from the starting side for the whole match. This provides no extra information, automatic aim or scripted combat decisions. The new interface suite passed 52/52 cases and 58,798 assertions, including all 39 reflected inputs, control handedness, dodge mapping and exact disabled-wrapper compatibility.

Control evaluation: eval-20261203-001954-9acc2920. Reflected evaluation: eval-20261203-002255-55628975. The latter records policyTransform=reflect-right-start-v1 and purpose=reflection-diagnostic; each match records whether it was reflected. Its observedTargetMet flag stays false because this is a distinct diagnostic policy condition. Historical records load with policyTransform=none and reflectedWorldX=false. Original raw records and notes remain unchanged.

Conclusion: the controlled intervention supports the learned directional weakness as a contributor to combat performance. Reusing the stronger orientation improved actual right-start fights in this test, without retraining or changing rewards. Keep it as a promising separately labelled candidate, not an already validated replacement. These consumed scenarios were used to diagnose and design the intervention, so 93% here is not fresh held-out mastery evidence. The original model's 1,000-match confirmation remains 85.7%; do not relabel or pool it with transformed-policy results. The next step is a predeclared fresh-start evaluation of this exact wrapper before promoting it or connecting it to human play. No further evaluation, promotion, player-control change or learning was automatically started.


## Delivery checks

The full reviewed conclusion was appended in the dashboard and verified exactly. The updated master notebook validated and all 16 analysis cells executed successfully. It retains 41 runs, all original confirmation data and notes, both new 200-match conditions, per-match transform flags and the 52-case runtime report. Historical schema projections explicitly default the new transform fields to none/false; original raw files are preserved. All six installed files match the reviewed workspace sources and SHA256 manifest. Git whitespace checking passed with existing line-ending notices only. No commit, push, retraining or default-policy promotion was performed.
