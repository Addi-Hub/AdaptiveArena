# Attack aim and cancellation investigation

## Actual diagnostic

Frozen combined-reward run `20261202-142400-33e378d6`, evaluation `eval-20261202-145450-63efe928`: 200 completed sampled matches against Baseline Bot, zero wins, 200 losses, 17.325 mean damage. Scenario seed 2027, inference seed 12345, 16 arenas. Frozen model SHA256 verified unchanged: `56ed905bbc3c44f4b5bffdc42109aed665c3ea31295653228bc94cabab2a8c75`. No learning or action substitution occurred.

## Exact attack outcomes

Each of 3,586 model attack starts had exactly one corresponding resolution or cancellation, matched by match index and attack serial. Counts matched the normal combat counters: 147 hits and 742 cancellations (644 dodge + 98 knockout).

| Outcome | Attacks | Percent of starts |
|---|---:|---:|
| Wrong aim, within range | 1,067 | 29.8% |
| Wrong aim and out of range | 1,133 | 31.6% |
| Out of range, correct aim | 372 | 10.4% |
| Canceled by own dodge | 644 | 18.0% |
| Canceled by knockout | 98 | 2.7% |
| Enemy dodge invulnerability | 125 | 3.5% |
| Hit | 147 | 4.1% |

These are disjoint categories. Combined wrong-aim resolutions total 2,200 (61.4% of starts). This does not mean 61.4% could be fixed by aim alone: 1,133 were also out of range. Completed swings total 2,844. Only 556 starts were both in range and correctly aimed. 499 completed attacks started inside the cone but resolved outside it.

For completed swings, median absolute change in the model's facing vector from start to strike was 87.1 degrees; 1,380/2,844 changed by over 90 degrees. Median angle between facing and opponent direction at strike was 87.7 degrees. This measures endpoint change, not total angular travel or a per-frame trace. The baseline's corresponding medians were 3.54 degrees facing change and 0 degrees target error; it had no out-of-cone resolutions in this run.

Heavy attacks: 364 dodge cancellations out of 1,678 starts (21.7%). Light attacks: 280/1,908 (14.7%). This is descriptive: states/action choices differ, so it does not isolate windup duration as a cause.

## Interpretation

Aiming/range coordination is the dominant measured failure, with self-cancellation a secondary contributor. Frequent independently sampled absolute aim vectors are consistent with the observed large changes during windup. That mechanism is a hypothesis; this trace does not compare alternate action encodings or establish that a lower decision rate will help. Nonfatal damage currently does not cancel a swing; knockout does. No evidence supports removing the player's ability to dodge-cancel or rotate while swinging.

Do not extend this setup overnight based on the diagnostic. A next short experiment should target temporal consistency of policy control (for example a longer decision interval while retaining rotation and dodge-cancel), with an explicitly matched simulation-time budget: changing decision frequency changes the meaning of trainer steps and discount/rollout durations. Preserve the current model and reward settings as a control. No such gameplay/training experiment was implemented in this investigation.

## Instrumentation and verification

A repeatable dashboard button **Inspect sampled attack aim and cancellations vs Baseline Bot (200 matches)** writes `attacks.jsonl` next to that evaluation's protocol and per-match results. It logs both fighters' accepted starts, strike geometry and outcomes, and cancellation reasons. Geometry is measured at the actual combat decision, not inferred from round-average facing. Normal gameplay has no subscriber and no trace file. Core combat behavior, observations, actions and rewards were retained; only read-only event notifications were added.

Native Unity checks passed 43 cases / 1,822 assertions, including traced known hits, aim misses, range misses and invulnerability blocks. Editor and player source compilation passed. Foundation storage/evaluation fixtures passed. The native report is copied as `attack-trace-native-check.json`.

This is a new stochastic diagnostic run, not an exact replay of the preceding 15.15-damage run. Logging adds overhead and parallel stochastic sampling can produce different trajectories despite the same seed. No improvement is claimed from the difference. Raw traces remain in the original experiment folder; compact analysis is in `attack-failure-analysis.json`.
