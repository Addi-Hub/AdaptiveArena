# Play against the frozen self-play model

Open MainMenu, enter Play Mode, choose **Play vs Bot → Trained AI - frozen self-play model**. The original Sparring Partner and Baseline Bot choices remain available. Player controls are unchanged: WASD movement, mouse aim, left/right mouse light/heavy attacks, Space dodge, E heal, R restart and Esc menu. Human matches have no time limit.

The opponent uses the preserved final model from `20261202-223014-e29d74fa`, SHA256 `d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b`. A separate copy is packaged at `Assets/_Game/Resources/Policies/ArenaDuelBaseline.onnx`, so normal play does not depend on an external training-results path. Do not replace it silently with another export.

Inference reuses `ArenaSelfPlayAgent` with 39 observations (`attack-cues-v2`), world coordinates, turn-rate controls, deterministic Burst CPU inference and one decision per .02s physics tick. `reflect-right-start-v1` reflects observations/actions only when the model starts to the right of the human. The choice is fixed for the whole round and recomputed at restart. This is the exact policy mapping validated against the scripted baseline, not a claim that the network learned symmetry. Human-controlled opponents and untimed play differ from the benchmark protocol; 91.4% baseline wins do not predict a human win rate.

The scripted opponent controller is disabled while the model controls that fighter. No trainer is launched, no reward coefficients are configured and no model weights are updated. The model is shape-checked and preflighted before loading the arena; the Editor also checks its original asset hash. A missing/incompatible model reports an error instead of falling back to scripted actions. If a trainer is already connected, restart Play Mode first.

## Recording

Each trained-opponent selection starts a new `gameplay-recording` run. Matches use context `human-vs-frozen-policy` and opponent label `Trained AI (5M, mirrored)`. Run/match metadata records the source run, checkpoint, model SHA256, transform and actual reflected-side flag. Completed matches, restarts and exits retain the existing completed/aborted classification. A subsequent scripted selection creates a separate recording run rather than mixing it into a frozen-policy run. Existing human state/event logs record both fighters' combat events, damage, HP, healing and dodge counters. The existing dashboard and master exporter include these gameplay recordings; they remain distinct from frozen baseline evaluations.

The research notebook and PDF dated 3 December remain historical snapshots and were not regenerated or changed by this gameplay addition. Player adaptation remains a separate future milestone.

## Verification

Editor and player C# compilation passed before installation. Live smoke checks and recording review are recorded in the accompanying workspace verification report after testing. Original installed files were backed up before replacement; original training/evaluation/model data remains untouched.
