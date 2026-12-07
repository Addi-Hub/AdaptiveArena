# Short Python training-pipeline audit

Run **Adaptive Arena → Checks → Python training pipeline (short)** from MainMenu, or use the Training dashboard's **Run Python training pipeline audit (50k steps, 4 arenas)** button. The Editor menu enters Play Mode automatically when started from Edit Mode. The dashboard starts the existing Python bridge and local arenas automatically.

This is a diagnostic run, not a reward comparison or a combat-quality experiment. It uses standard PPO/self-play with real Arena scenes and policy actions, 50k total steps, four arenas, 15s rounds and shorter snapshot/team-change intervals so both learning roles and frozen opponents can be observed quickly. There are no demonstrations or scripted replacement actions. It uses a fresh model and never overwrites prior runs.

## Evidence collected

Under the new run's `pipeline-audit/` folder:

- `unity.jsonl`: observations, pending step rewards, applied actions and damage-reward events, identified by native Agent episode ID and team. The pinned Agent private fields are read only for logging.
- `python.jsonl`: received protobuf observations/rewards, converted DecisionSteps/TerminalSteps, and protobuf actions sent back to Unity.
- `events.jsonl`: PPO update weight fingerprints, team changes, saved snapshots and opponent swaps.
- `unity-finished.json`: the Unity trace was closed and flushed.
- `python-close-started.json`: Python entered the toolkit close routine, before sending QUIT. Unity records this boundary explicitly.
- `report.json`: comparisons, counts and pass/fail-or-incomplete checks. Master notebook exports embed this report separately from learned-policy evaluations.

Read-only wrappers call the original ML-Agents 1.1.0 methods unchanged. They are installed only in the diagnostic Python process and removed after training. No toolkit/site-packages files are edited. Actor parameter fingerprints must change on at least one PPO update for each team. Frozen actor state must remain unchanged during optimization and between authorized swaps. Swapped opponent state must match an available historical/current snapshot. Only the active learning team's trajectories may reach PPO.

The transport comparison checks all recorded observation vectors and step rewards, distinguishes terminal from decision samples, and checks Python-to-Unity actions. Protobuf-to-array conversion is checked independently. Empty/missing traces, missing team coverage or absent damage events cannot pass. Terminal flags and rewards are also recorded for inspection. Instrumentation has runtime overhead, so throughput is not a benchmark.

## Lifecycle boundaries

Unity invokes local zero-action callbacks when the Academy is reset and after Python closes the connection. These are not policy decisions sent by Python. The comparison excludes a reset callback only when its tick becomes zero, its Academy epoch increases, all action values are zero, and the number per agent is bounded by logged Python reset commands. Shutdown callbacks require an explicit Python close marker (or a disconnected communicator); all excluded observations must have zero reward and be nonterminal, and all excluded actions must be zero. Their counts remain visible in the report. An unexplained callback, nonzero shutdown reward/action or ordinary value mismatch fails the audit.

The first three native diagnostic reports remain saved as failed/incomplete: the original comparison did not identify these lifecycle callbacks precisely. Their overlapping communicated values matched, but callback counts did not. The third identified a close occurring between observation and action in the same tick; the final logger checks the marker at each callback. Later instrumentation adds boundary evidence; it does not rewrite those reports or modify training actions.

## Limits

Passing verifies the covered short run, not every optimizer, all hyperparameter combinations, learned-policy quality or every 16-arena scheduling case. Hash changes prove parameters changed, not that they improved. Identical transport proves the logged values arrived, not that the reward objective is suitable. The audit is tied to pinned APIs; incompatible versions should fail visibly. Failed or incomplete reports are retained and must not be interpreted as successful training research.

If a check fails, inspect the raw records and fix a concrete cause before another long run. If it passes, the remaining investigation concerns learning incentives, representation, exploration and opponent dynamics rather than a demonstrated data-transport fault.

## Native result (2 December 2026)

Run `20261202-135511-6d6bfa22` passed all 15 checks at 50k total steps / four arenas. It matched 100,240 observation/reward pairs and 100,072 actions, with 100,240 converted samples and no conversion errors. Coverage included 128 terminal samples, 172 damage-reward events, 400 routed trajectories, 33 PPO updates across both teams, four team switches, 22 snapshots and 24 opponent swaps. Frozen opponents passed 33 optimizer checks and 12,485 between-swap checks. Explicit lifecycle accounting excluded 32 reset zero-actions and 56 shutdown callbacks; there were no unexplained mismatches or instrumentation violations.

This found no covered data-flow fault. It does not establish combat strength or explain the poor long-run policy. Continue short matched learning experiments before allocating another overnight run.
