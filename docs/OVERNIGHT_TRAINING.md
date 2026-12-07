# Overnight PPO self-play: research and selected setup

Research date: 30 November 2026. Profile: `overnight-ppo-v1`.

This is the best-supported candidate selected for this project and PC today, not an experimentally established optimum. Prior 500k/2M runs were exploratory and do not show that longer training cannot work. This run changes several settings jointly. It tests a proposed working configuration; it is not an ablation identifying the best value of each parameter.

## Comparable work and evidence quality

| Source | Relevant evidence | How it informs this setup / limits |
|---|---|---|
| [Unity ML-Agents configuration guidance](https://unity-technologies.github.io/ml-agents/Training-Configuration-File/) | Explains PPO batch/buffer, rollout horizon, discounting, entropy and the self-play stability/diversity tradeoff. | Main reference for parameter meanings. Guidance is not proof of optimal values; the generated configuration is checked against our pinned Python 1.1.0 trainer. |
| [Self-Play RL Dodger](https://github.com/avbiswas/shadow-rogue-self-play) | Public Unity 2D duel: PPO, 512x3 MLP, LR .0002, batch/buffer 2048/20480, horizon 256, historical pool 10 and 50% latest opponents. | Closest inspected 2D action-game implementation. Projectile combat and discrete controls differ from our melee/hybrid controls; reported settings are not a controlled benchmark. Select a smaller 256x2 network and batch 1024 for this CPU. |
| [NeuroStrike](https://github.com/kseto06/NeuroStrike) | Unity martial-arts sparring author reports 24 parallel environments and about 81.35M timesteps. | Strong thematic match and evidence that very long budgets are plausible. Different animations, action space and objectives; the reported convergence is not an independent replication or a required budget for our game. |
| [Erdész & Troll, 2025, Making the boss smarter](https://doi.org/10.33039/ami.2025.10.017) | Unity combat study uses PPO and historical self-play, with 20k snapshots, 150k team changes and pool 10. | Supports testing slower opponent turnover. The text and parameter table disagree about entropy values; do not copy them as a definitive recipe. Its human-guided alternative is excluded by this project's pure-self-play requirement. |
| [Unity release-22 SoccerTwos configuration](https://github.com/Unity-Technologies/ml-agents/blob/release_22/config/poca/SoccerTwos.yaml) | Official adversarial example uses a 50M budget and historical policies. | Budget context only: this is MA-POCA with team cooperation, not a PPO combat benchmark. No claim that its architecture or budget transfers directly. |
| [Schulman et al., PPO, 2017](https://arxiv.org/abs/1707.06347) | Defines the clipped surrogate and minibatch on-policy optimization. | Supports PPO as a practical baseline; does not establish PPO beats every alternative on Adaptive Arena. PPO is already integrated and handles our hybrid actions without adding a new trainer. |

## Exact selected preset

| Component | Choice | Reasoning |
|---|---|---|
| Training | Fresh PPO, seed 4107, 20,000,000 total collected steps | Substantially more exploration; avoids initializing from the weak policy. No demonstration, human data or scripted bot is used for training. |
| Arenas | 16 isolated local 2D scenes / 32 fighters | This count already gave good measured throughput on this PC. Only the learning side contributes training data at a given time; the budget is shared, not per arena. |
| Device | CPU, four PyTorch intra-op threads, one inter-op thread | Installed torch is CPU-only. Keep the known compatible environment rather than changing CUDA overnight. Four compute threads leave resources for Unity. This is a practical assumption, not a CPU-vs-GPU benchmark. |
| Network | Normalized structured observations, MLP 256 units x 2 layers | Increase capacity over 64x2 while remaining smaller than the comparable projectile game's 512x3. No recurrent memory: visible state is rich, but omitted timing/recovery details may still limit a memoryless model. |
| Batch / buffer | 1,024 / 20,480 | Twenty minibatches per PPO epoch, data from multiple arenas. Larger collections may reduce update noise; they also reduce update frequency. Not a guaranteed improvement. |
| Optimization | LR .0002 linear; beta .005 linear; epsilon .2 constant; lambda .95; 3 epochs | Moderate initial learning rate, exploration decays over the whole run, fixed clip threshold. Conventional candidate settings, not measured optima. |
| Discount gamma | .999 per decision | At 50 decisions/s, the approximate 1/(1-gamma) timescale is 20 seconds. Previously .99 meant about 2 seconds. |
| Rollout horizon | 512 decisions / 10.24 simulated seconds | Longer within-agent experience before value bootstrapping. This is not a full-episode requirement and does not guarantee successful long-term credit assignment. |
| Round cap | 30 simulated seconds | More opportunity for approach, combat and healing than 15s. Timeouts still give both a loss. |
| Rewards | Win +1, loss -1, timeout -1 each, actual HP dealt +.003/HP and taken -.003/HP | Retain measured damage design and a meaningful win objective. No facing, moving, healing or dodging bonus. Repeated damage after healing can exceed 100 HP; monitor farming and failure to finish. |
| Historical opponents | Snapshot 50k; swap 25k; learning-team change 200k; pool 10; latest ratio .5 | Older opponents persist longer than the previous 1k/1k/pool-4 setup, broadening history while reducing rapid turnover. Values are chosen assumptions. Team interval permits several complete rounds at 16 arenas. |
| Checkpoints | Every 1M; keep 21; logs every 20k | Preserve the full learning trajectory plus final export without retaining every 50k model. Self-play snapshots and disk checkpoints are different mechanisms. |
| Controls and starts | Existing 35 observations, 4 continuous + 5-way discrete combat choice; decisions every .02s; uniform-angle close/normal starts | Preserve player-visible inputs, independent aiming and action semantics. Both agents initially face each other. No aim assist or demonstrations. |

Discount calculation (derived from the configured 50Hz cadence): gamma .99 gives a 15-second-delayed reward a multiplier of .99^750 = 0.0005326; gamma .999 gives .999^750 = 0.4722. At 30 seconds, .999^1500 = 0.2230. These are mathematical weights, not evidence that gamma .999 will learn best. GAE and learned value estimates also affect credit assignment.

## Start and leave overnight

1. Let Unity finish compiling. Open MainMenu, enter Play Mode and open Training.
2. Click **Start overnight PPO (20M steps, 16 arenas)**. The preset fixes its own parameters; draft controls do not override it.
3. Confirm the dashboard reaches training, reports 16 arenas and steps increase. The generated `trainer-config.yaml` is the authoritative trainer configuration.
4. Keep Unity open and in Play Mode. Switching windows is supported by run-in-background; Windows sleep/hibernation stops computation. Keep the PC awake for the run. There is no need to change game scenes or press Play again.
5. The run ends at the total step target. Stop Training requests an early saved export; do not assume pressing Pause or closing Unity is equivalent to graceful completion.

At the last measured smaller-network rate (about 1,205 steps/s), 20M would take about 4.6 hours. The bigger network and changed rollout/update behavior have not been benchmarked in the arena; 6-12 hours is a planning estimate, not a promise or a minimum duration. At 500 steps/s it takes 11.1 hours. The target is steps, not elapsed time. Partial runs must be reported as partial. No automatic retraining, paid compute or restart occurs.

## Evaluation and research report

After completion, use the saved checkpoints nearest 2M, 5M, 10M and 20M. Evaluate each for 200 paired matches against the unchanged Baseline Bot, seed 2027, deterministic actions as the primary mode. Record actual filenames/steps and policy hashes; batch completion may overshoot requested boundaries. If sampled diagnostics are run, report them separately and repeat sampling seeds before broad claims. A better sampled score must not silently replace the predeclared deterministic success criterion.

Inspect wins, clean wins, timeouts, HP, damage, hits, side dependence, facing and self-play knockout frequency. Self-play Elo measures strength against its evolving pool; it does not prove a 90% baseline win rate. Do not select solely on training return or low policy/value losses. A timeout loss for both sides and double-KO wins for both also limit a strict zero-sum Elo interpretation.

The 90% validation target is at least 180 game-rule wins in 200 completed matches, with clean wins also reported. Use unused final-test seeds after checkpoint selection; reusing development seed 2027 is not an independent final test. One training seed is exploratory. For a portfolio, call this a literature-informed joint setup and compare it honestly with prior runs; follow successful results with repeated seeds and controlled ablations rather than claiming universal optimality.

Settings include the hypothesis, profile and reasoning links. Master export embeds settings, the exact trainer JSON/YAML, Python versions, recorded metrics and evaluation protocols. Existing experiments and model files are preserved. No overnight outcome has been measured when this guide is written.
