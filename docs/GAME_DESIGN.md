# Adaptive Arena game design

## Arena and combat

A human fights a scripted opponent in a bounded top-down arena. Both use the same `MeleeFighter` movement, attacks, health, healing, and dodge rules. A knockout ends the round. Human matches have no time limit; double knockouts count as wins for both. Restart restores spawn positions, health, charges, cooldowns, and visual state.

Default fighter stats (scene Inspector values take precedence):

| Setting | Value |
| --- | --- |
| Maximum health | 100 HP |
| Movement speed | 5 units/s |
| Light attack | 15 damage, 1.75 reach, 55-degree cone, 0.15s windup, 0.25s recovery |
| Heavy attack | 30 damage, 1.75 reach, 110-degree cone, 0.45s windup, 0.55s recovery |
| Dodge | 0.2s at 12 units/s, then 1s cooldown |
| Heal | 2 charges, up to 50 HP, 1.25s duration |

Aim follows the mouse throughout windup. Hits resolve once at the end of windup using current facing, range, and cone. Sword effects communicate the swing; hits apply knockback. Dodge avoids damage and cancels the current attack, recovery, or heal. A canceled heal still spends its charge. Healing halves movement speed; invalid healing attempts spend nothing. Healing never exceeds maximum health.

## Scripted opponents

`TrainingTarget` implements two deterministic rule-based opponents. Sparring Partner approaches and uses heavy attacks with a configurable interval (default 3 seconds). Baseline Bot alternates attacks, reacts to imminent hits by dodging, and retreats to heal at half health. These decisions use the shared fighter API and do not change fighter stats.

## Architecture

| Component | Responsibility |
| --- | --- |
| ArenaMainMenu | Opponent selection, audio options, quit |
| ArenaPlayerController | Translate keyboard/mouse input into fighter requests |
| TrainingTarget | Scripted opponent decisions |
| MeleeFighter | Validate actions, resolve attacks, movement, health, dodge, heal, knockback |
| ArenaRound | Outcomes, reset, untimed human-match HUD |
| ArenaMatchRecorder | Per-tick state, accepted actions, resolved events and match summaries |
| ArenaExperimentDashboard / Store / NotebookExporter | Experiment plans, statistics, reasoning and master notebook |
| FighterEffects / ArenaDressing | Combat feedback and arena presentation |

Only MainMenu and Arena are included in build settings. Controllers share the same combat rules. The self-play smoke test loads an additive Arena at runtime, disables human/scripted controllers and the human match recorder, and attaches two learning agents. Training timeouts penalize both sides. Practice gameplay remains untimed. See SELF_PLAY_SMOKE.md for the fixed test configuration and observation/action contract. Model playback and human adaptation are not implemented yet.

## Development plan and playtest checks

1. Verify both scripted opponents from the menu and keep a stable playable baseline.
2. Check movement and aiming, light/heavy timing, and hit range in the arena.
3. Check dodge cancellation during windup and healing, invulnerability, cooldown, and knockback.
4. Check healing at full health, low health, with no charges, and after cancellation.
5. Check knockout, double-knockout wins, untimed play, restart, return to menu, and volume persistence.
6. Improve sword feedback, opponent readability, and arena presentation through playtesting before adding new systems.

Any future learning experiment should be introduced separately from this gameplay baseline.
