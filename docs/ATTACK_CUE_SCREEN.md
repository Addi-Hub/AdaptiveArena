# Visible attack cues: matched self-play screen

## Question and reasoning

The dodge exposure audit found many self-play dodges, rather than a complete lack of defensive examples. The preserved policy could observe a binary windup flag and dodge readiness, but had no attack identity, windup progress or recurrent memory. Meanwhile the sword animation communicates attack geometry and progress to a human. The baseline uses exact imminent-hit timing. Missing temporal cues are a plausible limitation, not an established sole cause of poor combat.

This experiment tests a small observation change while preserving player controls, combat, rewards and the historical opponent schedule. No demonstrations, scripted training opponents, automatic aiming or automatic chasing are introduced. The scripted baseline is used only for frozen evaluation.

## Input contract

`combat-v1` remains the default for existing saved runs and models: 35 observations, unchanged order and scaling. `attack-cues-v2` appends four values:

| Zero-based index | Meaning | Encoding |
| --- | --- | --- |
| 35 | Own visible attack identity | +1 light, -1 heavy, 0 outside windup |
| 36 | Own windup progress | elapsed fraction 0–1 during windup, otherwise 0 |
| 37 | Opponent visible attack identity | same encoding |
| 38 | Opponent windup progress | same encoding |

These values describe an attack already underway. They do not reveal queued actions, future intent, hidden recovery timers or random choices. Progress comes from the current combat windup and corresponds to the sword animation's elapsed phase, sampled at the simulation tick. The binary windup inputs remain available. Dodge cancellation, attack resolution and round reset clear the extra cues.

Settings and evaluation protocols record the schema. Training and evaluation configure their observation count from it. ONNX inference preflight rejects a shape mismatch; parent initialization rejects incompatible schemas. Old models retain their 35-input adapter.

## Predeclared comparison

- Fresh control: `quick-ppo-cue-control-v1`, 35 inputs.
- Fresh treatment: `quick-ppo-cue-treatment-v2`, 39 inputs.
- Both: seed 4113, 500,000 total trainer steps, 16 isolated arenas, uniform-angle starts, world coordinates, explicit turn-rate aiming and the same five combat actions.
- Both start with fresh weights and normalization. A 35-input parent cannot be loaded into a 39-input network. Same seed does not imply identical initial weights when dimensions differ.
- Both use normalized 256×2 feed-forward PPO, learning rate .0002 linear, batch 1024, buffer 20480, gamma .999, horizon 512, 30-second rounds and the existing self-play history schedule (save 50k, swap 25k, team change 200k, pool 10, latest .5).
- Rewards remain win +1, loss -1, timeout -.1, actual damage dealt +.003/HP, successful invulnerability block +.02, near-facing .001/s capped .03, and new-best approach .01/unit capped .05. Other components are zero. Neither training return nor self-play Elo determines the winner.
- Evaluate the preselected final exports, without learning, in 200 identical deterministic baseline scenarios: 100 paired starts with sides swapped, validation seed 2027, 60-second cap. Record attack traces and dodge diagnostics.
- Primary outcome: baseline wins. Inspect damage, remaining health, hit rate, range misses, movement and reactive dodges for possible failure modes.

This is one short training seed and uses previously inspected validation scenarios. It cannot establish universal optimality, isolate neural initialization randomness, or certify the 90% target. A paired scenario bootstrap describes scenario variation conditional on these two trained policies, not training-seed uncertainty. The existing 63.5% reference checkpoint remains preserved independently.

## Verification

The learning-interface suite passed 51/51 cases and 55,596 assertions (`check-20261202-204920-f6e8d9d9`). New fixtures cover both fighters and both attack types, monotonic windup progress, cancellation, resolution, reset, finite 39-input vectors and exact equality of the original 35-value prefix. Thirty Python bridge/audit checks passed, including profile matching, schema drift and rejection of incompatible parent initialization. Editor and player C# compilation passed.

## Results

Visible attack-cue screen, 2026-12-02. Both preselected final exports completed 200 deterministic Baseline Bot matches, validation seed2027, identical100 paired starts with sides swapped, no learning. Both trained fresh for500k steps across16 arenas, seed4113; saved trainer configurations are identical. Only schema/profile/identity/time differ in saved settings. Control combat-v1 uses35 inputs; attack-cues-v2 appends own/opponent light-heavy identity and elapsed windup fraction,39 inputs. Fresh weights were necessary; dimensions also alter initialization, so one seed cannot isolate all neural initialization variance.

Control20261202-205024-ed39be79:0/200 wins,200 losses,no timeouts/doubleKOs,6.75 mean damage dealt,0 HP remaining,93.25 baseline HP remaining,9.458s duration.90 hits/3548 accepted swings=2.54%.2880 wrong-aim-only misses,421 range-only misses. Facing14.05% of observed ticks. No accepted dodges in deterministic baseline evaluation.

Cues20261202-205738-2b01c968:0/200 wins,200 losses,no timeouts/doubleKOs,41.775 mean damage dealt,0 HP remaining,79.225 baseline HP remaining,11.740s duration.534 hits/5415 accepted swings=9.86%.2470 wrong-aim-only misses,1580 range-only misses. Facing45.59% of observed ticks,retreat92.67%,near-wall83.31%.13 accepted dodges,8 coincident with an imminent valid incoming strike,7 invulnerability blocks. More damage and some defensive responses did not produce wins. Baseline healing means remaining HP is not simply100 minus damage dealt.

Conclusion:the added visible cues are implemented and provide a plausible descriptive improvement in combat, but this short single-seed screen fails the primary win criterion for both candidates. Do not claim the issue is fixed, that cues are useless, or that more training guarantees success. A zero-width paired bootstrap at0 wins in both samples is a degenerate observed sample, not proof of equal true performance. Reused validation scenarios are not a held-out final test. Reactive-dodge labels describe timing coincidence,not intent; ticks are correlated.

Preserve the existing63.5% checkpoint20261202-172002-5e3db767/ArenaDuel-149630.onnx (SHA2568f824f4eed41efd6e4409803d163b7755a90ca39a7f743a0051be1d08ce34bdc); hash verified unchanged. Neither fresh candidate is promoted. The next proposed research step is a matched longer-budget continuation of both candidates with unchanged rewards,schemas and PPO settings, predeclared final evaluation and ideally additional training seeds. Do not spend an overnight run on the cue candidate alone or mix more reward changes into this comparison. No further training was launched.

Verification:51/51 Unity learning-interface cases and55596 assertions passed;30 Python bridge/audit tests passed; editor/player C# compilation passed. Original35 observations remain exactly unchanged; light/heavy identity, advancing windup,cancellation,resolution and reset checked for both fighters. ONNX exports verified35 vs39 inputs; frozen evaluation protocols record schema and use matching adapters. Initialization rejects incompatible schemas. Episode reward ledgers,matched scenarios,trace damage/hits/accepted swings,and frozen checkpoint hashes audited. All earlier results and failed checks retained.

