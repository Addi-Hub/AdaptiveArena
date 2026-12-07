# Minimal self-play connection test

## Run from Unity

1. Let Unity restore **com.unity.ml-agents 4.0.0** and its inference dependency after opening the project. Open MainMenu and enter Play Mode.
2. Open **Training → New experiment**. Check the Python executable points to the existing `anaconda3/envs/adaptive-arena/python.exe` (Python 3.10.12, ML-Agents 1.1.0). Do not replace it with the unrelated system Python environment.
3. Click **Start 10k-step self-play smoke test**. Python starts in the background using a synchronous one-environment manager, avoiding Windows worker spawning for this first test. Once it is listening, Unity loads Arena additively and attaches two opposing learning agents automatically. Keep the Editor playing.
4. The live dashboard shows trainer state, reported steps and completed episodes. **Stop & save** requests graceful stopping. Wait for export to finish. There is no forced process kill/restart loop.
5. On completion, ML-Agents may end Editor Play Mode as part of its normal shutdown. Re-enter Play Mode, open Training, refresh, and select the self-play run. Inspect completed episodes, timeout counts, hits, metrics and the exported checkpoint path. Export the master notebook.

This first connection supports Editor training with **one arena and two agents**. A separate 500k-step terminal-only baseline is now available after smoke verification; see TERMINAL_BASELINE.md. Baseline and 100k throughput runs now support 1, 4, 8 or 16 isolated arenas; see PARALLEL_TRAINING.md. Smoke remains one arena. Custom learning configurations and resume remain unavailable. The editable draft parameters do not silently control the smoke test.

## Fixed actual smoke settings

| Setting | Value |
| --- | --- |
| Algorithm | PPO with toolkit self-play (teams 0 and 1) |
| Target trainer steps | 10,000 (toolkit may finish slightly above target) |
| Arena instances | 1 |
| Observations | 35 floats, one frame, network normalization enabled |
| Actions | 4 continuous + one discrete branch of 5 |
| Decision interval | Every physics step; no artificial reaction delay |
| Episode duration | 15 simulation seconds |
| Network | 2 layers of 64 units |
| Batch / buffer | 128 / 1024 |
| Learning rate | 0.0003, linear schedule |
| Summary / checkpoint interval | 500 / 2500 trainer steps |
| Rewards | Win +1; loss -1; timeout -1 for both; double knockout +1 for both |
| Shaping | None |
| Simulation speed | 10x requested; actual throughput depends on hardware |

The smoke button preserves your seed and code label but saves a separate settings record with these actual overrides. `trainer-config.yaml` records the configuration the Python trainer reads. `python-versions.json` records actual installed dependencies. PPO is a practical first connection, not evidence it is optimal for this game or the future player-adaptation stage.

## Observation/action contract

The 35 observations are: own/opponent positions relative to arena center (4), relative position (2), distance (1), velocities (4), facing vectors (4), health fractions (2), heal-charge fractions (2), both windup/healing/dodging/dodge-ready states (8), dot/cross aim relationships (4), and own four wall distances (4).

Positions/distances are scaled by arena dimensions, velocities by maximum dodge speed, health by max HP and heals by two charges. No time remaining, hidden recovery timer or exact cooldown duration is supplied. These are ideal structured measurements representing visible state, not human visual perception. Side/spawn variation prevents always associating one team with one side; half of resets begin at short engagement range to check contact, half at normal range.

Continuous actions: movement X/Y and aim X/Y. Discrete branch: 0 idle, 1 light, 2 heavy, 3 dodge, 4 heal. Movement magnitude is clamped. Aim is normalized by the shared fighter interface; a zero aim retains facing. Dodge follows movement or facing if stationary. All actions use the exact same combat validation and stats as human/scripted fighters; invalid requests are ignored. Agents do not use heuristic actions if Python fails to connect: startup stops visibly instead.

Human/controller/HUD recording is disabled in the additive training arena before Start. Self-play summaries are separate `episodes.jsonl` records, never human-versus-scripted matches. `simulationStep` is the arena's physics tick count; TensorBoard metric steps are actual trainer steps, which need not equal ticks or total decisions from both teams. Terminal rewards are genuine episode endings, including timeout losses, rather than truncations that bootstrap a value estimate.

## What to inspect

- Trainer state becomes `training`, and episode count increases.
- Both behavior teams connect; initial untrained policies may miss, waste actions or time out frequently.
- Hits can be zero early. A checkpoint proves export, not good fighting.
- Some 500-step summaries may contain no completed episodes; this is valid if episodes span reporting windows. Episode records distinguish this from a broken reset loop.
- Final state is `completed`, trainer steps reach the target, and the displayed ONNX file exists.
- The master notebook contains the self-play settings, status, episode statistics and actual learning curves.

If startup fails, inspect `trainer.log`, `trainer-console.log`, `training-status.json` and, if present, `unity-error.txt` using **Open results folder**. Port 5004 must not already be occupied by an older trainer. Restarting after a failed connection creates a fresh run; it does not overwrite the previous evidence. A graceful early stop is `stopped`, not a successful completed smoke test.

## Communication stalls and shutdown

`TimeoutBothLose` is a normal 15-second episode ending with -1 for each fighter. `UnityTimeOutException` instead means Python received no response from Unity for 60 wall-clock seconds. It is a run failure even if a partial policy was saved.

DecisionRequester schedules both agents every Academy step, after resets and before observations. Requests are not scheduled from a separate FixedUpdate. This avoids requests being cleared by a self-play reset between physics callbacks. Agent shutdown supplies correctly sized empty observations if a parent Rigidbody2D has already been destroyed, rather than throwing from the final OnDisable notification.

Training temporarily enables background execution and restores the original value on exit. This does not establish that losing focus caused an Editor stall: the Editor normally continues when unfocused. `unity-heartbeat.json` records the last simulation tick, Academy step/automatic-stepping flag, time scale, pause/focus state and UTC timestamp. Pausing the Editor also writes a diagnostic snapshot. A stale heartbeat identifies the last known state; it does not prove the exact cause. The dashboard displays a concise timeout reason and preserves the full traceback.

## Checks and limitations

Run `python -m unittest discover -s training/tests -p test_bridge.py -v` with the pinned environment for configuration, scalar-import and atomic-status checks. `training/tests/toy_export_check.py <isolated-output>` runs the real PPO/self-play trainer against an explicitly artificial protocol fixture and checks ONNX export and bridge status. Those outputs are not arena data or evidence of combat learning.

An actual Unity arena rollout is still required to establish native simulation and communication behavior. Player adaptation, learned-model playback and the 200-match Baseline Bot evaluation are not part of this smoke test. Keep the original and future adapted checkpoints separate when adding those stages.

References: [ML-Agents agent design](https://unity-technologies.github.io/ml-agents/Learning-Environment-Design-Agents/) and [training configuration](https://unity-technologies.github.io/ml-agents/Training-Configuration-File/). The pinned 4.0.0 package source and installed 1.1.0 trainer determine the APIs used here.
