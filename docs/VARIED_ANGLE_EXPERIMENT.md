# Varied-angle experiment

## Question and protocol

Does broader starting geometry reduce the frozen model's directional bias and improve baseline performance? The reference is run `20261130-141715-b8cd3b87`: 1/200 wins, mean damage 21.1; all 100 right-side matches dealt zero damage. Four diagnostic matches showed positive mean aim X on either side. These observations motivate the experiment but do not establish a cause.

In Training, click **Start 500k-step varied-angle experiment (1 arena)**. This starts a fresh model, not a continuation. The preset fixes seed 4107 and one arena to match the reference, regardless of the arena selector. Keep the original reference and its results.

The only intended treatment is starting geometry: sample a uniform angle over the full circle; retain alternating 1.4/3-unit separation categories and the 1.1-unit wall margin. Sample the pair center within the space that fits that angle. Fighters initially face each other. Since feasible centers depend on angle, their position distribution necessarily changes too. Episodes save actual starting coordinates; settings record `uniform-angle-v1`.

Unchanged: PPO, 500,000 total steps, 15-second episodes, 64x2 network, normalized observations, learning rate .0003, batch 128, buffer 1024, terminal +1/-1/-1, no shaping; reports 5k, checkpoints 50k, same self-play snapshot/team cadence. The historical reference predates explicit local-physics provenance recording, so comparison also has an implementation-version limitation; rerun the horizontal preset at one arena if an exactly matched current-code control is required.

## Evaluation and decision

After completion, re-enter Play Mode if requested, select the new run and final checkpoint, and evaluate 200 matches with seed 2027. Compare wins, damage, HP and outcomes split by starting side. Repeat the four-match diagnostic to examine aim alignment. The 90% goal remains 180/200 wins. This validation set is for development; reserve unseen seeds for final testing.

One training seed does not prove general superiority. If results improve, repeat both configurations with additional matched seeds before strong claims. If directional behavior persists, inspect learning signals and exploration before extending training or changing multiple rewards at once. No improvement is guaranteed.
