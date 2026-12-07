# Opponent-relative coordinate screen

## Question and fixed comparison

Can opponent-relative observations and movement improve pure PPO self-play and reduce the observed left/right weakness? Previous mirrored gameplay tests passed, while the learned policy behaved differently for equivalent orientations. This motivates a representation experiment, not a reward change.

Run two fresh 500k-step experiments with 16 isolated arenas, training seed 4109. Profiles: `quick-ppo-frame-world-v1` and `quick-ppo-frame-opponent-v1`. Both use close-angle-v1 starts, the same 35 player-visible observations, three continuous actions (movement X/Y and signed turn speed), five discrete combat choices, normalized 256x2 MLP, batch 1024 / buffer 20480, LR .0002 linear, gamma .999, rollout 512, three epochs, 30-second rounds and identical historical-opponent schedules. Save every 125k and retain five checkpoints. Both start with fresh weights, optimizer and normalization. No demonstrations or scripted training opponents.

Rewards unchanged from the turning setup: win +1, loss -1, timeout -.1, actual HP dealt +.003, HP taken/healed 0, successful enemy strike dodged +.02, near-facing .001/second capped .03, approach .01 per new-best unit outside reach capped .05. Completed-miss reward remains zero. Raw returns across different reward designs are not used to select this comparison.

## Versioned input/action contract

Settings and evaluation protocols record `observationFrame`: `world-v1` (legacy/default) or `opponent-v1`. Old JSON without this field keeps world-v1. Unknown frames are rejected. Opponent-v1 requires turn-rate aiming. Legacy continuation and learning-rate controls reject opponent-frame source weights; Python also checks source/target frame equality before copying initialization. Input/output counts alone cannot establish compatibility because both versions have the same tensor dimensions.

For opponent-v1, basis x is the unit vector from the agent to its opponent; basis y is the counterclockwise perpendicular. If positions coincide, use the agent's facing direction. Rotate arena-centered own/opponent positions, relative position, both velocities and both facing vectors into this basis. Positions use arena half-diagonal normalization and relative offsets use the full diagonal. Distance, HP, charges, flags and signed orientation retain their meanings. Four wall inputs are distances along negative/positive local x and negative/positive local y to the arena bounds, normalized by the full diagonal. This retains visible directional boundary information without world-left labels.

Continuous movement is clamped as before and rotated from local to world coordinates. Local positive x means moving toward the opponent, negative x away; y moves perpendicular. The agent still chooses how much and which way to move. Signed turn remains explicit, capped at 360 degrees/second, and zero turn holds facing. There is no automatic rotation toward the opponent, forced approach, extra action, higher speed or hidden opponent information. Existing player controls and scripted baseline are unchanged.

The frame is rotationally equivalent under 180-degree rotation of the arena state. It does not impose complete reflection invariance: lateral movement and signed turn reverse under reflection. Arena boundaries can still legitimately make situations different. Compare gameplay outcomes rather than assuming an invariant representation guarantees tactical quality.

## Verification and evaluation

Before training, verify old world-frame observations and controls still pass the existing interface suite. New runtime cases check all 35 relative observations, directional wall rays, moving velocity projections, movement mapping/speed, explicit turn, no automatic aiming and 180-degree observation equivalence for both fighter roles across eight directions. Python tests require identical trainer configurations for both profiles and reject incompatible frames/initialization and changed rewards.

Primary screen: evaluate each preselected final export for 200 matched deterministic Baseline Bot matches, validation seed 2027, both sides, no learning. Compare wins, damage, HP, timeouts, hit/attack/defense counts and per-side performance. Intermediate snapshots remain preserved but are not substituted for the final model after looking at results. Seed 2028 has already been consumed in earlier diagnosis and is not an untouched final test. Any promising result needs repeated training seeds and a new scenario seed before claiming robust success. A 500k single-seed result is a short screen; neither failure nor success proves universal optimality or the 90% target.

The existing 64.5% candidate and every prior checkpoint remain on their original world-frame adapter. This test does not continue from those incompatible weights and does not erase the previous research.

## Completed screen (2 December 2026)

| Fresh final model | Run ID | Baseline wins | Mean damage dealt | Hits |
|---|---|---:|---:|---:|
| World frame | 20261202-181705-a1a5547e | 0/200 | 0 HP | 0 |
| Opponent-relative | 20261202-182448-2f1a25bb | 0/200 | 23.7 HP | 217 |

Both completed 500k steps on 16 arenas. Training took 413.8 seconds (world) and 395.0 seconds (relative). World training recorded 385 episodes, including 220 timeouts; relative recorded 335, including 285 timeouts. Final deterministic evaluations used the same 200 scenarios, seed 2027, 100 starts on each side. Both lost all 200 matches by knockout. Relative damage averaged 24.45 HP starting left and 22.95 HP starting right; it accepted 2,254 attacks and landed 217 hits. World accepted no attacks. No intermediate checkpoint was substituted for the preselected final model.

The relative representation increased combat activity, but did not improve wins in this screen. Zero wins on both sides is a floor effect and does not establish that side bias is resolved. This is one fresh training seed at a short budget, with reused validation scenarios: it cannot establish universal superiority, equal true strength, or that longer training would necessarily fix the problem. Observations and movement changed together. Neither new model replaces the preserved earlier 64.5% candidate (129/200 on seed 2028), which was trained through a different lineage and budget. The default remains world-v1.

The first world evaluation stopped after 52 matches because a Windows reader temporarily locked the summary file. That partial evaluation is preserved and excluded from the primary comparison. A bounded atomic-save retry now tolerates transient locks while preserving the previous complete file and still reporting persistent failures. A focused lock/release and persistent-lock test passed; the fresh full 200-match rerun completed successfully.

Verification: 25 Python tests passed; editor and player scripts compiled; the actual Unity interface report passed all 47 cases and 28,602 assertions. The results audit checked matching trainer configuration/rewards, fresh initialization, model hashes, paired scenarios, frame contracts and relevant evaluation code hashes. Machine-readable results and the comparison plot are saved with the research outputs. Conclusions are also recorded on both dashboard runs and included in the exported master notebook.
