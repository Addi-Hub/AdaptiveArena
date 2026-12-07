using System.IO;
using UnityEngine;

// Repository checkpoints provide a portable fallback; local training outputs stay separate.
public static class ArenaModelPaths
{
    public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
    public static string SourceCheckpoint {
        get {
            string local=Path.Combine(ArenaExperimentStore.Root,ArenaTrainedOpponent.SourceRun,"trainer/checkpoint/ArenaDuel/checkpoint.pt");
            return File.Exists(local) ? local : Path.Combine(ProjectRoot,"models/baseline/checkpoint.pt");
        }
    }
    public static string PackagedTrainer => Path.Combine(ProjectRoot,"models/adapted/trainer");
}
