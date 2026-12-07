using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using UnityEngine;

// Diagnostic-only logging. No toolkit files, observations, actions or rewards are modified.
public static class ArenaPipelineTrace
{
    public const string Profile = "pipeline-audit-v1";
    private static StreamWriter writer;
    private static string folder;
    private static int rows;
    private static bool transportClosing;
    private static readonly FieldInfo IdField = typeof(Agent).GetField("m_EpisodeId", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo RewardField = typeof(Agent).GetField("m_Reward", BindingFlags.Instance | BindingFlags.NonPublic);
    public static bool Active => writer != null;
    [Serializable] private sealed class Row {
        public string kind, source;
        public int team, agentId, tick, amount, epoch;
        public bool terminal, communicatorOn, transportClosing;
        public float reward;
        public float[] obs, continuous;
        public int[] discrete;
    }
    public static void Begin(ArenaExperimentSettings settings) {
        if (settings.trainingProfile != Profile) return;
        if (IdField == null || RewardField == null) throw new InvalidOperationException("Pinned Agent fields required by the pipeline audit are unavailable.");
        folder=Path.Combine(ArenaExperimentStore.RunPath(settings.id),"pipeline-audit");
        Directory.CreateDirectory(folder); rows=0; transportClosing=false;
        writer=new StreamWriter(Path.Combine(folder,"unity.jsonl"),false,System.Text.Encoding.UTF8,65536);
    }
    private static Row Base(ArenaSelfPlayAgent agent,int team,string kind) {
        // A close can arrive between observation and action in the same tick.
        if(!transportClosing) transportClosing=File.Exists(Path.Combine(folder,"python-close-started.json"));
        return new Row {
        kind=kind,team=team,agentId=(int)IdField.GetValue(agent),tick=Academy.Instance.StepCount,
        epoch=Academy.Instance.EpisodeCount,communicatorOn=Academy.Instance.IsCommunicatorOn,transportClosing=transportClosing
        };
    }
    private static void Write(Row row) { writer.WriteLine(JsonUtility.ToJson(row)); rows++; }
    public static void Observation(ArenaSelfPlayAgent agent,int team,bool terminal) {
        if (!Active) return;
        var row=Base(agent,team,"observation"); row.terminal=terminal;
        row.reward=(float)RewardField.GetValue(agent); row.obs=agent.GetObservations().ToArray(); Write(row);
    }
    public static void Action(ArenaSelfPlayAgent agent,int team,ActionBuffers action) {
        if (!Active) return;
        var row=Base(agent,team,"action"); row.continuous=new float[action.ContinuousActions.Length]; row.discrete=new int[action.DiscreteActions.Length];
        for(int i=0;i<row.continuous.Length;i++) row.continuous[i]=action.ContinuousActions[i];
        for(int i=0;i<row.discrete.Length;i++) row.discrete[i]=action.DiscreteActions[i]; Write(row);
    }
    public static void Reward(ArenaSelfPlayAgent agent,int team,string source,int amount,float value) {
        if (!Active) return;
        var row=Base(agent,team,"reward"); row.source=source; row.amount=amount; row.reward=value; Write(row);
    }
    public static void Stop() {
        if (!Active) return;
        writer.Dispose(); writer=null;
        ArenaExperimentStore.AtomicWrite(Path.Combine(folder,"unity-finished.json"),"{\"rows\":"+rows+"}");
    }
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    private static void Register() {
        UnityEditor.EditorApplication.playModeStateChanged-=PlayChanged;
        UnityEditor.EditorApplication.playModeStateChanged+=PlayChanged;
    }
    private static void PlayChanged(UnityEditor.PlayModeStateChange state) {
        if(state==UnityEditor.PlayModeStateChange.EnteredPlayMode && UnityEditor.SessionState.GetBool("Arena.PipelineAudit.Pending",false)) {
            UnityEditor.SessionState.SetBool("Arena.PipelineAudit.Pending",false);
            ArenaSelfPlaySession.StartPipelineAudit(new ArenaExperimentSettings());
        }
    }
    [UnityEditor.MenuItem("Adaptive Arena/Checks/Python training pipeline (short)")]
    private static void MenuRun() {
        if(!Application.isPlaying) {
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name!="MainMenu") { Debug.LogWarning("Open MainMenu before running the pipeline audit."); return; }
            UnityEditor.SessionState.SetBool("Arena.PipelineAudit.Pending",true); UnityEditor.EditorApplication.isPlaying=true;
        } else ArenaSelfPlaySession.StartPipelineAudit(new ArenaExperimentSettings());
    }
#endif
}
