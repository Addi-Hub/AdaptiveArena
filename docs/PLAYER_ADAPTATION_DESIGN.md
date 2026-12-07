# Human-match audit and proposed loss-triggered adaptation

Audit date: 7 December 2026. **Design only: no weights changed and no adaptive gameplay mode installed.** The current frozen opponent remains available unchanged. Preserve all original experiments, policies, recordings and the 3 December research snapshots.

## What the actual recording contains

Read-only audit: `training/audit_human_matches.py`; full results: workspace `outputs/human-adaptation-data-audit.json`. The retained cohort has one completed human win/AI loss and one aborted restart/exit. The completed match has 3,244 state frames, 195 accepted-action/combat events and 64.860 simulated seconds. Neither stream has observed state-time gaps. Both matches' event counters and HP/damage/healing ledgers reconcile.

The completed match ended human HP 65, AI HP 0. Human damage dealt/taken/healed: 130/135/100. AI damage dealt/taken/healed: 135/130/30. The AI accepted 68 light attacks, 27 heavy attacks, 19 dodges and two heal starts; it landed six hits and blocked seven strikes during invulnerability. These describe one fight, not a population skill estimate. The aborted 0.52-second match must not trigger learning or count in completed-match win rates.

Source run `20261202-223014-e29d74fa`; frozen model SHA256 `d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b`; mapping `reflect-right-start-v1`. This is a legitimate completed-loss trigger, **not an immediately usable PPO rollout**.

The original trainable `ArenaDuel/checkpoint.pt` is available and loaded read-only: global step 5,000,494; actor, critic and 39-value observation normalization are present. File SHA256 `113ac16a6d1daa8012accc048e948c9c3910eb923fb4ad17128443713802187e`. The corresponding audit is `outputs/human-adaptation-checkpoint-audit.json`. Future adaptation initializes an independent copy; this step did not copy over or modify a live policy.

## Why the existing logs cannot simply be trained with PPO

They contain post-tick positions, velocities, facing, HP, charges and binary combat flags, plus accepted actions and resolved combat events. They do not contain the exact 39 decision-time inputs (notably visible attack identity/progress), every requested idle/rejected action, raw continuous samples before physical clamping/reflection, action masks, behaviour probabilities, value predictions, explicit transition boundaries or per-transition reward ledgers. Reconstructing from approximate post-tick snapshots would introduce observation/action timing errors and omit commands.

The policy acted deterministically. Treating its chosen means/argmax actions as samples from the stochastic training policy would not produce ordinary on-policy PPO data, even if probabilities were evaluated afterwards. The ONNX export is an inference artifact, not a replacement for the trainable actor/critic checkpoint. PPO's current-policy rollout requirement is explained in [OpenAI Spinning Up](https://spinningup.openai.com/en/latest/algorithms/ppo.html); its sampling/update objective is described in the [original PPO paper](https://arxiv.org/abs/1707.06347).

**Do not retrofit fictitious probabilities, copy human actions as demonstrations, convert state rows into fake transitions, replay a deterministic human action script as a responsive opponent, or rerun self-play under the name of player adaptation.** Keep the old fight for analysis and regression evidence. Future adaptive fights need a new validated collection path.

## Selected method to implement next: live on-policy PPO fine-tuning

Create a separate opt-in **Adaptive AI** mode, initially copied from the exact final trainable actor/critic checkpoint with its observation normalization. Keep **Frozen AI** deterministic and untouched for comparison. No self-play or scripted training opponent is used after this initialization. The human is the live opponent; updates optimize the AI's own actions and rewards, not imitation of the human.

Use a Python actor/critic connected to the Unity observation/action interface. It samples the actual hybrid action and records log probabilities and value estimates at the same decision. Do not have a second independent Unity sampler choose a different action. Unity applies the unchanged world/turn adapter and fixed-per-round reflection. The Python side must see the exact reflected 39-vector that generated the decision; log raw policy-frame samples and physical applied commands separately. Deterministic reference play and stochastic adaptive play must be labelled separately: the latter may initially perform differently and is not certified by the 91.4% deterministic benchmark.

**Collection is not optimization.** Hold actor/critic weights and normalization fixed for the entire human match. Disable standard trainer automatic buffer updates and self-play globally in this mode. Stream transitions to disk in chunks; untimed fights must not require holding an unbounded in-memory trajectory. A time-horizon chunk is a bootstrap boundary, not a match termination or permission to optimize.

### Required decision/transition record

| Field | Required interpretation |
|---|---|
| Identity | Run, match, policy-version ID, checkpoint hashes, decision index and physics tick |
| Observation | Exact pre-action 39-vector in the policy frame; normalization version; five-choice mask |
| Chosen action | Raw sampled continuous values and discrete choice, including idle/rejected requests |
| Applied command | Clamped/reflected movement and signed turn plus accepted/rejected combat outcome; diagnostic only for reconstructing physical execution |
| Behaviour distribution | Joint action log probability, value estimate and sampler seed/version from the actor that actually chose the action |
| Reward | Per-transition terminal/damage/dodge/facing/approach components and total, accumulated until the next decision; no extra rewards invented for logging |
| Next boundary | Next decision ID/observation, natural terminal flag or explicit truncation, and bootstrap value where appropriate |
| Outcome | Completed AI win/loss/double knockout, abort or recording failure, linked to the final transition |

A final hit's shaping and outcome rewards must both reach the last transition. Natural knockout bootstraps to zero; horizon chunks bootstrap from the next-state value. Restart, quit, connection loss and recording error do not become defeats and do not authorize an update. Discard incomplete matches from the first adaptation experiment rather than fabricate terminal labels.

### Update gate and data lifecycle

1. Record every human fight. AI wins and double knockouts do not trigger optimization. No updates occur mid-fight.
2. On a completed AI loss, pause the rematch and validate the rollout: one policy/normalization version, contiguous transitions, finite values, correct probabilities/rewards and consistent terminal outcome.
3. Use completed matches collected under that **same current policy version**, including wins/double knockouts collected since the previous update. A loss triggers the update; it is not a rule to retain only negative outcomes. Show the exact match IDs used. This reduces loss-only selection, but a loss-triggered stopping rule and a changing human still create selection/nonstationarity concerns; do not call the gated procedure unbiased.
4. Require at least 256 valid transitions for an initial optimization attempt. If insufficient, show 'not enough data', keep the model unchanged and retain current-version valid data for the next eligible loss. One match cannot guarantee a useful update.
5. Perform one small bounded PPO update on the frozen rollout batch. After a successful version change, never reuse that batch as fresh on-policy experience. Preserve all raw records for reporting; do not delete them.
6. Save a new actor/critic/optimizer checkpoint and ONNX export under a new adaptation version. Technical checks validate shape, finite outputs and successful save/load; there is **no scripted-baseline performance gate**. Atomically switch the adaptive version only between rounds. On technical failure, retain the previous version and report the failure; never overwrite the reference.
7. Offer the rematch and record that version's identity. No promise of improvement after an individual update.

### Initial experimental update settings (proposals, not tested optima)

| Setting | Proposal and reason |
|---|---|
| Network / observation contract | Same 256x2 MLP, 39 observations and mirrored world/turn adapter; retain learned representation |
| Trainable initialization | Exact final PyTorch actor and critic plus trained normalization; keep a hashed independent copy |
| Normalization | Freeze initial statistics during this first adaptation experiment; avoid changing input meanings while comparing small updates |
| Optimizer | New adaptation optimizer with an explicit constant learning rate; do not inherit an exhausted 5M linear schedule silently |
| Learning rate | 0.00001, constant; conservative starting hypothesis for very limited human data |
| PPO clip | 0.1; smaller update incentive than baseline 0.2, not a hard guarantee on policy change |
| Epochs / minibatch | One pass; up to 128 samples per minibatch; explicitly process the actual available samples |
| Discount / GAE / chunk horizon | 0.999 / 0.95 / 512 decisions; preserve initial temporal scale, with correct terminal/chunk bootstrapping |
| Entropy coefficient | 0.001; stochastic sampling remains enabled; exploration/strength tradeoff must be measured |
| Gradient norm / observed KL stop | 0.5 / target 0.01; diagnostic update bounds, not a guarantee of higher win rate |
| Reward coefficients | Retain baseline terminal, actual damage, dodge and bounded facing/approach values; no human-match timeout or simultaneous reward redesign |
| Data volume | At least 256 current-version transitions; report effective minibatches, losses, KL, clip fraction and samples actually used |

This changes collection and update scheduling, so standard ML-Agents self-play CLI invocation is insufficient. Integration must support per-match gating; automatic training on buffer fill would violate the requirement. Small-data PPO is a testable first method, not proven best. An off-policy algorithm would require another validated actor/critic/replay design and is not an immediate drop-in replacement for the frozen PPO policy.

## Validation before changing any player-facing weights

Verify exact Unity-to-Python 39-input equality, correct sampler-to-applied-action mapping (both starting sides), old log-probability recomputation, normalization identity, per-transition reward accounting, last-hit/terminal delivery, chunk bootstrapping, no weight changes during a round, and no updates on a win/double knockout/abort/error. Check that the first eligible loss causes exactly one bounded update and that duplicate completion messages cannot update twice. Test model-version loading on restart/rematch, failed-export rollback and preservation of original checkpoint hashes. Use isolated synthetic fixtures for these software checks; they are tests, not demonstrations or adaptation-training matches.

## Measurement and reporting

Log every human result and checkpoint lineage; samples/update, elapsed training time, reward components, policy/value losses, entropy, KL/clip fraction, model hash before/after, update reason, and all skipped/failed updates. Report human and AI wins, damage, HP, healing/dodges and the rolling last-ten completed-match record. More than 50% means at least six AI wins in ten; report double knockouts separately. The human also improves, successive matches are correlated and policy versions change, so the rolling record is descriptive, not proof of causal adaptation. Never silently mix frozen deterministic and adaptive stochastic results in one win rate.

## Completed in this step

Audited actual recordings, identified missing learning fields, added a reusable read-only audit and tests, checked availability/provenance of trainable weights, and specified the update method and validation gates. No live recorder change, trainer launch, new self-play, baseline reevaluation, imitation learning or model update was made.

Six audit tests passed: a consistent completed loss is a trigger but never retroactively PPO-ready; restart/abort and double-knockout outcomes cannot trigger; corrupted event totals, wrong checkpoint provenance and missing streams are rejected. The actual two-match audit completed without errors. These tests validate the audit only, not the unimplemented adaptation trainer.

## Experimental connection follow-up

A separate prototype now implements the loopback transport, sampled actor/critic collection, loss-gated PPO update and versioned checkpoint/ONNX export. Seven isolated tests pass and the Unity transport compiles for Editor/player. See [implemented scope and remaining live integration](ADAPTIVE_CONNECTION.md). It is not enabled in the live game, and no existing human fight has changed weights. Exact live observation/reward timing and a full Unity round remain to be validated before enabling adaptive play.

### Live integration follow-up — 7 December 2026

The exact live observation/reward transport and a full isolated Unity round are now validated: 322 decisions, one copied-policy loss update, five version-1 rematch decisions, and an abort without a further update. All 12,753 transmitted observation values matched; the existing 52 interface checks and Editor/player compilation passed. The fixture uses artificial combat conditions and provides software evidence only. Frozen source models remain unchanged; human adaptation is not enabled in the normal menu. See the latest validation section in [ADAPTIVE_CONNECTION.md](ADAPTIVE_CONNECTION.md) for evidence, limitations and remaining session controls.

### Opt-in playable sessions — 7 December 2026

The menu now offers **Play vs Bot → Adaptive AI**, with automatic local trainer launch, new-session controls, saved results access and live policy/update/recent-result statistics. R restarts within the current session; Esc ends it and retains artifacts. Each new session starts from the original validated checkpoint. Resume of a closed adaptive session and evidence of improved human performance remain outstanding. See [playable controls and storage](ADAPTIVE_CONNECTION.md#playable-controls-and-storage). This status supersedes the earlier notes that human adaptation was not enabled.


### Saved-model continuation implemented

The Adaptive AI menu now selects and resumes committed models with actor/critic, normalization, optimizer and version preserved, into a separate continuation folder. Nine Python checks, Editor/player compilation and native version-14 startup passed. New random seeds and fresh on-policy collection are explicit; unfinished matches and old rollout buffers are not resumed. See [saved model resume](ADAPTIVE_CONNECTION.md#saved-model-resume--7-december-2026). This supersedes earlier pending-resume status.


Project organization follow-up: playable AI is now under Scripts/AI, menu/dashboard under Scripts/UI, and research tooling under Scripts/Research. Python lives in training/adaptive_bridge.py; historical folder names in earlier validation notes describe their original locations. See PROJECT_CLEANUP.md.
