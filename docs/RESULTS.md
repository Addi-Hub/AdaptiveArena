# Unity research dashboard and recording

Open **MainMenu**, press Play, then choose **Training**. Viewing/exporting results needs no Python. Self-play smoke and terminal-baseline runs require the pinned Unity/Python packages; see [SELF_PLAY_SMOKE.md](SELF_PLAY_SMOKE.md).

## Current workflow

1. In **New experiment**, enter the hypothesis, code revision/build label, proposed rewards and parameters. Defaults are proposals, not optimal values; they do not change practice combat.
2. **Save experiment plan** saves settings without running training. **Record practice vs Baseline Bot** creates a gameplay run and opens the arena. Regular Play vs Bot also records gameplay automatically.
3. Fight, restart with R, or return with Esc. Matches are untimed. Double knockouts award both a win. Restarts and exits are aborted, excluded from win rates. No policy is trained or adapted.
4. Return to **Training → Results & reasoning**, refresh and select the run. Review combat statistics and HP charts, then save your rationale and reviewed conclusion. Save notes before refreshing or switching runs.
5. **Export master notebook** rebuilds `AdaptiveArena-master.ipynb` from **all** saved experiments. **Open results folder** shows the location. Export is manual so an open notebook is not overwritten after every fight.

## Storage

Data lives in `Application.persistentDataPath/Experiments`, outside Assets and the repository. On Windows the normal path is `%USERPROFILE%/AppData/LocalLow/<CompanyName>/<ProductName>/Experiments`. Use the folder button for the actual location. Changing company/product settings changes that location.

Each timestamp/UUID run folder contains:

| File | Contents |
| --- | --- |
| `settings.json` | Version, creation time, Unity/game version, manually supplied code revision, mode, hypothesis, proposed rewards/parameters, reasoning/conclusion |
| `matches.jsonl` | IDs/timestamps, context, checkpoint, completed/aborted/error status, outcome, duration, HP and combat totals |
| `<match-id>-states.jsonl` | Per-fixed-tick snapshots plus initial/terminal frames: positions, velocities, requested movement, facing, HP, heal charges and windup/heal/dodge/readiness state |
| `<match-id>-events.jsonl` | Accepted attacks/dodge/heal requests, cancellations, actual hits/damage, restored HP and attacks avoided during dodge |
| `episodes.jsonl` | Self-play terminal outcomes, arena index/seed, returns, hits, duration, side/spawn positions and local simulation tick |
| `training-status.json` | Live trainer state, reported total steps, arena count, elapsed time, overall steps/second, errors and final checkpoint path |
| `trainer-config.yaml`, `python-versions.json`, `trainer.log` | Actual trainer configuration, dependency versions and diagnostics |
| `trainer/checkpoint/` | TensorBoard events, checkpoints and exported ONNX policy |
| `metrics.jsonl` | Trainer interface: one JSON object per line with `step` (integer), `metric` (string), `value` (finite float) |

Snapshots are telemetry, not a finalized learning interface. Only accepted discrete actions are logged, not rejected requests. Frame order follows Unity execution order, not an explicit trainer transition protocol. Self-play uses ML-Agents transitions separately; human telemetry still needs a validated adaptation transition/reward interface. Exact internal cooldown timers are not recorded as policy inputs.

Damage counts actual HP removed. Healing excludes overheal. Canceled healing spends its charge and restores nothing. Attack counts are accepted starts, not guaranteed swings or hits. Both-win outcomes are separate and can make human/bot win counts sum above match count.

Streams flush approximately once per simulation second and close at match end/reset/exit. Crashes may lose buffered frames or leave a stream without a summary; these are not completed matches. Recording failures appear on the HUD. Error summaries are excluded from statistics. Long untimed games can create large files; there is no automatic deletion.

## Master notebook

The export embeds every run's settings, reviewed notes, match summaries and metric series. It follows the supplied example: problem understanding, analytic approach, data requirements/collection/understanding/preparation, modeling, evaluation, deployment, reflection and references. Raw per-tick/event streams remain in the run folders, outside the notebook. Keep them for detailed inspection or future adaptation.

Open in Jupyter or VS Code and run cells in order. Numerical summaries need Python's standard library; plots require `matplotlib` in the kernel. Unity export needs no Python or Jupyter. Empty datasets remain explicit. The self-play bridge imports actual TensorBoard scalars into metrics.jsonl for learning curves. The master export also includes self-play episode summaries and trainer status.

Saved settings are immutable; reasoning/conclusion notes remain editable. New Editor play sessions create new gameplay run IDs. Refresh reloads recordings and discards unsaved notes. Invalid JSON fails visibly rather than silently dropping records. Do not edit result files during export.

## Checks

Set `ARENA_FOUNDATION_CHECK_ROOT` to a disposable output directory. Run Unity with `-batchmode -nographics -projectPath <project> -executeMethod ArenaFoundationChecks.Run -logFile <log>`. Checks use isolated storage and never read player history. Generated sample notebooks are fixtures, not training results.

Parallel runs and 100k throughput comparisons are documented in [PARALLEL_TRAINING.md](PARALLEL_TRAINING.md). The notebook includes their settings and measured rates; it does not assume a speedup.

## Frozen-model evaluation

Results & reasoning now offers a 200-match evaluation against the Baseline Bot using a chosen checkpoint from the selected run. Protocols, frozen policy copies, individual match records and summaries live under `evaluations/<id>/` inside that run. They are included in master export separately from human fights and self-play episodes. See [FROZEN_EVALUATION.md](FROZEN_EVALUATION.md) for seeds, sides, timeout rules, inference and uncertainty.

## Learning-interface audit (2 December 2026)

The native Unity scripted audit passed 41 cases / 1,704 assertions for observation mapping, movement, aiming, attacks, dodge/heal behavior, damage rewards and terminal/reset accounting. Reports are included in master export separately from training and policy evaluations. This does not establish that the RL system is bug-free or explain the failed overnight policy. See [the audit protocol and limits](LEARNING_INTERFACE_AUDIT.md).

## Python training-pipeline audit (2 December 2026)

The native 50k-step / four-arena diagnostic passed all 15 checks. Observations/rewards and policy actions arrived unchanged, both teams received PPO weight updates, trajectory routing matched the active learning team, and historical opponents remained frozen between swaps. Earlier incomplete attempts are retained and document corrections to diagnostic reset/shutdown accounting. This does not establish that the policy is strong. The dashboard can repeat this audit, and master export embeds its report. See [protocol, counts and limits](PIPELINE_AUDIT.md).
