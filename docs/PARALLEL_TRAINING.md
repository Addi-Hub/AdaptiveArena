# Parallel self-play arenas

## Use the dashboard

Open **Training → New experiment**, then select **1, 4, 8 or 16 arenas** near the Python path. Each arena contains two opposing fighters. All arenas collect experience for the same PPO/self-play learning process.

- **10k smoke test** always uses one arena for connection checks.
- **100k throughput test** uses your selected arena count and a fixed 100,000 total trainer-step budget. Run it at each count to measure the benefit on this PC.
- **500k terminal baseline** uses your selection and a fixed 500,000 total trainer-step budget. It starts from scratch with unchanged terminal rewards, not from a previous policy.

The target is shared across arenas, not multiplied by arena count. ML-Agents trainer steps aggregate samples from the active learning team; both fighters do not necessarily contribute to that step counter equally during self-play. Reports may end slightly above the requested target due to batching.

With 16 arenas, the first 15-second timeout can require roughly 12,000 aggregate trainer steps. Early 5,000-step summaries can legitimately report no completed episode. The 100k test is long enough to inspect episode completion rather than ending before the first full round.

Start with four arenas to verify parallel operation. In Results, check that every arena ID has completed episodes and that the total steps and checkpoint are increasing. **Stop & save** closes the shared session; cleanup unloads every loaded arena. Human matches and previous experiments are untouched.

## Measuring speed

Use the same seed/code label for fresh 100k throughput runs at 1, 4, 8 and 16. The dashboard and master notebook show elapsed seconds and **overall trainer steps/second** (reported steps divided by elapsed wall time, including startup and final export). Compare only completed runs. Repeating timings helps detect background-load variation.

Do not assume linear speedup or select 16 solely because it is largest. Additional arenas increase physics, inference and memory work. The best count is the one with measured throughput and acceptable responsiveness on this PC. One Unity/Python process pair is used; this does not spawn 16 game executables or separate trained models.

New runs disable training renderers/effect updates and use local physics at every count. Therefore compare with a **fresh one-arena throughput run**, not the old 500k timing. The historical baseline remains valid as an experiment but is not a controlled benchmark for the new backend.

## Isolation and timing

Each Arena scene is loaded with its own `LocalPhysicsMode.Physics2D`. Scenes may occupy the same world coordinates, but their bodies/colliders cannot interact across physics scenes. Each arena advances its local scene once per fixed tick. Startup checks that all requested scenes exist and use distinct physics scenes. Human/scripted controllers and the human match recorder are disabled before Start.

All scenes load before learning policies are attached, avoiding a partial cohort training while other arenas are still loading. Each arena owns its two fighters, episode timer, reset state and deterministic random generator. Seed for arena i is unchecked signed 32-bit `baseSeed + 7919*i`; it is saved with each episode. Initial side/start-range phases are offset by arena index, with the same alternating close/normal distribution over time.

`episodes.jsonl` includes `arenaIndex` and `arenaSeed`. Episode numbers and simulation ticks are local to each arena; use run ID + arena index + episode number as the episode identity. Historical single-arena records lacking these fields belong to arena 0. Heartbeats include requested/loaded arena counts and individual arena tick counters.

## Self-play cadence and comparison limits

Team changes force a global environment reset. A fixed 4,000 aggregate-step team interval could reset 16 arenas after roughly 250 per-arena steps, before a 750-tick episode could finish. The new configuration uses **team_change = 4000 × arena count**. Snapshot saves and opponent swaps stay at 1,000 aggregate steps; network, batch/buffer, rewards and 15-second duration remain fixed. The full actual configuration is exported.

Scaling changes the experience mixture and number of role changes within a fixed total budget. This is a throughput comparison with a documented derived cadence rule, not proof of identical learning trajectories or model quality. For reward experiments, hold arena count and cadence rule fixed across compared runs. Validate promising models separately against fixed opponents.

## Checks

- Python unit tests verify supported counts, constant total step budgets and unchanged learning settings, plus the derived team-switch interval.
- The artificial trainer fixture accepts `--arenas=16` to exercise multi-agent batches and real ONNX export. It is not Unity physics or a speed benchmark.
- A native check is available in **Adaptive Arena → Checks → Parallel physics (Play Mode)**. Enter Play Mode in MainMenu with no training running first. It creates temporary isolated scenes, checks independent stepping and cross-scene collision isolation, then unloads only those test scenes. A pass is logged to Console.
- An actual parallel Unity rollout remains necessary after installation. Compilation and artificial protocol tests do not establish measured speedup.

References: [Unity local physics scenes](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/scenemanagement/localphysicsmode) and [PhysicsScene2D.Simulate](https://docs.unity.cn/ja/2023.2/ScriptReference/PhysicsScene2D.Simulate.html). The installed Unity 6000.3.9f1 API is used for compilation.
