#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.MLAgents;
using UnityEngine;
using UnityEngine.SceneManagement;

// Software fixture only. Artificial health/position constraints are not human adaptation data.
[DefaultExecutionOrder(-10000)]
public sealed class ArenaAdaptiveUnityCheck : MonoBehaviour
{
    private Scene scene;
    private PhysicsScene2D physics;
    private ArenaRound round;
    private ArenaAdaptiveOpponent opponent;
    private MeleeFighter human, bot;
    private int ticks;
    private bool ready,finished,oldCommunicator;
    private float oldScale,oldFixed;
    private string folder,error;
    private System.Diagnostics.Process trainer;
    private volatile bool listening;
    private bool rematchStarted;
    [Serializable] private sealed class Report { public string state,error,trace,scope="Isolated software fixture; not a human match or strength evaluation";public int ticks,version,rematchDecisions;public bool updated; }
    [UnityEditor.InitializeOnLoadMethod] private static void Register() {
        UnityEditor.EditorApplication.playModeStateChanged-=Changed;
        UnityEditor.EditorApplication.playModeStateChanged+=Changed;
    }
    private static void Changed(UnityEditor.PlayModeStateChange state) {
        if(state==UnityEditor.PlayModeStateChange.EnteredPlayMode && UnityEditor.SessionState.GetBool("Arena.AdaptiveCheck",false)) {
            UnityEditor.SessionState.SetBool("Arena.AdaptiveCheck",false);StartCheck();
        }
    }
    [UnityEditor.MenuItem("Adaptive Arena/Checks/Adaptive connection (isolated)")]
    private static void Menu() {
        if(!Application.isPlaying) { UnityEditor.SessionState.SetBool("Arena.AdaptiveCheck",true);UnityEditor.EditorApplication.isPlaying=true; }
        else StartCheck();
    }
    private static void StartCheck() {
        if(Academy.IsInitialized || ArenaSelfPlaySession.Busy || ArenaEvaluationSession.Busy || SceneManager.GetSceneByName("Arena").isLoaded)
            throw new InvalidOperationException("Start from fresh MainMenu Play Mode, with the isolated Python service listening on port 5017.");
        new GameObject("Isolated adaptive transport check").AddComponent<ArenaAdaptiveUnityCheck>().StartCoroutine(Run());
    }
    private static IEnumerator Run() {
        var owner=FindObjectsByType<ArenaAdaptiveUnityCheck>(FindObjectsSortMode.None).Single();
        yield return owner.Setup();
    }
    private IEnumerator Setup() {
        folder=Path.Combine(Application.persistentDataPath,"AdaptiveConnectionChecks",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(folder);oldScale=Time.timeScale;oldFixed=Time.fixedDeltaTime;oldCommunicator=CommunicatorFactory.Enabled;
        CommunicatorFactory.Enabled=false;Time.timeScale=1f;Time.fixedDeltaTime=.02f;
        try {
            string python=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"anaconda3/envs/adaptive-arena/python.exe");
            string script=Path.Combine(Path.GetDirectoryName(Application.dataPath),"training/adaptive_bridge.py");
            string source=Path.Combine(ArenaExperimentStore.Root,ArenaTrainedOpponent.SourceRun,"trainer/checkpoint/ArenaDuel/checkpoint.pt");
            trainer=new System.Diagnostics.Process {StartInfo=new System.Diagnostics.ProcessStartInfo {
                FileName=python,Arguments="\""+script+"\" --checkpoint \""+source+"\" --output \""+Path.Combine(folder,"trainer")+"\" --port 5017",
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden,RedirectStandardOutput=true,RedirectStandardError=true }};
            trainer.OutputDataReceived+=(s,e)=>{ if(e.Data!=null) { File.AppendAllText(Path.Combine(folder,"trainer-stdout.log"),e.Data+"\n");if(e.Data.Contains("listening on")) listening=true; } };
            trainer.ErrorDataReceived+=(s,e)=>{ if(e.Data!=null) File.AppendAllText(Path.Combine(folder,"trainer-stderr.log"),e.Data+"\n"); };
            trainer.Start();trainer.BeginOutputReadLine();trainer.BeginErrorReadLine();
        } catch(Exception ex) {error=ex.ToString();}
        float launchDeadline=Time.realtimeSinceStartup+30f;
        while(error==null && !listening && !trainer.HasExited && Time.realtimeSinceStartup<launchDeadline) yield return null;
        if(error!=null || !listening) {
            File.WriteAllText(Path.Combine(folder,"report.json"),JsonUtility.ToJson(new Report {state="failed",error=error ?? "Python service did not start; see trainer logs"},true));
            Time.timeScale=oldScale;Time.fixedDeltaTime=oldFixed;CommunicatorFactory.Enabled=oldCommunicator;
            if(trainer!=null && !trainer.HasExited) trainer.Kill();
            trainer?.Dispose();UnityEditor.EditorApplication.isPlaying=false;yield break;
        }
        SceneManager.sceneLoaded+=Prepare;
        yield return SceneManager.LoadSceneAsync("Arena",new LoadSceneParameters(LoadSceneMode.Additive,LocalPhysicsMode.Physics2D));
        SceneManager.sceneLoaded-=Prepare;
        try {
            var roots=scene.GetRootGameObjects();var fighters=roots.SelectMany(r=>r.GetComponentsInChildren<MeleeFighter>()).ToArray();
            human=fighters.Single(f=>f.GetComponent<TrainingTarget>()==null);bot=fighters.Single(f=>f!=human);
            round=human.GetComponent<ArenaRound>();round.IsolatedAdaptiveCheck=true;
            physics=scene.GetPhysicsScene2D();
            Academy.Instance.AutomaticSteppingEnabled=false;
            var hp=typeof(MeleeFighter).GetField("maxHealth",BindingFlags.NonPublic|BindingFlags.Instance);hp.SetValue(human,100000);
            human.ResetForRound(Vector2.right);bot.ResetForRound(Vector2.left);
            human.GetComponent<Rigidbody2D>().position=new Vector2(-.5f,0f);bot.GetComponent<Rigidbody2D>().position=new Vector2(.5f,0f);
            human.GetComponent<Rigidbody2D>().constraints=RigidbodyConstraints2D.FreezeAll;bot.GetComponent<Rigidbody2D>().constraints=RigidbodyConstraints2D.FreezeAll;
            var bounds=roots.SelectMany(r=>r.GetComponentsInChildren<SpriteRenderer>()).First(s=>s.name=="Floor").bounds;
            opponent=human.gameObject.AddComponent<ArenaAdaptiveOpponent>();opponent.Initialize(round,human,bot,bounds,Path.Combine(folder,"unity.jsonl"));
            gameObject.AddComponent<ArenaAdaptiveUnityPhysics>().owner=this;
            ready=true;
        } catch(Exception ex) {error=ex.ToString();finished=true;}
        while(!finished) yield return null;
        ready=false;
        var report=new Report {state=error==null ? "passed":"failed",error=error,ticks=ticks,trace=Path.Combine(folder,"unity.jsonl"),updated=opponent!=null && opponent.LastResult!=null && opponent.LastResult.updated,version=opponent?.LastResult?.version ?? 0,rematchDecisions=rematchStarted ? opponent.DecisionCount : 0};
        File.WriteAllText(Path.Combine(folder,"report.json"),JsonUtility.ToJson(report,true));
        yield return SceneManager.UnloadSceneAsync(scene);
        if(trainer!=null) { if(!trainer.WaitForExit(3000)) trainer.Kill();trainer.Dispose(); }
        if(Academy.IsInitialized) Academy.Instance.Dispose();
        Time.timeScale=oldScale;Time.fixedDeltaTime=oldFixed;CommunicatorFactory.Enabled=oldCommunicator;
        Debug.Log("Adaptive connection fixture "+report.state+": "+folder);
        UnityEditor.EditorApplication.isPlaying=false;
    }
    private void Prepare(Scene loaded,LoadSceneMode mode) {
        if(loaded.name!="Arena") return;scene=loaded;
        foreach(var root in loaded.GetRootGameObjects()) {
            foreach(var r in root.GetComponentsInChildren<ArenaRound>()) r.IsolatedAdaptiveCheck=true;
            foreach(var c in root.GetComponentsInChildren<ArenaPlayerController>()) c.enabled=false;
            foreach(var c in root.GetComponentsInChildren<TrainingTarget>()) c.enabled=false;
            foreach(var c in root.GetComponentsInChildren<Camera>()) c.enabled=false;
            foreach(var c in root.GetComponentsInChildren<AudioListener>()) c.enabled=false;
            foreach(var c in root.GetComponentsInChildren<Renderer>()) c.enabled=false;
        }
    }
    private void FixedUpdate() {
        if(!ready || finished) return;
        try {
            if(opponent.Error!=null) throw new Exception(opponent.Error);
            if(round.Result!=ArenaRound.Outcome.InProgress) {
                if(opponent.LastResult==null || !opponent.LastResult.updated || opponent.LastResult.version!=1) throw new Exception("Natural loss did not publish exactly one new copied-policy version.");
                if(!rematchStarted) {
                    round.ResetRound();
                    human.GetComponent<Rigidbody2D>().position=new Vector2(-.5f,0f);bot.GetComponent<Rigidbody2D>().position=new Vector2(.5f,0f);
                    rematchStarted=true;return;
                }
                finished=true;return;
            }
            if(rematchStarted && opponent.DecisionCount>=5) {
                if(opponent.PolicyVersion!=1) throw new Exception("Rematch did not use updated policy version.");
                finished=true;return;
            }
            if(++ticks>1200) throw new Exception("Fixture did not finish in its bounded test budget.");
            // Hold a full combat rollout before injecting an artificial low-HP terminal fixture.
            if(ticks==300) typeof(MeleeFighter).GetField("<Health>k__BackingField",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(bot,1);
            if(ticks>300 && ticks%35==0) {human.Face(Vector2.right);human.TryAttack(false,Vector2.right);}
            Academy.Instance.EnvironmentStep();
        } catch(Exception ex) {error=ex.ToString();finished=true;}
    }
    public void Simulate() {if(ready && !finished) physics.Simulate(Time.fixedDeltaTime);}
}
[DefaultExecutionOrder(200)] public sealed class ArenaAdaptiveUnityPhysics : MonoBehaviour {
    public ArenaAdaptiveUnityCheck owner;
    private void FixedUpdate()=>owner.Simulate();
}
#endif
