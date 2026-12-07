# Portable trained models

This checkout contains both trained model milestones. No retraining or external model download is needed.

| Model | Location | Use |
| --- | --- | --- |
| Frozen baseline ONNX | Assets/_Game/Resources/Policies/ArenaDuelBaseline.onnx | Play vs Bot → Trained AI |
| Baseline trainable checkpoint | models/baseline/checkpoint.pt | Start a new adaptive session |
| Adapted version 36 | models/adapted/trainer/version-0036/ | Resume selected saved AI |

## After pulling

1. Open the repository in Unity **6000.3.9f1** and allow package import.
2. Open **Assets/_Game/Scenes/MainMenu.unity** and press Play.
3. For frozen play, choose **Play vs Bot → Trained AI - frozen model**. This uses the bundled ONNX and does not need Python.
4. For the adapted bot, choose **Play vs Bot → Adaptive AI**. Use the arrows to select **adapted / version-0036**, then **Resume selected saved AI**. Existing local sessions are listed before the bundled model.

Adaptive matches still need the Python **3.10.12** environment named **adaptive-arena** under your Windows user profile's anaconda3/envs directory, with training/requirements.txt installed. Pulling model weights replaces retraining, not dependency installation. This currently targets the configured Windows research setup. A different Python installation path needs configuring in ArenaAdaptiveSession.cs.

When the original LocalLow baseline checkpoint is absent, Unity automatically uses models/baseline/checkpoint.pt. Bundled version 36 is selectable even with no local saved sessions. Its actor, critic, normalization and optimizer are restored. New fights, logs and versions are written to Application.persistentDataPath, never over the repository models. Resume uses a new recorded random seed and fresh on-policy trajectories, not old match replay.

## Provenance and verification

Baseline source run: **20261202-223014-e29d74fa**. Adapted milestone: **version 36**, from session **20261207-181417-aa867b5d** (7 AI wins in its last ten at that milestone). This observed rolling record is not a guarantee of future performance.

The adapted package contains checkpoint.pt, ArenaDuel.onnx, update.json, COMMITTED.json, summary counters and a provenance-only rollout header. Raw human trajectories and machine-specific absolute paths are not distributed. The original source checkpoint remains unchanged. models/manifest.json records file sizes and SHA-256 values; checkpoint/ONNX commit markers preserve their original hashes. Verify a checkout with:

```powershell
python training/verify_models.py
```

The model files total about 4 MB and are stored directly in ordinary Git, so a normal pull retrieves the binaries without Git LFS. Local generated results, virtual environments, caches and Unity Library/Temp are excluded. Future adaptive updates remain local until explicitly packaged again.
