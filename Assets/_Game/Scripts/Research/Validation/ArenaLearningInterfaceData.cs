using System;

[Serializable]
public sealed class ArenaLearningInterfaceCase
{
    public string name, error = "";
    public bool passed;
}

[Serializable]
public sealed class ArenaLearningInterfaceReport
{
    public int schemaVersion = 1, assertions;
    public string reportId, state = "running", startedUtc, finishedUtc, unityVersion, sceneHash, agentHash, combatHash, error = "";
    public string scope = "Scripted interface verification, not training, demonstrations or model evaluation";
    public ArenaLearningInterfaceCase[] cases = Array.Empty<ArenaLearningInterfaceCase>();
}
