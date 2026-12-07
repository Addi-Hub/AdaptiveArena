# Mirrored combat clock correction

Date: 2 December 2026. No new RL training was performed.

## Problem and evidence

The 48-case learning-interface suite failed repeatedly in the baseline mirror fixture (reports `check-20261202-190950-a65af4fe`, `check-20261202-191145-c0cbd01a`, and instrumented `check-20261202-193644-05ff7fb0`). The injured-bot fight first exceeded the unchanged 0.003 position tolerance at tick 215.

The full pre-fix trace shows the first fighter at clock 103.9399642944336 with knockback deadline 103.9399642944336: knockback was over and commanded velocity resumed at -5. Its mirror was at clock 109.9799575805664 with deadline 109.97996520996094: float rounding kept knockback active, producing velocity -0.000245836 instead of +5. The position discrepancy became 0.1000397 units in one 0.02-second step. This establishes a clock-dependent combat divergence; it does not establish that every historical evaluation variation had the same cause.

## Correction and rationale

Dodge end, dodge readiness and knockback deadlines now use double precision and Unity's double clock. A one-microsecond boundary tolerance prevents float-authored durations from extending an exact physics boundary by a whole tick. This is 0.005% of a 20-millisecond physics step. The baseline attack scheduler uses double fixed time with the same boundary tolerance. Durations, damage, movement speed, rewards and model input/action layouts were not changed.

Using the double equivalent of the existing clock preserves Update-based player input behavior as well as FixedUpdate-based agents. Relative attack/heal countdowns already avoid large absolute-clock subtraction and remain unchanged. Cosmetic effect timers are unchanged.

## Verification

The original full suite passed after the combat fix: `check-20261202-194028-d1e880e3`, 48/48 cases, 28,634 assertions. Editor and player script compilation passed. The baseline mirror fixture now repeats healthy and injured fights at a second absolute clock phase after a seven-tick offset. Each phase checks positions, velocities, facing, HP, charges, flags, all 35 observations and action ledgers. Original tolerances and case order are retained. Full JSONL traces are preserved beside each report, with double-precision diagnostic timer values (these are not policy observations).

Expanded full-suite regression: `check-20261202-194137-a339905a`, 48/48 cases, 54,439 assertions. All 2,400 mirror trace rows were captured across two clock phases and both starting-HP conditions.

## Research consequence

Existing checkpoints and failed reports are preserved. Earlier win rates describe the old timing implementation; do not silently relabel them as results under this correction. Frozen checkpoints can still load because the model interface is unchanged, but should be evaluated again before further training comparisons. Passing scripted checks is evidence for the tested simulation paths, not evidence of strong gameplay or a 90% baseline win rate. The master notebook export includes this correction and the complete saved check history automatically.
