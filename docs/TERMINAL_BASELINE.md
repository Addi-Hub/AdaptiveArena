# Terminal-only self-play baseline

## Verified smoke test

Run `20261130-140752-fe0fc018` completed at 10,000 reported trainer steps in 58.765 wall-clock seconds. Its 12 completed episodes all ended with `TimeoutBothLose`, and six hits were recorded. Both terminal rewards were -1 in every episode. The exported ONNX file exists (36,389 bytes) and passed ONNX model validation. No trainer error was recorded.

This establishes successful communication, actions/hits, episode resets, metric collection and export. It does not establish a strong policy, a knockout strategy or performance against the scripted Baseline Bot. The earlier failed run is retained separately; its communication timeout is not treated as an episode loss or successful completion.

## Next run

Open **Training → New experiment → Start 500k-step terminal-reward baseline**. This starts a **fresh model**, not a continuation of the smoke checkpoint. The actual settings are saved under a new experiment ID and included in the master notebook. Keep the same seed (4107 for the reviewed smoke run) and code label when making the first comparison.

| Setting | Baseline |
| --- | --- |
| Target trainer steps | 500,000 |
| PPO, network, batch/buffer, learning rate | Same as smoke: 64x2, 128/1024, 0.0003 linear schedule |
| Environment | One arena, same mixed close/normal starts and alternating sides |
| Episode limit | Same 15 simulation seconds |
| Rewards | Same +1 win, -1 loss, -1 each on timeout, +1 each on double knockout |
| Damage/healing/dodge/facing shaping | None |
| Summary frequency | 5,000 steps |
| Checkpoint interval / retained checkpoints | 50,000 steps / 4 |
| Self-play snapshot and opponent swap settings | Unchanged from smoke |

The increased budget tests whether more experience produces combat and knockouts before adding shaping. Extending max_steps also stretches the linear learning-rate schedule over that longer budget; this is not a comparison at an identical per-step learning rate. Reduced summary/checkpoint frequency limits reporting/export overhead; the saved trainer configuration records these differences. Draft fields other than seed/code label remain proposals, not changes to these fixed presets.

At smoke throughput, 500k steps would take roughly 49 minutes. This is an extrapolation, not a promised duration; Editor load and training updates can change throughput. **Stop & save** remains available. ML-Agents may end Play Mode at completion; reopen the dashboard and refresh to inspect the result.

## Review criteria

- The run must reach its target and report `completed`, with an exported policy.
- Inspect completed episode count, timeout fraction, knockout outcomes, hits and reward curves over the run, rather than judging only the final checkpoint.
- A high timeout fraction is an observation, not a broken pipeline or evidence that the reward design is best.
- Sparse terminal rewards and 15-second episodes may provide insufficient learning signal. If longer training still produces no knockouts, document that result before testing shaping or episode duration as separate changes.
- Self-play Elo and return do not establish performance against the fixed Baseline Bot. Frozen policy evaluation is a later milestone.
- This is one initial seed, not evidence of robustness or an optimal algorithm. Repeat promising configurations across independent seeds during later comparisons.

Record the final interpretation in **Results & reasoning**, then export the master notebook. Both smoke and terminal-baseline run types appear in its self-play summaries and curves. No reward experiment or player-adaptation stage is claimed complete by this baseline.

## Parallel implementation update

The historical result above used one arena. New baseline runs use the selected 1/4/8/16 arena count, isolated local physics and disabled training rendering. Team-switch cadence scales with arena count. For speed comparisons, use fresh 100k throughput runs including a new one-arena reference; see [PARALLEL_TRAINING.md](PARALLEL_TRAINING.md). Do not treat historical wall time as a controlled benchmark of the new backend.
