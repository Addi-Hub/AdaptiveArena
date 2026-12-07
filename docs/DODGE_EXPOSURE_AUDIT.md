# Dodge exposure and cooldown response audit

2 December 2026. Preserve the strongest parent and prior evidence.

## Method

Read-only accepted-event and physics-tick counters were added to self-play and frozen evaluation. No policy, observation, reward or combat behavior was changed. Accepted attacks are classified by opponent dodge readiness. A reactive dodge is an accepted dodge made while an enemy strike is geometrically in range/in cone and within0.12 seconds of resolving. This is a measurement definition, not an intent/success label. Tick counters are correlated and sampled after actions; they are not independent opportunity denominators.

One100k-step continuation from the strongest numbered parent,16 arenas,seed4112,unchanged rewards and historical-opponent schedule, measured completed episodes. It is an exposure diagnostic, not a treatment comparison or a strength claim for its new checkpoint. The frozen parent was separately evaluated for200 paired baseline matches. Synthetic paired ONNX probes tested sensitivity to readiness and winding flags.

## Results

| Context | Accepted dodges | During imminent threat | Invulnerability blocks |
|---|---:|---:|---:|
| Self-play team0 |1224|65|107|
| Self-play team1 |1249|93|138|
| Frozen parent vs baseline |9|1|0|
| Baseline vs frozen parent |1501|1501|32|

There were154 completed self-play episodes;2473 accepted dodges total,158(6.39%) during threat. Both sides dodged backward on about42% of dodging ticks. In the baseline test all baseline dodging ticks had backward velocity. Self-play is stochastic; the frozen benchmark is deterministic and visits different states. These are descriptive context differences, not causal estimates of skill. Dodge movement can cause a miss without producing an invulnerability-block event.

The parent scored127/200 wins(63.5%),73 losses,no timeouts/double knockouts. Every pre-existing match field matched the earlier corrected-timing diagnostic excluding IDs/UTC. Accepted attacks against a ready opponent were12 light/1875 heavy; against cooldown395 light/1348 heavy. Light share0.64% vs22.66% shows readiness-sensitive attack selection. Heavy attacks can be bait; these counts do not prove the tactical sequence or isolate readiness causally.

The1728 paired synthetic readiness probes changed only enemy readiness and changed argmax824 times. Within-reach probes showed heavy selection560/864 ready vs88/864 cooling. Eight parent/descendant checkpoints were also probed with only enemy winding toggled; most had no argmax dodge in that limited grid, while one descendant had52/864. These are offline sensitivity checks, not rollouts or an exhaustive archive search.

## Interpretation and decision

The proposed explanation of absent/scarce dodges is unsupported. Self-play provides many dodges, but a different defensive pattern from the precisely reactive baseline. A larger snapshot pool alone is not justified as a fix. No pool trial, reward treatment or overnight run was launched.

Code inspection identifies a plausible information limitation: the baseline reads exact private windup remaining and attack geometry through IsAboutToHit, while the35 policy observations supply winding flags without attack type/progress. The current policy has no recurrent memory. The sword animation shows progress visually, so a future version could expose that visible cue explicitly; memory is a separate alternative. Neither is proven to solve the issue. Changing the observation layout requires versioned inputs and compatible fresh training; do not silently remap the preserved checkpoint.

## Verification and limits

All50 Unity interface cases passed(54,477 assertions);28 Python checks and editor/player compilation passed. Accepted attack/dodge/block accounting and training reward ledgers reconcile. Historical missing telemetry remains explicitly unrecorded. The notebook and dashboard report new telemetry automatically. The audit child is preserved but unbenchmarked; the63.5% parent remains the reference. One training seed,reused validation scenarios,omitted partial episodes,synthetic probes and inference differences constrain conclusions.

## Reviewed record

Reviewed 2 December 2026: dodge exposure and cooldown-response audit, not a reward or opponent-pool treatment. Preserved parent ArenaDuel-149630.onnx (SHA2568f824f4eed41efd6e4409803d163b7755a90ca39a7f743a0051be1d08ce34bdc). Diagnostic run20261202-202844-3781595a continued the exact frozen parent PyTorch checkpoint for100k total steps, seed4112,16 arenas, unchanged rewards/PPO/history; completed154 recorded episodes in80.656 wall seconds,1970.897 simulated seconds. Team0 learns during this budget; team1 uses historical opponents. Counters only describe completed episodes and omit partial/reset episodes. New diagnostic child is preserved but has not been evaluated for strength; do not promote it.

Accepted self-play dodges: team0 1224 (65 during imminent threat), team1 1249 (93 during threat); total2473/158,6.39% reactive by our geometric definition. Actual invulnerability blocks107/138(total245), reconciled with previous attack-dodged counters. Backward-dodging ticks5138/12240 and5259/12490 (about42%); tick counts are correlated samples, not independent dodge events. An imminent threat means an in-cone, in-range enemy strike within .12s at accepted dodge; this labels coincidence, not intent or guaranteed evasion. Movement can evade without a block event. Self-play already supplies substantial dodge volume, so rare/absent dodging is not supported.

Frozen parent eval-20261202-203214-db71bfa9:200 deterministic Baseline Bot matches,seed2027,16 arenas,no learning;127 wins73 losses63.5%,no errors/timeouts/doubleKO. Every pre-existing match field matched earlier eval-20261202-195452-7dff5967 excluding evaluation IDs/UTC; read-only instrumentation did not change tested gameplay. Parent accepted9 dodges,1 during threat,0 blocks; baseline1501 dodges,all1501 during threat,32 blocks;all15010 baseline dodging ticks had backward velocity. High dodge volume in stochastic self-play differs from purposeful deterministic baseline behavior; different policies/states/action sampling prevent a causal or fair rate-of-skill comparison. Ready-threat ticks are post-action samples, not an opportunity denominator.

Parent accepted attacks vs enemy ready:12 light/1875 heavy; during cooldown:395 light/1348 heavy. Light share .64% ready vs22.66% cooling; it does respond to readiness. This can partly reflect bait-then-light tactics; heavy-against-ready is not automatically an error. Observational attack shares do not isolate readiness causally. Offline paired synthetic probes changed only enemy ready flag:824/1728 changed argmax;864 within-reach pairs had560 heavy selections ready vs88 cooling. These probes are sensitivity evidence only, not rollouts, accepted actions or win rates. Eight parent/descendant checkpoint probes toggling enemy winding showed weak dodge preference in most; one descendant had52/864 argmax dodges, others0. This limited probe grid is not an exhaustive archive/opponent-quality evaluation.

Code inspection: the baseline calls IsAboutToHit(position,.12), which uses private windupRemaining and active attack geometry. The35 policy observations expose binary winding/dodge-ready flags but no light/heavy windup type or progress; current PPO is feed-forward without recurrent memory. Sword animation visually shows windup progress. This is a plausible perception/timing limitation, not proof it caused every failure. No observations, combat stats, rewards or existing checkpoints were changed.

Decision: do not launch the proposed larger-history trial on the unsupported assumption that dodges are scarce. More snapshots alone are not evidence of more reactive opponents; no pool change, long run or mastery claim. Next controlled test should examine player-visible windup type/progress (or memory as a separate alternative), versioned model inputs with fresh compatible training, against an unchanged control. Preserve the63.5% parent. All50 Unity cases passed54477 assertions(check-20261202-202553-59683f35);28 Python tests and editor/player compilation passed. Counters reconcile accepted attack/dodge/block totals and reward ledgers. One short seed,reused validation set,synthetic probes and inference-mode differences limit generality. Full artifacts:dodge-audit-plan.json,dodge-audit-results.json,dodge-readiness-probes.json,historical-dodge-probes.json,docs/DODGE_EXPOSURE_AUDIT.md.
