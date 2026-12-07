# Adaptive Arena research plan

## Goals and rules

School portfolio, one month, RTX 2060 / i9-9900K, overnight training available. Explain choices with evidence; do not claim universal optimality.

1. Initial policy: pure self-play, no demonstrations. Target at least 180 wins in 200 final matches against the fixed Baseline Bot, with varied starts and both sides. Report double knockouts separately even though both win.
2. Preserve the original checkpoint. Record every human fight; update only after an AI loss, using human-fight experience. No further self-play or baseline acceptance gate. Offer the rematch after updating. Target at least 6 AI wins in the last 10 completed matches; this window is descriptive, not proof of improvement.
3. One master notebook preserves experiment history, reviewed reasoning, failures, uncertainty and limitations.

Human matches are untimed. Training episodes will have a duration limit; timeouts penalize both sides. Both-win double knockouts do not trigger loss-based adaptation. Test whether timeout penalties or positive double-KO outcomes create unwanted behavior.

## Research questions

- Does damage shaping improve held-out combat over terminal-only rewards at a matched budget?
- Do extra facing/healing/dodge rewards help or create exploitable objectives?
- Which compatible algorithm, architecture and parameters perform best among tested candidates within the compute budget?
- Does loss-triggered adaptation improve results against the player, and how does human improvement confound that comparison?

## Milestones

| Milestone | Exit evidence |
| --- | --- |
| 1. Research foundation | Unity dashboard, state/action recording, correct completed/aborted classification, valid notebook export |
| 2. Learning interface | Observation/action/reset checks, visible-information audit, explicit transition/reward records and compatible dependency pins |
| 3. Self-play smoke test | Meaningful terminal episodes, actions, resets, metrics and checkpoint export |
| 4. Controlled experiments | Reward ablations, parameter comparisons, independent seeds for finalists, matched step budgets and wall-clock measurements |
| 5. Frozen evaluation | Reserved scenarios, fixed opponent/version, varied starts and both sides, rates/uncertainty/damage/HP |
| 6. Player adaptation | Validated update method for limited human data, versioned checkpoints linked to matches, human-only updates after losses |

The research foundation, self-play presets, parallel throughput checks and frozen-model validation interface are implemented. The 200-match validation must be completed before claiming baseline-bot strength; final held-out testing is separate. Verify an actual arena rollout before advancing to reward experiments. Measure throughput before choosing arena count or training budgets. A configured arena count is not evidence that hardware can run it efficiently.

## Experiment protocol

Save hypothesis, alternative, code/environment versions, observation/action definition, reward formula and units, algorithm, network, parameters, seed, steps, wall time and checkpoint. Keep final scenarios separate from tuning. Repeat promising settings across independent training seeds; document the repetition count and limits.

Validate actions/resets before optimizing rewards. Establish terminal-only self-play, compare damage shaping, then ablate selected extras. Use fixed-opponent validation to select candidates. Self-play Elo and training return are supporting diagnostics; returns from different reward functions are not directly comparable combat measures.

Choose an algorithm after checking support for self-play and human-fight adaptation, action spaces, compatible versions and practical update times. Sources can narrow candidates but cannot establish a game-specific winner. If plausible alternatives remain, compare them under a stated budget. PPO is the initial smoke-test implementation, not an established best choice or a commitment for the later adaptation method.

## Reasoning and reporting

Use **choice → expected benefit → alternative → fair test → observed result → conclusion and limitation**. Export assembles recorded evidence, not invented findings. Keep reviewed notes per experiment. Preserve unsuccessful trials and rejected ideas.

The initial notebook distinguishes gameplay validation from learned-policy evaluation. Future reports must group policy metrics by checkpoint/opponent. Human improvement, small samples and correlated matches limit adaptation claims. Updating after a loss does not guarantee a stronger next model.

## References

- [Unity ML-Agents overview](https://unity-technologies.github.io/ml-agents/ML-Agents-Overview/): available approaches.
- [Training configuration](https://unity-technologies.github.io/ml-agents/Training-Configuration-File/): parameter definitions; check the pinned version when implementing.
- [Empirical Design in Reinforcement Learning](https://www.jmlr.org/papers/v25/23-0183.html): variability, model selection and experimental pitfalls.
