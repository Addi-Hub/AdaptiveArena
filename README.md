# Adaptive Arena

A top-down Unity melee duel with scripted opponents, a frozen self-play policy, and opt-in PPO adaptation against a human player. Unity version: **6000.3.9f1**.

## Play

Open `Assets/_Game/Scenes/MainMenu.unity` and press Play. Under **Play vs Bot**, choose Sparring Partner, Baseline Bot, the frozen trained AI, or Adaptive AI. Fighters share combat rules and stats. Human matches end at knockout; a simultaneous knockout counts as a win for both.

| Input | Action |
| --- | --- |
| WASD | Movement |
| Mouse | Aim, including during attacks |
| Left / right mouse | Light / heavy attack |
| Space | Dodge; cancels an attack or heal |
| E | Heal |
| R | Restart / next fight |
| Esc | Return to menu; end adaptive session |

Adaptive AI can start fresh from the validated baseline or resume a committed saved policy and optimizer. It updates only after an eligible AI loss, between matches, and retains model versions and match logs outside Assets. The sidebar has its own screen area; health, heal and dodge indicators stay over the arena. Updates are experimental and do not guarantee improved performance. See [player adaptation](docs/ADAPTIVE_CONNECTION.md).

## Project layout

```text
Assets/_Game/
  Art/                    Arena sprites
  Resources/Policies/     Frozen playable ONNX policy
  Scenes/                 MainMenu and Arena
  Scripts/
    Combat/               Shared combat rules and effects
    Player/               Human input
    AI/Adaptive/          Live player-adaptation connection and session
    AI/Policy/            Shared learned-policy adapter and frozen opponent
    UI/                   Menu and research dashboard
    Research/Training/    Self-play orchestration and presets
    Research/Evaluation/  Frozen checkpoint evaluation
    Research/Recording/   Research storage, recordings and notebook export
    Research/Diagnostics/ Optional pipeline diagnostics
    Research/Validation/  Software checks and isolated fixtures
  Settings/Input/         Input actions
  Settings/Rendering/     URP and volume configuration
training/                 Python runners, bridge, requirements and tests
docs/                     Design, protocols, reasoning and experiment history
```

Move Unity assets together with their `.meta` files. Folder organization does not change class names, model interfaces or gameplay. `TrainingTarget` remains the scripted bot's existing serialized class name.

## Research and local data

**Training** in the main menu opens the self-play/research dashboard. It supports checkpoint evaluation, experiment notes and master-notebook export. See [research plan](docs/RESEARCH_PLAN.md), [frozen evaluation](docs/FROZEN_EVALUATION.md), and [parallel training](docs/PARALLEL_TRAINING.md).

The configured Windows research PC uses the existing `anaconda3/envs/adaptive-arena` Python environment. The adaptive service is `training/adaptive_bridge.py`; it is not a Unity asset. No environment reinstall is required by this folder cleanup. Python dependencies remain in `training/requirements.txt`.

Saved experiments, adaptive model versions and player matches live under Unity's `Application.persistentDataPath` (`%USERPROFILE%/AppData/LocalLow/DefaultCompany/AdaptiveArena` on this PC). They are preserved independently of project asset cleanup. Historical research documents describe the settings used at the time, rather than necessarily the latest gameplay configuration.

Unity generates Library, Temp, Logs, IDE project files and ML-Agents timer files. These are ignored by Git; timer files may reappear under Assets when ML-Agents exits. They are profiler output, not match results. See [cleanup notes](docs/PROJECT_CLEANUP.md).


## Included trained models

The frozen baseline and adapted **version 36** are bundled with this repository, including trainable checkpoints and optimizer state. A normal pull retrieves the model files; no retraining is required. The Adaptive AI selector lists the bundled version alongside local saves. See [model setup and verification](docs/MODELS.md).
