# Attack-cue continuation to five million steps

## Question and fixed protocol

The saved two-million-step attack-cue policy won 131/200 (65.5%) baseline validation matches with seed 2027, then 123/200 (61.5%) on previously unseen paired starts with seed 710321. It faced the opponent reliably but still missed many swings through poor spacing. The next budget experiment resumes that specific candidate to **5,000,000 total trainer steps**, with 16 arenas and no reward or gameplay changes.

Source run: `20261202-214601-28910364`. Preserved final ONNX SHA256: `75a05fbbc78d6e5cca015e05899cbd4e314f8d8cb12cae0786068cc1c4b302a0`. The actual saved trainer step is 2,000,069; approximately three million additional steps are required. The source run and earlier references remain unchanged.

Keep the 39 player-visible inputs, world frame, explicit turn-rate controls, varied starts, rewards, normalized 256×2 PPO network, batch 1024, buffer 20480, gamma .999, horizon 512, 30-second training rounds and historical-opponent schedule unchanged. Save every 125k and retain the latest five checkpoints. No demonstrations or scripted training opponents are introduced.

The final export is selected before seeing results. Evaluate it without learning in 200 deterministic baseline matches with validation seed 2027, then 200 matches with fresh seed **910327**, reserved before training. Each set contains 100 paired arrangements with sides swapped, 16 evaluation arenas, a 60-second cap and attack/dodge traces. Run both evaluations regardless of the validation score. Keep the two results separate. Primary outcome is baseline wins; inspect damage, remaining health, hit rate and out-of-range misses for possible regression.

## Restart and inference limits

`--resume` restores weights, normalization, optimizer and global step from a separately copied directory. All checkpoint-manager paths are relocated so pruning touches only copies. SHA256s record the original files. In-memory historical opponents, partial rollouts and RNG state rebuild. Linear learning-rate and entropy schedules are evaluated against the extended five-million horizon. This is not uninterrupted five-million-step training and cannot isolate elapsed training time from restart effects.

This is one continued training seed, not proof of optimality or guaranteed 90% mastery. Fresh starts test the same start distribution and baseline opponent, not new opponents or human adaptation. Preserve the two-million-step candidate if the continuation regresses. Do not select an intermediate checkpoint after inspecting scores. No run beyond five million is authorized by this protocol.

## Verification

Editor and player C# compilation passed. All 31 bridge/audit tests passed, including an expanded copy-and-resume fixture for the two-million to five-million chain, model/schema matching, unchanged trainer configuration except horizon, checkpoint-copy equality and pruning-path relocation. Combat and observation code are unchanged. The reserved fresh seed was absent from all earlier evaluation protocols before this run began.

## Results

The run completed without reported errors. The preselected final export improved the matched validation score by **19 percentage points**. The separately reserved fresh-start test reached **90% observed wins**. The two sets remain separate; this is not evidence that the underlying win probability is reliably at least 90%.

| Measure | 2M validation (2027) | 5M validation (2027) | 5M fresh starts (910327) |
|---|---:|---:|---:|
| Wins / 200 | 131 (65.5%) | 169 (84.5%) | 180 (90.0%) |
| Left / right wins out of 100 each | 64 / 67 | 87 / 82 | 96 / 84 |
| Mean damage dealt | 183.575 | 181.750 | 181.975 |
| Mean damage taken | 76.725 | 71.750 | 74.500 |
| Mean remaining HP | 23.275 | 55.325 | 54.950 |
| Mean HP healed | 0 | 27.075 | 29.450 |
| Mean duration (seconds) | 19.353 | 28.628 | 28.085 |
| Accepted dodges / attacks blocked | 22 / 18 | 2201 / 1111 | 2134 / 1069 |
| Hits / accepted swings | 1297 / 4713 | 2226 / 8593 | 2188 / 8334 |
| Hit percentage | 27.52% | 25.90% | 26.25% |
| Range-only misses (% of accepted swings) | 62.19% | 59.06% | 57.42% |
| Away command ticks | 90.90% | 36.58% | 35.61% |
| Near-wall ticks | 91.61% | 49.84% | 49.28% |
| Timeouts / double knockouts | 0 / 0 | 0 / 0 | 0 / 0 |

Bootstrap resampling uses 100 paired arrangements (20,000 resamples), preserving side-swapped dependence. Validation win-rate 95% interval: 78.5–89.5%; fresh-start interval: 85.5–94.0%. Matched validation difference from 2M: +19.0 points, interval +8.5 to +29.5 points. These intervals address scenario sampling, not training-seed uncertainty. The previous 2M fresh test (61.5%, seed 710321) used different arrangements and is not a matched comparison.

The improvement is associated with more dodging/healing and less wall retreat, while hit efficiency remains weak. This does not isolate a causal mechanism. A reward change to maximize facing or hits alone would discard evidence that survival behaviour matters. Retain 5M as the leading saved candidate, alongside all references. A new predeclared replication is needed before claiming consistent 90% mastery; no further run was automatically started.

### Audit and saved conclusion

The audit reconciled both 200-match traces, damage and dodge counters, exact final-model hashes, matched validation geometry, fresh geometry/seed separation from all 90 prior evaluation records, reward ledgers, restored step and unchanged parent hashes. Combat and observation code were unchanged. The full reviewed conclusion below is also saved on the selected dashboard run and embedded in the exported master notebook.

Five-million-step attack-cue continuation reviewed (run 20261202-223014-e29d74fa). The isolated resume restored step 2,000,069 and saved final step 5,000,494. It collected 3,044 completed self-play episodes in 63.51 minutes across 16 arenas. New reported throughput was 787.2 steps/s, excluding inherited steps. All 12 original parent checkpoint files are unchanged. Final ONNX SHA256: d97c473b2c5076b982d659086029f641656f13bf3c576020aac1bbbf85a93f8b.

The preselected final model won 169/200 validation matches (84.5%, seed2027; 87/100 on left,82/100 on right), versus the preserved 2M model's 131/200 (65.5%) on exactly the same arrangements. Difference +19 percentage points; paired-scenario bootstrap 95% interval +8.5 to +29.5 points. This interval covers scenario variation, not training randomness. Mean damage dealt181.75, taken71.75, remaining HP55.325, opponent HP6.5; duration28.628s. No timeouts or double knockouts.

The separately predeclared fresh-start test (seed910327, eval-20261202-233726-651a9781) won 180/200 (90.0%; left96/100,right84/100), with20 losses and no timeouts/double knockouts. Pair-cluster bootstrap95% interval85.5-94.0%. Mean damage181.975,taken74.5,remaining HP54.95,opponent HP6.025,duration28.085s. All100 paired arrangements and their scenario seeds were disjoint from90 prior evaluation records. Same frozen final hash,deterministic actions,39 visible inputs,16 arenas,and unchanged baseline/combat/timing. Learning was OFF throughout both tests. Seed2027 evaluation: eval-20261202-233504-cd9daea8.

Behaviour changed substantially. On validation,away movement commands fell from90.90% to36.58% of ticks and near-wall occupancy from91.61% to49.84%; on fresh starts these were35.61% and49.28%. The 5M model accepted2201/2134 dodges and blocked1111/1069 attacks (validation/fresh), versus22 dodges and18 blocks for2M validation. It healed5415/5890 HP across200 matches (27.075/29.45 per match),versus no healing in2M validation. These are associations with improved survival,not a causal ablation proving which behaviour produced the win gain. Aggregate healing/taken/end-HP ledgers reconcile.

Attack efficiency did not improve: validation2226 hits/8593 accepted swings=25.90%,fresh2188/8334=26.25%,versus2M validation27.52%. Range-only misses remain59.06%/57.42% of accepted swings. Facing within the measured threshold fell from94.37% of ticks to70.56%/66.13%,while wins improved. Thus facing percentage and raw hit rate alone are poor objectives; dodging,healing and staying alive matter. More swings and longer fights produced roughly the same total damage per match; opponent healing allows damage above100. Held command-tick percentages are not accepted action counts; reactive dodge labels indicate timing coincidence,not demonstrated intent. Ticks are correlated and are not independent samples.

Conclusion: keep this5M final as the current leading saved candidate and preserve the2M/legacy references. The fresh set reaches the observed90% target,but validation84.5% and the fresh confidence interval do not establish consistent >=90% performance. The prior2M unseen-start score123/200 on seed710321 used different arrangements; it is historical context,not a paired comparison. Both fresh seeds are now inspected evidence and cannot be called untouched future tests. No intermediate checkpoint was selected after seeing scores,and no extra training was launched.

Limits: one continued training seed with the same baseline/start distribution. Weights,normalization,optimizer/global step were restored; historical-opponent memory,partial rollouts and RNG state rebuilt,and linear LR/entropy schedules reopened for the extended5M horizon. This is not uninterrupted5M training or proof that extra time alone caused improvement. It does not establish optimal rewards/algorithm,robust90% mastery,new-opponent generalization or human adaptation. Retain all failures and original data. Next research should confirm robustness with a separately predeclared replication rather than assume this one90% set proves completion.


## Final delivery checks

The updated master notebook was validated and all 16 analysis cells executed successfully. It contains 41 runs, both new 200-match evaluations, the exact dashboard conclusion, resume provenance, the unchanged 2M notes and prior passed/failed interface checks. All four changed source files match the live installation. The reviewed diff and SHA256 manifest are saved with the result audit. Git whitespace checking passed (existing line-ending conversion notices only). No commit or push was performed.
