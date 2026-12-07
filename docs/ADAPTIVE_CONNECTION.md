# Experimental player adaptation

The opt-in **Play vs Bot → Adaptive AI → Start new adaptive session** menu launches a local trainer and an untimed human match. The frozen AI remains a separate unchanged option. Each new adaptive session starts from the validated original checkpoint. The saved-model selector can restore a committed adaptive checkpoint and optimizer into a new continuation folder. Software checks validate the collection/update pipeline; improved playing strength must be assessed separately.

## Implementation and provenance

- `training/adaptive_bridge.py` loads the exact frozen PyTorch actor, critic and normalization with strict state-dictionary checks. It is a one-client loopback JSON-lines service, not a standard self-play trainer.
- `ArenaAdaptiveConnection.cs` implements begin/decision/finish/abort and validates action identity, version, shape and bounds.
- `ArenaAdaptiveOpponent.cs` supplies exact decision-time observations, applies Python actions through the existing adapter and sends actual reward component deltas.
- `ArenaAdaptiveSession.cs` owns the opt-in menu lifecycle, trainer process, session storage and live counters.
- `training/tests/test_adaptive_bridge.py` uses isolated synthetic software fixtures with copied real trainable weights. These are not human performance observations.

Source run: `20261202-223014-e29d74fa`; checkpoint SHA-256 `113ac16a6d1daa8012accc048e948c9c3910eb923fb4ad17128443713802187e`. The validated frozen playable ONNX remains `d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b`. Neither original is overwritten. Earlier deterministic human recordings lack the exact sampled actions/log probabilities needed for ordinary on-policy PPO and are not used to train retroactively.

## Protocol and learning lifecycle

Begin includes a unique match ID, policy version, `reflect-right-start-v1` and the actual per-round reflection flag. Each decision contains the exact 39 policy-frame inputs, a five-value all-ones action mask, contiguous 50Hz decision ticks, previous-transition reward components and the previous physically applied command. The first request has zero preceding reward and command. Components are damage, dodge, facing, approach and terminal. Final knockout reward is supplied only at finish.

The Python actor samples continuous and discrete actions, recording raw samples, joint log probability and critic value. The pinned ML-Agents Gaussian path applies `clip(raw, -3, 3)/3` to continuous outputs. Unity subsequently limits movement magnitude, reflects commands when appropriate and interprets turn. Raw samples, environment outputs and physical commands remain distinct; log probabilities use raw samples.

Reward profile: win +1, loss -1, damage +.003/HP, successful attack dodge +.02, near-facing +.001/second capped at .03/match, approach +.01 per new-best unit capped at .05/match. Human matches have no timeout. Double knockouts count as a win for both and never trigger optimization. No demonstrations, scripted tactics or additional self-play are introduced.

Transitions spool to disk. Actor/critic weights and normalization stay fixed during a match. Knockout bootstraps to zero; intermediate transitions bootstrap from the next decision's value. GAE is computed across complete matches with terminal boundaries. This prototype does not implement the original self-play trainer's separate 512-step GAE truncation rule; the full-match estimator is recorded in its settings.

Wins and double knockouts are retained without updating. A completed AI loss triggers one bounded attempt using completed matches from the same current policy version, including retained wins. At least 256 transitions are required. More than 100,000 accumulated transitions skips optimization, preserves raw evidence and clears that optimization cohort to bound memory. This technical limit does not impose a match time limit. Aborts, restarts and disconnects do not fabricate losses or trigger updates; unfinished data is ineligible.

Update settings: constant LR .00001, clip .1, one epoch, minibatches up to 128, gamma .999, GAE lambda .95, entropy .001, max gradient norm .5, KL early-stop target .01. These are conservative experimental initial values, not optimized values. Old probabilities are recomputed against the unchanged actor before optimization; reward caps are checked. Normalization remains frozen; adaptation starts with a new optimizer.

After optimization the service saves a trainable checkpoint, exports ONNX, checks the graph/observation width, reload-checks actor tensors and records hashes and metrics. Immutable version files are copied first; atomic publication of `COMMITTED.json` makes a version selectable. Consumers ignore folders without this marker. Export/publication failure restores actor, critic and optimizer state and quarantines the session, retaining the previous version. Version changes are announced only after a successful commit. There is no baseline-bot acceptance test or guarantee of improved strength.

## Playable controls and storage

Select **Play vs Bot → Adaptive AI - learn from my fights**. The introduction explains sampled actions, loss-only updates and fresh-session behavior. **Start new adaptive session** launches the pinned local Python environment without opening a terminal, waits for readiness and automatically enters Arena. Missing files, startup timeout and runtime connection errors are displayed. This targets the configured Windows research PC, rather than a standalone distribution with embedded Python.

**R** restarts within the current session, retaining its current weights. Restarting an unfinished fight aborts it without a result or update. After knockout, R begins another fight with the latest committed version. **End session / menu** or **Esc** returns to the menu and closes the owned trainer, retaining artifacts. **Open saved results** opens the session directory. Starting another session creates a new unique directory and resets to the frozen source. Resume after process restart restores a selected committed model into a new folder. Unfinished matches are never reconnected or replayed.

The HUD shows model version, successful update count, most recent update sample count, AI wins/losses/double knockouts and AI wins among up to ten recent completed fights. Double knockouts count as a win for both. Recent outcomes are descriptive, particularly with fewer than ten matches; they are not evidence of causal improvement. Do not mix frozen deterministic, adaptive sampled and synthetic fixture results in one win rate.

Storage: `Application.persistentDataPath/PlayerAdaptation/<UTC timestamp>-<unique suffix>/`.

- `session.json`: summary counters and last saved status.
- `unity.jsonl`: exact decision observations, actions and reward deltas.
- `trainer/rollouts.jsonl`: sampled actions, log probabilities, values, transitions, outcomes and updates.
- `trainer/version-NNNN/`: checkpoint, ONNX, update metrics and commit marker.
- `trainer-stdout.log`, `trainer-stderr.log`: owned process logs.

The server allows untimed inter-round waits rather than disconnecting after 120 seconds of inactivity. Between-fight optimization currently runs synchronously and may briefly pause rendering. No mid-fight optimization occurs.

## Validation history

Seven Python tests pass: raw/environment action scaling and old-probability recomputation; unchanged weights during collection/wins; abort/double-knockout/insufficient-data/duplicate gates; invalid observations/ticks/outcomes; completed-loss update/export and frozen normalization; export rollback/quarantine; terminal/GAE boundaries and real loopback transport.

The first native fixture's shell-launched server was unreachable from Unity. The failed report was retained; launching the owned Python process from Unity resolved this. Fixture `20261207-172412` then completed 322 decisions and one copied-policy update. Final fixture `20261207-172829` additionally restarted the round, received five version-1 decisions and aborted without a second update. These fixtures used immobilized fighters, inflated health and an injected low-health terminal condition followed by a real combat knockout. They are software fixtures, not human research or strength evaluations.

Independent trace review found exact agreement across **12,753 observation values / 327 decisions**. Raw scaling, environment actions, right-start physical reflection, reward/transition alignment, terminal accounting, committed hashes and initial reward/command reset boundaries passed. This live fixture exercises right-start reflection; the existing interface suite separately passed **52 checks / 58,798 assertions**, including mirrored mappings. Original checkpoint and frozen ONNX hashes remained unchanged. Existing modified scripts were backed up, and installed sources matched the workspace.

Evidence in the Codex working folder: `outputs/adaptive-unity-check-03`, `outputs/adaptive-live-rematch-review.json`, `outputs/adaptive-live-interface-check.json`. Editor and player compilation passed. After adding menu/session controls and removing the idle timeout, Editor/player compilation and all seven Python tests passed again; the actual Unity menu, explanation, trainer startup, Arena load and live HUD were inspected. Human learning outcomes are recorded separately under PlayerAdaptation.

The first live session `20261207-173617-d0437308` recorded one AI loss and committed version 1 from 2,493 transitions. The checkpoint/ONNX commit hashes were verified, original model hashes remained unchanged, and the session subsequently ended with artifacts retained and no reported error. This establishes that the real session reached its loss/update path, not that version 1 is stronger. Audit: `outputs/adaptive-session-review.json`.


## Saved model resume — 7 December 2026

In **Play vs Bot → Adaptive AI**, arrows select a saved session's latest committed model. The newest saved session is selected initially. **Resume selected saved AI** restores its actor, critic, frozen normalization, optimizer state and version counter. **Start new adaptive session** still resets to the original baseline. The parent files are immutable; continuation outputs go into a new unique PlayerAdaptation folder. The next update advances the restored version (for example 14 → 15).

Before listening, Python checks COMMITTED.json, checkpoint/ONNX hashes, update settings/version, source/schema/reflection provenance, strict tensor shapes, checkpoint version and restored actor identity. Invalid or incomplete saves fail visibly; they never silently fall back to baseline. Unity restores counters and the recent-result window from the session owning the selected checkpoint, checking that its summary version matches. Newly written summaries include the recent window explicitly; legacy summaries reconstruct it from completed outcomes.

This is model/optimizer continuation rather than byte-for-byte process restoration. Each launch uses a new recorded random seed. Prior rollout batches, including any unoptimized completed wins, are not replayed; only newly collected completed matches are eligible for the next update. The parent folder link and source checkpoint hash are recorded in the new trainer log; the summary also records resumeFrom. A session without a newly committed model is not a new selectable checkpoint; selecting an older committed model restores that model's owning-session summary, not later uncommitted activity.

Verification: all nine Python tests pass, including exact actor/critic/optimizer restoration, next-version update, immutable parent files, and rejection of missing markers/tampered checkpoints. Editor and player compilation passed. An isolated synthetic fixture restored the real version 14 exactly, collected 256 artificial transitions and published version 15 only under outputs/adaptive-resume-v14-fixture; this is not a human research result. Native Unity selection and launch restored version 14 with 6 AI wins / 14 losses and 4 wins in the last ten. The user then supplied input in the resumed arena, so the active session was left under their control. Evidence: outputs/adaptive-resume-review.json and outputs/adaptive-resume-v14-fixture/review.json.

## Statistics sidebar layout

Adaptive match statistics now occupy a dedicated right-hand sidebar rather than a bottom overlay. The arena camera reserves a separate viewport and adjusts its orthographic size to preserve the original visible world extents; resizing recalculates the layout. The original camera rectangle and size are restored when the session closes. No observation, action, reward or training setting changes are involved. The player aim continues to use the arena camera's ScreenToWorldPoint conversion. Editor/player compilation passed. The native preview showed the complete lower arena border clear of the panel; background repaint/help-text refinements address artifacts found in that preview.

### Combat HUD width correction

The health HUD and round-result panel now use the same available combat width as the arena camera, excluding ArenaAdaptiveSession.SidebarWidth. This moves the opponent health bar and heal/dodge row entirely to the left of the sidebar and centers the duel title and round result over the combat area. The shared constant prevents the HUD and camera reservations drifting apart. Editor/player compilation passed; non-adaptive matches retain their full-width HUD. Rewards, models and input mappings are unchanged.


Project organization follow-up: playable AI is now under Scripts/AI, menu/dashboard under Scripts/UI, and research tooling under Scripts/Research. Python lives in training/adaptive_bridge.py; historical folder names in earlier validation notes describe their original locations. See PROJECT_CLEANUP.md.
