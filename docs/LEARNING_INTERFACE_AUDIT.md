# Learning-interface verification

Date: 2 December 2026. Trigger: the 20M-step overnight self-play run and its four baseline evaluations remained weak. This check investigates the control/reward interface before more training.

## Reproduce in Unity

Open MainMenu with no training/evaluation running. Choose **Adaptive Arena → Checks → Learning interface (scripted)**. From Edit Mode it enters Play Mode, runs the checks, then returns to Edit Mode. From fresh Play Mode it returns to MainMenu. Reports are saved under `Application.persistentDataPath/InterfaceChecks/check-*.json`, separately from experiments. The master notebook export automatically embeds all saved check reports, including failed and cancelled ones.

The check loads the actual Arena scene into an isolated local PhysicsScene2D. It disables human and scripted-bot controllers, uses the actual fighters and shared ArenaSelfPlayAgent, and provides known commands through a HeuristicOnly test callback. Academy.EnvironmentStep, DecisionRequester, CollectObservations, ActionBuffers, OnActionReceived, combat FixedUpdates and physics all run in Unity. No Python trainer, learned model, demonstration file or training episode record is created. The callback is null for normal training and model inference.

## Coverage

- Exact 35-element observation layout, finite values, positions, relative offsets, normalized distance, velocities, facing, HP, charges, statuses and wall distances from both roles and eight directions.
- Non-zero opponent velocities and signed orientation values with independently varied movement and aim.
- World X/Y movement axes, equal movement speed, diagonal clamping, independent aim and zero-aim behavior.
- Light/heavy hits from eight directions for each fighter, actual damage, correct recipient and attacker reward/penalty. Windup and health observations reflect the real states.
- Facing-away and out-of-range attacks produce no hit reward. Aiming can rotate during windup.
- Dodge cancellation, invulnerability and cooldown state; heal charges, completion and dodge cancellation, with no configured heal bonus.
- Knockout overkill is clipped to remaining HP. Terminal win/loss rewards add to damage reward instead of replacing it. Episode resets clear reward ledgers and fighter state.
- Timeout awards both a loss and retains accrued damage rewards. A separate data check covers double-KO both-win rules and knockout precedence at the cap.

Terminal-outcome calculation and reward application were extracted from the training controller into shared helpers so the check exercises the same implementation. The outcome rules are unchanged. No learning parameters, observation ordering, action meaning, gameplay stats or reward values were changed by this audit.

## Interpretation and limits

The first native run passed 40/40 cases and 1,622 assertions. Its report is `check-20261202-124345-cc9b58e0.json`. The final expanded native run passed 41/41 cases and 1,704 assertions with no recorded errors: `check-20261202-124930-f7ed6b42.json`. It includes the separate non-zero velocity/signed-orientation case. It ran in the open Unity 6000.3.9f1 Editor, rather than a serialization stub or synthetic Python environment.

The inspected and tested interface did not reveal a reversed control axis, swapped opponent observations, wrong-side attack routing or reversed damage reward. Passing these tests rules out those defects in the covered scenarios; it does not prove that the entire RL system is bug-free. The check runs one local arena with scripted decisions. It does not validate learned ONNX action distributions, Python optimizer behavior, model normalization, self-play policy swapping or all 16-arena scheduling interactions. Those need separate tests if investigated.

Consequently, do not claim the overnight failure was caused by an interface bug or that this audit fixes learning. Training incentives, exploration, opponent dynamics and policy representation remain possible explanations. In particular, both agents receiving the same timeout penalty as a loss may make stalling attractive when they rarely discover wins; this is a hypothesis, not a result established by the interface check. Do not start another long run solely because this check passes.
