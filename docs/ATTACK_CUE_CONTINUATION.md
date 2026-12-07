# Matched attack-cue continuations to two million steps

## Decision and hypothesis

The 500k-step screen produced zero wins in 200 deterministic baseline matches for both candidates. The 39-input candidate dealt 41.775 HP per match versus 6.75 for the 35-input control and hit more often, but still retreated and missed frequently. This motivates testing a larger equal budget without changing rewards. It does not establish that training longer will succeed.

Resume each candidate to **2,000,000 total trainer steps**, not two million additional steps. Keep 16 arenas, seed 4113, player-visible observations, world frame, turn-rate actions, starts, rewards, PPO coefficients and the historical opponent schedule unchanged. The final checkpoints are selected for evaluation before seeing their performance. No demonstrations or scripted opponents are used in training.

## What continuation restores

New independent run directories copy the completed parent's PyTorch/ONNX checkpoints and checkpoint-manager metadata. All manager paths are relocated and validated to remain under the new directory, so checkpoint pruning cannot delete original models. Source and copied files are checked by SHA256. `resume.json` records provenance and is included in master-notebook exports.

The pinned trainer's `--resume` restores model weights, observation normalization, optimizer state and global step. The original control checkpoint actually ended at step 504395; this small overshoot is retained. The other candidate uses its own actual saved step. The target remains two million.

This is **not an uninterrupted two-million-step run**. Partial rollouts, random-generator state and in-memory historical policies are not persisted by this trainer; histories rebuild after restart. Linear learning-rate and entropy schedules are evaluated against the new two-million horizon, reopening their remaining budgets. Both continuations receive the same restart treatment. Avoid attributing outcomes solely to time spent training or interpreting same seed as identical weights across input dimensions.

## Frozen evaluation

For each preselected final export, run 200 deterministic baseline matches, validation seed 2027, 100 varied paired starts with sides swapped, 16 isolated arenas, 60-second evaluation cap, traced attacks and dodge diagnostics. No learning occurs during evaluation. Wins are primary; inspect damage, remaining health, hit rate, aim/range misses and movement for failure modes. Compare against both 500k parents and the separately preserved 63.5% reference.

One training seed and reused validation scenarios provide screening evidence. A paired scenario bootstrap describes those scenarios conditional on trained policies, not training-seed uncertainty or held-out mastery. Neither candidate is promoted in advance.

## Verification

Editor and player C# compilation passed. All 31 Python bridge/audit tests passed. New coverage checks matched extended configurations, rejection of incompatible sources/settings, checkpoint-copy equality, preserved step semantics and relocation of checkpoint-pruning paths. Combat and observation code are unchanged from the 51-case, 55,596-assertion interface check recorded in the preceding screen.

## Results

Matched two-million-step attack-cue continuations, 2026-12-02. Both runs completed successfully with16 arenas and unchanged rewards,PPO coefficients,starts,world frame and turn-rate controls. Control20261202-212432-aa86d237 resumed from20261202-205024-ed39be79 at actual step504395; cues20261202-214601-28910364 resumed from20261202-205738-2b01c968 at step500223. Each targeted2M TOTAL steps,approximately1.5M additional. Optimizer,weights,normalization and step were restored via --resume in separately copied directories. In-memory history,partial rollouts and RNG state rebuild; linear learning-rate/entropy schedules use the extended horizon. This is not uninterrupted2M training or an experiment isolating only elapsed time. No demonstrations or scripted training opponents.

Both preselected FINAL exports completed200 deterministic Baseline Bot matches,seed2027,100 identical varied paired starts with sides swapped,16 isolated arenas,no learning,traced attacks/dodges. Control eval-20261202-221405-297ed6c2:0 wins,200 losses,no timeout/doubleKO;mean damage0,HP0,baseline HP100,duration12.122s.0 hits/1287 accepted swings;1173 wrong-aim-only misses. Facing2.76% of ticks,away movement input61.80%,heal command58.73%.76 accepted dodges,0 coincident with an imminent valid incoming strike,4 invulnerability blocks. Longer training did not rescue this control;it became less effective than its500k parent,which dealt6.75 HP per match.

Cue final:131 wins,69 losses=65.5%,no timeout/doubleKO;mean damage183.575,HP23.275,baseline HP15.925,duration19.353s.1297 hits/4713 accepted swings=27.52%.2931 range-only misses,188 wrong-aim-only misses,203 wrong aim plus range,9 invulnerability blocks by the enemy,22 own-dodge cancellations,63 knockout cancellations. Facing94.37% of ticks,away movement input90.90%,near wall91.61%.22 accepted dodges,19 coincident with an imminent valid incoming strike,18 invulnerability blocks;no accepted healing. Command shares are held choices,not accepted events. Reactive-dodge labels describe timing coincidence,not intent;movement can evade without a block. Remaining health does not equal100 minus damage because healing is possible.

Compared with its500k parent,the cue candidate improved from0/200 wins and41.775 damage to131/200 and183.575. The control stayed at0/200. Within the matched2M comparison,the observed win advantage is65.5 percentage points;paired-scenario bootstrap95% interval58.5 to72.5 points. This interval covers scenario variation conditional on these two trained policies,not training-seed uncertainty,initialization or generality. This is one training seed and a reused validation set. It supports the attack-cue representation in this experiment,but does not prove a universally optimal model or90% mastery. Neither improvement in precisely timed dodging nor cues alone is established as the sole causal mechanism.

The separately preserved63.5% reference remains unchanged (20261202-172002-5e3db767/ArenaDuel-149630.onnx,SHA2568f824f4eed41efd6e4409803d163b7755a90ca39a7f743a0051be1d08ce34bdc).65.5% is only four additional wins on the reused200 scenarios;do not claim a reliable improvement over that older reference from this result alone. Preserve both. The new cue final is promising for further validation,not a replacement certified to meet the90% goal. Suggested next research step:freeze it and evaluate unseen paired starts,then replicate the observation comparison across training seeds before claiming general superiority. No further training or overnight run was launched.

Verification:31 Python bridge/audit tests and editor/player C# compilation passed. Actual resume logs match both saved step counts with no partial module-load warnings. Both final ONNX input shapes are correct,35 vs39. Original checkpoint SHA256s,episode reward ledgers,matched scenarios,trace damage/hits/accepted swings,and frozen evaluation hashes audited. All24 original parent model files remain unchanged;checkpoint pruning affected only copies.961 completed continuation episodes recorded for control,1727 for cues;partial/reset episodes are omitted. Control continuation took1202.516s;cue continuation1497.61s. Throughput displayed/exported by Unity now subtracts inherited steps;old raw bridge status divides total steps by new elapsed time and is not a valid new-step throughput measure. All earlier results,notes and failed checks retained.

