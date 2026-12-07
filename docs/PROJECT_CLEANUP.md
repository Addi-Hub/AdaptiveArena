# Unity project cleanup

The project window now separates playable AI, UI and research tooling. Existing asset GUIDs are preserved by moving each file with its original .meta. MainMenu and Arena remain the two build scenes. No packages, trained models, recorded fights, research evidence or saved player-adaptation sessions are removed.

Removed from Assets: the unused SampleScene, starter Lit2D/URP scene-template pair, generated ML-Agents timer output, obsolete Python importer metadata, and empty placeholder folders. The template default-scene path now points at MainMenu. The Python bridge was relocated to training/adaptive_bridge.py; both launchers now use that canonical path. Evaluation and interface checks hash the policy adapter at its new location.

The retained validation and diagnostic tools remain outside Editor folders because some share internal APIs with runtime code. They are still guarded as before; this cleanup introduces no assembly-boundary changes. Research experiments and the dashboard remain available for portfolio reproduction.

Before installation, all affected files are backed up outside the project in the Codex working folder under outputs/unity-cleanup/backup. The manifest records previous hashes, moves, removals and changed source paths. Removed assets were checked for incoming project GUID references; staged Editor/player compilation and before/after GUID resolution are checked. Unity may regenerate its ignored ML-Agents profiler timer folder; its package code is unchanged.


## Verification completed

Unity imported the reorganized assets successfully. Editor and player compilation passed, followed by 52 native interface checks / 58,798 assertions. The moved asset metadata, scene contents and frozen ONNX hash were preserved; no deleted asset has an incoming retained project GUID reference. The canonical Python bridge CLI loads in the pinned environment. Generated timers recreated during validation were archived and cleared again; the ML-Agents package may recreate them on future shutdown. Backups and audit: outputs/unity-cleanup in the Codex working folder.
