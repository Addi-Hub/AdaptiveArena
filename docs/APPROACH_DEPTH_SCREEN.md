# Approach-depth reward screen

2 December 2026. Preserve the existing strongest checkpoint and all negative evidence.

## Diagnosis before choosing the treatment

Frozen `ArenaDuel-149630.onnx`, run `20261202-172002-5e3db767`, still scores 127/200 wins (63.5%) after the combat clock fix. Two corrected-timing evaluations matched on every match field except IDs/timestamps.

Added read-only attack diagnostics: net own retreat and opponent retreat along the direction from the attacker to the opponent at attack start. These fields do not change combat, observations, actions or rewards. Instrumented evaluation `eval-20261202-195452-7dff5967` again scored 127/200.

Of 951 heavy attacks that started within range and later missed, mean own retreat was 0.0929 units and opponent retreat 1.0173 units; only 166 had own retreat above 0.1 units. For 35 light attacks in this category, corresponding means were 0.1018 and 0.3753. These are net projected displacements, including collision/knockback, not intention or causal action attribution. Opponent retreat may be dodge or ordinary motion. The data contradicts treating own windup retreat as the main explanation for this subset.

## Locked hypothesis and comparison

Test whether approach guidance that continues farther inside melee reach helps against evasion. Control target: 100% of max reach. Treatment: 70% (1.225 units for 1.75-unit reach). Both keep +0.01 per new-best unit approached and a +0.05 episode cap. Own movement input toward the opponent is required. Waiting and oscillating cannot farm this reward. Opponent motion can contribute, and the shaping target is a hypothesis, not a proven optimal distance. The added reward available inside reach is small (at most 0.00525 per new-best approach with 1.75 reach), so a null result would not rule out all distance guidance.

Both start from the exact same frozen numbered PyTorch checkpoint (SHA256 b53be23c75c2b2e03df965dfdb3f9d904d6648a96430a3be5a50a1459a8913c7). Seed4111, 16 arenas, 250,000 additional total trainer steps per arm. Same world-v1 observations, turn-rate-v1 controls, combat, starts, rewards, normalized256x2 PPO, LR0.0002 linear, batch1024/buffer20480, gamma0.999, horizon512 and self-play history schedule. Both reset trainer steps/schedules and rebuild history identically. Pure self-play; no demonstrations or scripted training opponents.

Profiles: `quick-ppo-depth-control-v1` and `quick-ppo-depth-treatment-v1`. Dashboard buttons select the numbered parent; parent files are copied and fingerprinted. Save every50k, retain6. Evaluate only preselected final exports, 200 deterministic Baseline Bot matches seed2027, 100 varied paired starts with sides swapped, 16 isolated arenas, traced attacks, 60s cap. Primary metric is wins; also inspect damage, HP, hit rate, range misses per accepted swing and per second, accepted attacks, movement and inactivity. Preserve historical results; do not promote a model solely for earning more shaping reward.

## Verification

Editor and player script compilation passed. Python tests:27 passed. Unity report `check-20261202-195835-6f01f55b`:49/49 cases,54,463 assertions, including closer approach target, unchanged control, input gating, anti-farming and reset, plus mirrored combat clock regression. Runtime checks are scripted verification only, not demonstrations or training.

## Scope and limitations

One short training seed and reused validation scenarios do not establish universal optimality, held-out performance or90% mastery. Paired scenario comparisons do not account for training-seed variation. No automatic overnight run. Results and reviewed conclusion will be recorded after both final evaluations finish.

## Reviewed result

Reviewed 2 December 2026: matched approach-depth screen. Pure PPO self-play, seed4111, 16 arenas, 250k additional total steps per arm from identical frozen ArenaDuel-149630.pt (SHA256 b53be23c75c2b2e03df965dfdb3f9d904d6648a96430a3be5a50a1459a8913c7). Only approach target changed: control100% reach vs treatment70%; same +.01 per new-best unit and .05 episode cap. Both completed without errors: control435 episodes, treatment416, all single winners. Both preselected FINAL exports evaluated in200 deterministic paired Baseline Bot matches seed2027, no learning, no errors/timeouts/doubleKO. Control run20261202-200107-50fe2112, eval-20261202-201154-b5345bd5:84/200 wins42%, damage160.275, HP9.625,1696 hits/5264 attacks32.22%, range-only misses64.38% / .9078 per second. Treatment run20261202-200619-543cf760, eval-20261202-201056-649139d8:111/200 wins55.5%, damage175.725, HP16.225,1502 hits/4412 attacks34.04%, range-only misses63.35% / .7176 per second. Difference +13.5 percentage points; descriptive paired-scenario bootstrap95% interval +3.5 to+23.5 points (20k resamples of100 pairs), not training-seed uncertainty or new held-out evidence. Treatment hits/second .3856 vs control .4543; movement away82.85% vs83.80%, in reach42.51% vs37.45%, held heal commands43.46% vs18.90%. Actual HP healed4200 vs1195 total. Tick shares are correlated held commands, not accepted actions. Outcome change is not proof of spacing as sole cause: healing and attack mix also changed. Neither beats preserved parent127/200(63.5%), damage177.825, HP22.85. Reject promotion/overnight run; preserve parent, both new models and all negative evidence.

Pre-training diagnostic eval-20261202-195452-7dff5967 added read-only net displacement tracing and reproduced127/200. Among951 heavy attacks started in range then missed, mean own retreat .0929 vs opponent retreat1.0173 units along initial attack axis; only166 own retreat>.1. Displacements include physics/knockback, not intention; opponent motion may be dodge or ordinary movement. Thus own windup retreat was not the main measured contributor for this subset. No combat or model interface behavior changed by tracing. New target choice was a limited hypothesis; extra reward inside reach is at most .00525 with1.75 reach, so this single screen does not rule out all distance guidance.

Verification:49/49 Unity interface cases,54463 assertions (check-20261202-195835-6f01f55b);27 Python tests; editor/player compilation passed. Parent hashes, matching trainer configurations/scenarios/code fingerprints, swapped starts, attack outcome/damage totals and reward ledgers reconciled. One training seed and reused validation scenarios limit generality;90% target remains unmet, no optimality/mastery/human-adaptation claim. No further training started. Full plan/results/limitations: docs/APPROACH_DEPTH_SCREEN.md, approach-depth-plan.json, approach-depth-results.json, windup-movement-diagnosis.json.
