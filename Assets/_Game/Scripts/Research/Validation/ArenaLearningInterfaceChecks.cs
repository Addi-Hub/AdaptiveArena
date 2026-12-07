using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using UnityEngine;
using UnityEngine.SceneManagement;
using Report = ArenaLearningInterfaceReport;
using CaseResult = ArenaLearningInterfaceCase;

// Before the fighters' FixedUpdates: exercise the same Academy -> observations ->
// heuristic action buffers -> OnActionReceived path, without Python or a model.
[DefaultExecutionOrder(-10000)]
public sealed class ArenaLearningInterfaceChecks : MonoBehaviour
{
    public static bool Busy => current != null;
    public static string LastReportPath { get; private set; }
    private static ArenaLearningInterfaceChecks current;
    private sealed class Command { public Vector2 move, aim; public int action; }
    private readonly Command[] commands = { new Command(), new Command() };
    private readonly List<MeleeFighter.AttackSample>[] attackSamples = { new List<MeleeFighter.AttackSample>(), new List<MeleeFighter.AttackSample>() };
    private readonly MeleeFighter[] fighters = new MeleeFighter[2];
    private readonly Rigidbody2D[] bodies = new Rigidbody2D[2];
    private readonly ArenaSelfPlayAgent[] agents = new ArenaSelfPlayAgent[2];
    private readonly float[][] observations = new float[2][];
    private readonly Vector2[] observedPositions = new Vector2[2], observedOtherPositions = new Vector2[2];
    private readonly Vector2[] observedVelocities = new Vector2[2], observedOtherVelocities = new Vector2[2];
    private readonly List<CaseResult> results = new List<CaseResult>();
    private readonly ArenaExperimentSettings rewards = new ArenaExperimentSettings {
        winReward = 1f, lossReward = -1f, timeoutReward = -1f,
        damageDealtReward = .003f, damageTakenReward = -.003f, trainingEpisodeSeconds = 30f
    };
    private Report report;
    private Scene scene;
    private Bounds bounds;
    private PhysicsScene2D physics;
    private RigidbodyConstraints2D[] constraints;
    private string reportPath, pendingError, activeCase;
    private bool ready, restored, finished, returnToEdit;
    private bool oldCommunicator, oldBackground;
    private float oldScale, oldFixed;
    private int oldCapture, oldFrameRate;

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
    private static void Register() {
        UnityEditor.EditorApplication.playModeStateChanged -= PlayChanged;
        UnityEditor.EditorApplication.playModeStateChanged += PlayChanged;
    }
    private static void PlayChanged(UnityEditor.PlayModeStateChange state) {
        if (state == UnityEditor.PlayModeStateChange.EnteredPlayMode && UnityEditor.SessionState.GetBool("Arena.InterfaceCheck.Pending", false)) {
            UnityEditor.SessionState.SetBool("Arena.InterfaceCheck.Pending", false);
            StartChecks(true);
        }
    }
    [UnityEditor.MenuItem("Adaptive Arena/Checks/Learning interface (scripted)")]
    private static void MenuRun() {
        if (!Application.isPlaying) {
            if (SceneManager.GetActiveScene().name != "MainMenu") { Debug.LogWarning("Open MainMenu before running the interface check."); return; }
            UnityEditor.SessionState.SetBool("Arena.InterfaceCheck.Pending", true);
            UnityEditor.EditorApplication.isPlaying = true;
        } else StartChecks();
    }
#endif

    public static void StartChecks(bool returnToEdit = false)
    {
        if (!Application.isPlaying || Busy || ArenaSelfPlaySession.Busy || ArenaEvaluationSession.Busy || Academy.IsInitialized || SceneManager.GetSceneByName("Arena").isLoaded)
            throw new InvalidOperationException("Run this from fresh Play Mode in MainMenu, with no training/evaluation active.");
        var owner = new GameObject("Learning interface checks");
        current = owner.AddComponent<ArenaLearningInterfaceChecks>();
        current.returnToEdit = returnToEdit;
        current.oldCommunicator = CommunicatorFactory.Enabled; current.oldBackground = Application.runInBackground;
        current.oldScale = Time.timeScale; current.oldFixed = Time.fixedDeltaTime;
        current.oldCapture = Time.captureFramerate; current.oldFrameRate = Application.targetFrameRate;
        current.report = new Report { startedUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion };
        current.reportPath = Path.Combine(ArenaExperimentStore.InterfaceChecksRoot, "check-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0,8) + ".json");
        current.report.reportId = Path.GetFileNameWithoutExtension(current.reportPath);
        LastReportPath = current.reportPath;
        CommunicatorFactory.Enabled = false; Application.runInBackground = true;
        Time.timeScale = 5f; Time.fixedDeltaTime = .02f; Time.captureFramerate = 0; Application.targetFrameRate = -1;
        Application.logMessageReceived += current.CaptureError;
        current.StartCoroutine(current.Run());
    }

    private IEnumerator Run()
    {
        SceneManager.sceneLoaded += PrepareScene;
        yield return SceneManager.LoadSceneAsync("Arena", new LoadSceneParameters(LoadSceneMode.Additive, LocalPhysicsMode.Physics2D));
        SceneManager.sceneLoaded -= PrepareScene;
        Exception setupError = null;
        try {
            if (!scene.IsValid() || !scene.isLoaded) throw new Exception("Arena scene did not load.");
            physics = scene.GetPhysicsScene2D();
            if (!physics.IsValid() || physics == Physics2D.defaultPhysicsScene) throw new Exception("Check arena is not isolated.");
            var roots = scene.GetRootGameObjects();
            var found = roots.SelectMany(r => r.GetComponentsInChildren<MeleeFighter>()).OrderBy(f => f.name).ToArray();
            Check(found.Length == 2, "Expected two arena fighters");
            bounds = roots.SelectMany(r => r.GetComponentsInChildren<SpriteRenderer>()).First(s => s.name == "Floor").bounds;
            Academy.Instance.AutomaticSteppingEnabled = false;
            for (int i = 0; i < 2; i++) {
                int index = i; fighters[i] = found[i]; bodies[i] = found[i].GetComponent<Rigidbody2D>();
                agents[i] = ArenaSelfPlayAgent.Attach(found[i], found[1-i], bounds, i, scriptedCheck: actions => Script(index, actions));
                fighters[i].AttackObserved += sample=>attackSamples[index].Add(sample);
                agents[i].ConfigureDamageRewards(.003f, -.003f);
            }
            constraints = bodies.Select(b => b.constraints).ToArray();
            var driver = gameObject.AddComponent<ArenaLearningInterfacePhysics>(); driver.owner = this;
            string project = Path.GetDirectoryName(Application.dataPath);
            report.sceneHash = ArenaEvaluationStore.Hash(Path.Combine(project, "Assets/_Game/Scenes/Arena.unity"));
            report.agentHash = ArenaEvaluationStore.Hash(Path.Combine(project, "Assets/_Game/Scripts/AI/Policy/ArenaSelfPlayAgent.cs"));
            report.combatHash = ArenaEvaluationStore.Hash(Path.Combine(project, "Assets/_Game/Scripts/Combat/MeleeFighter.cs"));
            ready = true;
        } catch (Exception error) { setupError = error; }
        if (setupError == null) {
            yield return Ticks(2);
            yield return RunCase("35 observations and both fighter roles across eight directions", ObservationCases());
            yield return RunCase("Movement axes, speed, diagonal clamping and zero aim", MovementCases());
            yield return RunCase("Nonzero opponent velocity and signed orientation observations", NontrivialObservationCase());
            for (int actor=0; actor<2; actor++) for (int angle=0; angle<8; angle++) for (int heavy=0; heavy<2; heavy++) {
                int who=actor, direction=angle; bool useHeavy=heavy!=0;
                yield return RunCase("Hit + actual damage rewards | fighter " + who + " | direction " + direction + " | " + (useHeavy ? "heavy" : "light"), HitCase(who, direction, useHeavy));
            }
            yield return RunCase("Facing away and out-of-range attacks give no hit/reward", MissCases());
            yield return RunCase("Aiming can rotate during an attack", RotateCase());
            yield return RunCase("Dodge cancels an attack; invulnerability and cooldown flags", DodgeCase());
            yield return RunCase("Turning-speed aim and approach guidance", TurnGuidanceCase());
            yield return RunCase("Opponent frame observations, movement, 180-degree invariance and legacy default", OpponentFrameCase());
            yield return RunCase("Completed miss penalty, exclusions and reset", MissRewardCase());
            yield return RunCase("Range-only miss penalty, exclusions and reset", RangeMissRewardCase());
            yield return RunCase("Evaluation-only stationary and approaching opponents", EvaluationOpponentCase());
            yield return RunCase("Baseline bot mirrored movement, attacks, dodge, heal and observations", BaselineSymmetryCase());
            yield return RunCase("Facing rate, cap and guidance ledger reset", GuidanceCase());
            yield return RunCase("Closer approach target, control, anti-farming and reset", ApproachDepthCase());
            yield return RunCase("Heal charges, completion, cancellation and observation flags", HealCase());
            yield return RunCase("Knockout damage clipping, terminal reward routing and reset", KnockoutCase());
            yield return RunCase("Timeout penalizes both and preserves damage reward", TimeoutCase());
            yield return RunCase("Versioned visible attack cues and unchanged legacy inputs", AttackCueCase());
            yield return RunCase("Evaluation-only reflection: 39 inputs, turn handedness and dodge mapping", EvaluationReflectionCase());
            yield return RunCase("Read-only dodge telemetry, readiness and accepted events", DodgeTelemetryCase());
        } else { report.error = setupError.ToString(); }
        ready = false;
        foreach (var fighter in fighters) if (fighter != null) fighter.EndRound();
        if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        if (Academy.IsInitialized) Academy.Instance.Dispose();
        report.state = setupError == null && pendingError == null && results.All(c => c.passed) ? "passed" : "failed";
        if (pendingError != null) report.error += pendingError;
        report.finishedUtc = DateTime.UtcNow.ToString("O"); report.cases = results.ToArray();
        Save(); finished = true; Restore();
        Debug.Log("LEARNING INTERFACE CHECK " + report.state.ToUpperInvariant() + ": " + results.Count(c=>c.passed) + "/" + results.Count + " cases, " + report.assertions + " assertions. " + reportPath);
        current = null;
#if UNITY_EDITOR
        if (returnToEdit) UnityEditor.EditorApplication.isPlaying = false;
#endif
        Destroy(gameObject);
    }

    private IEnumerator RunCase(string name, IEnumerator routine)
    {
        activeCase = name;
        var result = new CaseResult { name = name };
        var stack = new Stack<IEnumerator>(); stack.Push(routine);
        while (stack.Count > 0) {
            object next = null; bool more = false;
            try {
                if (pendingError != null) throw new Exception(pendingError);
                more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current;
            } catch (Exception error) { result.error = error.ToString(); break; }
            if (!more) { stack.Pop(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
        result.passed = string.IsNullOrEmpty(result.error); results.Add(result);
        report.cases = results.ToArray(); Save();
    }

    private void PrepareScene(Scene value, LoadSceneMode mode) {
        if (value.name != "Arena") return; scene = value;
        foreach (var root in scene.GetRootGameObjects()) {
            foreach(var b in root.GetComponentsInChildren<Behaviour>())
                if (b is ArenaRound || b is ArenaPlayerController || b is TrainingTarget || b is Camera || b is AudioListener || b is FighterEffects || b.GetType().FullName == "UnityEngine.Rendering.Universal.Light2D") b.enabled = false;
            foreach(var r in root.GetComponentsInChildren<Renderer>()) r.enabled = false;
        }
    }
    private void Script(int i, ActionBuffers output) {
        observations[i] = agents[i].GetObservations().ToArray();
        observedPositions[i] = bodies[i].position; observedOtherPositions[i] = bodies[1-i].position;
        observedVelocities[i] = bodies[i].linearVelocity; observedOtherVelocities[i] = bodies[1-i].linearVelocity;
        var continuous = output.ContinuousActions; var discrete = output.DiscreteActions;
        continuous[0]=commands[i].move.x; continuous[1]=commands[i].move.y;
        continuous[2]=commands[i].aim.x; continuous[3]=commands[i].aim.y; discrete[0]=commands[i].action;
    }
    private void FixedUpdate() {
        if (!ready || pendingError != null) return;
        try { Academy.Instance.EnvironmentStep(); } catch(Exception error) { pendingError=error.ToString(); }
    }
    public void Simulate() {
        if (ready && pendingError == null && !physics.Simulate(Time.fixedDeltaTime)) pendingError="Local physics simulation failed.";
    }
    private IEnumerator Ticks(int count) { for(int i=0;i<count;i++) yield return new WaitForFixedUpdate(); }
    private void ResetPair(int actor, Vector2 direction, float distance = 1.4f) {
        for(int i=0;i<2;i++) { attackSamples[i].Clear(); commands[i].action=0; commands[i].move=Vector2.zero; commands[i].aim=i==actor?direction:-direction; bodies[i].constraints=constraints[i]; agents[i].EndEpisode(); }
        fighters[actor].ResetForRound(direction); fighters[1-actor].ResetForRound(-direction);
        bodies[actor].position=(Vector2)bounds.center-direction*distance*.5f;
        bodies[1-actor].position=(Vector2)bounds.center+direction*distance*.5f;
        Physics2D.SyncTransforms();
    }
    private Vector2 Direction(int i) => new Vector2(Mathf.Cos(i*Mathf.PI/4f),Mathf.Sin(i*Mathf.PI/4f));
    private void Check(bool condition, string message) { report.assertions++; if(!condition) throw new Exception(message); }
    private void Near(float actual,float expected,string label,float tolerance=.001f) { Check(Mathf.Abs(actual-expected)<=tolerance,label+": expected "+expected+", got "+actual); }
    private IEnumerator ObservationCases() {
        for(int actor=0;actor<2;actor++) for(int angle=0;angle<8;angle++) {
            var d=Direction(angle); ResetPair(actor,d); yield return Ticks(2);
            for(int i=0;i<2;i++) {
                var v=observations[i]; Check(v.Length==35,"Observation count"); Check(v.All(n=>!float.IsNaN(n)&&!float.IsInfinity(n)),"Nonfinite observation");
                var own=observedPositions[i]; var other=observedOtherPositions[i]; var delta=other-own; var f=fighters[i].FacingDirection; var g=fighters[1-i].FacingDirection; var to=delta.normalized;
                Near(v[0],(own.x-bounds.center.x)/bounds.extents.x,"own X"); Near(v[1],(own.y-bounds.center.y)/bounds.extents.y,"own Y");
                Near(v[2],(other.x-bounds.center.x)/bounds.extents.x,"opponent X"); Near(v[3],(other.y-bounds.center.y)/bounds.extents.y,"opponent Y");
                Near(v[4],delta.x/bounds.size.x,"relative X"); Near(v[5],delta.y/bounds.size.y,"relative Y"); Near(v[6],delta.magnitude/bounds.size.magnitude,"distance");
                Near(v[7],observedVelocities[i].x/12f,"own velocity X"); Near(v[8],observedVelocities[i].y/12f,"own velocity Y");
                Near(v[9],observedOtherVelocities[i].x/12f,"opponent velocity X"); Near(v[10],observedOtherVelocities[i].y/12f,"opponent velocity Y");
                Near(v[11],f.x,"facing X"); Near(v[12],f.y,"facing Y"); Near(v[13],g.x,"opponent facing X"); Near(v[14],g.y,"opponent facing Y");
                for(int j=15;j<=18;j++) Near(v[j],1,"initial HP/charges"); for(int j=19;j<=24;j++) Near(v[j],0,"initial flags");
                Near(v[25],1,"dodge ready"); Near(v[26],1,"opponent dodge ready");
                Near(v[27],Vector2.Dot(f,to),"own alignment"); Near(v[28],f.x*to.y-f.y*to.x,"own signed angle");
                Near(v[29],Vector2.Dot(g,-to),"opponent alignment"); Near(v[30],g.x*-to.y-g.y*-to.x,"opponent signed angle");
                Near(v[31],(own.x-bounds.min.x)/bounds.size.x,"left wall"); Near(v[32],(bounds.max.x-own.x)/bounds.size.x,"right wall");
                Near(v[33],(own.y-bounds.min.y)/bounds.size.y,"bottom wall"); Near(v[34],(bounds.max.y-own.y)/bounds.size.y,"top wall");
            }
        }
    }
    private IEnumerator MovementCases() {
        foreach(int actor in new[]{0,1}) foreach(var d in new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down,new Vector2(1,1)}) {
            ResetPair(actor,Vector2.right,4); var before=bodies[actor].position;
            commands[actor].move=d; commands[actor].aim=Vector2.up;
            yield return Ticks(8); var offset=bodies[actor].position-before;
            Near(bodies[actor].linearVelocity.magnitude,5f,"same movement speed");
            Check(Vector2.Dot(offset.normalized,d.normalized)>.999f,"Movement axis reversed");
            Near(fighters[actor].FacingDirection.y,1f,"Independent aim axis");
            commands[actor].aim=Vector2.zero; yield return Ticks(2); Near(fighters[actor].FacingDirection.y,1f,"Zero aim must preserve facing");
            var v=observations[actor]; Near(v[7],observedVelocities[actor].x/12f,"moving velocity X"); Near(v[8],observedVelocities[actor].y/12f,"moving velocity Y");
        }
    }
    private IEnumerator NontrivialObservationCase() {
        ResetPair(0,Vector2.right,3); yield return Ticks(2);
        commands[0].move=new Vector2(.25f,.5f); commands[1].move=new Vector2(-.5f,-.25f);
        commands[0].aim=Vector2.up; commands[1].aim=new Vector2(-1,1);
        yield return Ticks(4);
        for(int i=0;i<2;i++) {
            var v=observations[i]; var delta=observedOtherPositions[i]-observedPositions[i]; var direction=delta.normalized;
            var own=commands[i].aim.normalized; var other=commands[1-i].aim.normalized;
            Near(v[9],observedOtherVelocities[i].x/12f,"nonzero opponent velocity X");
            Near(v[10],observedOtherVelocities[i].y/12f,"nonzero opponent velocity Y");
            Check(Mathf.Abs(v[9])>.01f && Mathf.Abs(v[10])>.01f,"Opponent velocity was zeroed");
            Near(v[27],Vector2.Dot(own,direction),"nontrivial own alignment");
            Near(v[28],own.x*direction.y-own.y*direction.x,"signed own orientation");
            Near(v[29],Vector2.Dot(other,-direction),"nontrivial opponent alignment");
            Near(v[30],other.x*-direction.y-other.y*-direction.x,"signed opponent orientation");
            Check(Mathf.Abs(v[28])>.2f,"Signed orientation case was trivial");
        }
        commands[0].move=commands[1].move=Vector2.zero; yield return Ticks(2);
        Near(bodies[0].linearVelocity.magnitude,0,"Stop movement"); Near(bodies[1].linearVelocity.magnitude,0,"Stop opponent movement");
    }
    private IEnumerator HitCase(int actor,int angle,bool heavy) {
        ResetPair(actor,Direction(angle)); yield return Ticks(2); commands[actor].action=heavy?2:1;
        yield return Ticks(1); commands[actor].action=0;
        yield return Ticks(2); Check(fighters[actor].IsWindingUp,"Attack did not enter windup");
        Near(observations[actor][19],1,"own windup observation"); Near(observations[1-actor][20],1,"opponent windup observation");
        yield return Ticks(35);
        int damage=heavy?30:15; Check(fighters[1-actor].Health==100-damage,"Attack damage/target wrong");
        Check(fighters[actor].Health==100 && agents[actor].Hits==1 && agents[1-actor].Hits==0,"Hit routed to wrong agent");
        Near(agents[actor].GetCumulativeReward(),damage*.003f,"attacker reward"); Near(agents[1-actor].GetCumulativeReward(),-damage*.003f,"recipient penalty");
        Near(agents[actor].DamageReward,damage*.003f,"damage ledger");
        Check(attackSamples[actor].Count(x=>x.stage=="start")==1,"Attack trace start count");
        var strike=attackSamples[actor].Single(x=>x.stage=="resolve");
        Check(strike.reason=="hit" && strike.damage==damage && strike.inRange && strike.inCone,"Attack strike trace geometry/result");
        Near(observations[actor][16],(100-damage)/100f,"enemy HP observation"); Near(observations[1-actor][15],(100-damage)/100f,"own HP observation");
    }
    private IEnumerator MissCases() {
        for(int actor=0;actor<2;actor++) for(int angle=0;angle<8;angle++) {
            var d=Direction(angle); ResetPair(actor,d); yield return Ticks(2); commands[actor].aim=-d; commands[actor].action=2;
            yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
            Check(attackSamples[actor].Single(x=>x.stage=="resolve").inCone==false,"Aim miss trace"); Check(fighters[1-actor].Health==100 && agents[actor].Hits==0,"Facing-away attack hit"); Near(agents[actor].GetCumulativeReward(),0,"miss reward");
            ResetPair(actor,d,3); yield return Ticks(2); commands[actor].action=2;
            yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
            Check(attackSamples[actor].Single(x=>x.stage=="resolve").inRange==false,"Range miss trace"); Check(fighters[1-actor].Health==100 && agents[actor].Hits==0,"Out-of-range attack hit"); Near(agents[1-actor].GetCumulativeReward(),0,"out-of-range penalty");
        }
    }
    private IEnumerator RotateCase() {
        for(int actor=0;actor<2;actor++) {
            ResetPair(actor,Vector2.right); yield return Ticks(2); commands[actor].aim=Vector2.left; commands[actor].action=2;
            yield return Ticks(1); commands[actor].action=0; yield return Ticks(8); commands[actor].aim=Vector2.right;
            yield return Ticks(30); Check(agents[actor].Hits==1,"Windup aim stayed locked instead of rotating");
        }
    }
    private IEnumerator DodgeCase() {
        for(int actor=0;actor<2;actor++) {
            ResetPair(actor,Vector2.right); yield return Ticks(2); commands[actor].action=2;
            yield return Ticks(1); commands[actor].action=3; commands[actor].move=Vector2.up;
            yield return Ticks(1); commands[actor].action=0; commands[actor].move=Vector2.zero;
            Check(fighters[actor].IsDodging && !fighters[actor].IsWindingUp && !fighters[actor].IsDodgeReady,"Dodge cancellation/state wrong");
            yield return Ticks(2); Near(observations[actor][23],1,"dodge flag"); Near(observations[1-actor][24],1,"opponent dodge flag"); Near(observations[actor][25],0,"cooldown flag");
            yield return Ticks(65); Check(fighters[actor].IsDodgeReady && agents[actor].Hits==0,"Dodge cooldown or cancelled attack wrong");
            ResetPair(actor,Vector2.right); yield return Ticks(2); bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
            agents[1-actor].ConfigureGuidanceRewards(.02f,0f);
            commands[actor].action=2; yield return Ticks(1); commands[actor].action=0; yield return Ticks(15);
            commands[1-actor].action=3; yield return Ticks(1); commands[1-actor].action=0; yield return Ticks(10);
            Check(attackSamples[actor].Single(x=>x.stage=="resolve").reason=="invulnerable","Invulnerability trace");
            Near(agents[1-actor].DodgeReward,.02f,"successful dodge bonus once per strike");
            Check(agents[1-actor].AttacksDodged==1,"avoided strike count");
            agents[1-actor].ConfigureGuidanceRewards(0f,0f);
            Check(fighters[1-actor].Health==100 && agents[actor].Hits==0,"Invulnerable dodge took damage"); Near(agents[actor].GetCumulativeReward(),0,"dodged attack rewarded");
        }
    }
    private IEnumerator TurnGuidanceCase() {
        var field=typeof(ArenaSelfPlayAgent).GetField("turnRateAim",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        for(int actor=0;actor<2;actor++) {
            ResetPair(actor,Vector2.right,4f); yield return Ticks(2);
            bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
            agents[actor].ClearEpisode();
            field.SetValue(agents[actor],true);
            try {
                commands[actor].aim=Vector2.zero; Vector2 initial=fighters[actor].FacingDirection;
                yield return Ticks(10); Near(Vector2.Distance(initial,fighters[actor].FacingDirection),0,"Zero turn must hold direction");
                commands[actor].aim=Vector2.right; yield return Ticks(10);
                float angle=Vector2.SignedAngle(initial,fighters[actor].FacingDirection);
                Check(angle>20 && angle<110,"Turn speed direction/magnitude");
                commands[actor].aim=Vector2.left; yield return Ticks(10);
                Check(Vector2.Angle(initial,fighters[actor].FacingDirection)<10,"Negative turn fails to reverse");
                commands[actor].aim=Vector2.zero;
                agents[actor].ConfigureGuidanceRewards(0,.001f); agents[actor].ConfigureEngagement(.01f,true);
                agents[actor].AwardFacing(1); Near(agents[actor].FacingReward,0,"Far-facing bonus");
                commands[actor].move=Vector2.right; yield return Ticks(1);
                bodies[actor].position+=Vector2.right; agents[actor].AwardApproach();
                Near(agents[actor].ApproachReward,.01f,"Approach progress reward");
                agents[actor].AwardApproach(); Near(agents[actor].ApproachReward,.01f,"Stationary progress farming");
                bodies[actor].position-=Vector2.right; agents[actor].AwardApproach();
                bodies[actor].position+=Vector2.right; agents[actor].AwardApproach();
                Near(agents[actor].ApproachReward,.01f,"Oscillation farming");
                bodies[actor].position=bodies[1-actor].position-Vector2.right; agents[actor].AwardApproach();
                float earned=agents[actor].ApproachReward;
                bodies[actor].position+=Vector2.right*.2f; agents[actor].AwardApproach();
                Near(agents[actor].ApproachReward,earned,"Within-range progress farming");
                fighters[actor].Face(Vector2.right); agents[actor].AwardFacing(1);
                Near(agents[actor].FacingReward,.001f,"Near-facing reward");
                agents[actor].EndArenaEpisode(); Near(agents[actor].ApproachReward,0,"Approach reset");
            } finally { field.SetValue(agents[actor],false); agents[actor].ConfigureGuidanceRewards(0,0); agents[actor].ConfigureEngagement(0,false); }
        }
    }
    private IEnumerator OpponentFrameCase() {
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var relative=typeof(ArenaSelfPlayAgent).GetField("opponentRelative",flags);
        var turning=typeof(ArenaSelfPlayAgent).GetField("turnRateAim",flags);
        Check(new ArenaExperimentSettings().observationFrame==ArenaObservationFrame.World,"Legacy default frame changed");
        Check(JsonUtility.FromJson<ArenaExperimentSettings>("{\"aimControl\":\"turn-rate-v1\"}").observationFrame==ArenaObservationFrame.World,"Legacy JSON frame changed");
        Check(!ArenaObservationFrame.IsValid("unknown"),"Unknown frame accepted");
        Near(ArenaObservationFrame.ToWorld(Vector2.right,Vector2.up).y,1,"Local forward mapping");
        Near(ArenaObservationFrame.ToWorld(Vector2.up,Vector2.up).x,-1,"Local strafe mapping");
        try {
            foreach(var agent in agents) { relative.SetValue(agent,true);turning.SetValue(agent,true); }
            for(int actor=0;actor<2;actor++) for(int angle=0;angle<8;angle++) {
                Vector2 direction=Direction(angle); ResetPair(actor,direction,3f);
                commands[0].aim=commands[1].aim=Vector2.zero;
                bodies[0].position+=new Vector2(1.1f,.4f);bodies[1].position+=new Vector2(1.1f,.4f);
                bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
                yield return Ticks(2);
                var v=(float[])observations[actor].Clone();
                Vector2 own=observedPositions[actor],other=observedOtherPositions[actor],offset=other-own;
                Vector2 axis=offset.normalized;
                Vector2 Project(Vector2 p)=>new Vector2(Vector2.Dot(p,axis),p.y*axis.x-p.x*axis.y);
                Vector2 a=Project(own-(Vector2)bounds.center),b=Project(other-(Vector2)bounds.center);
                Near(v[0],a.x/bounds.extents.magnitude,"local own X");Near(v[1],a.y/bounds.extents.magnitude,"local own Y");
                Near(v[2],b.x/bounds.extents.magnitude,"local opponent X");Near(v[3],b.y/bounds.extents.magnitude,"local opponent Y");
                Near(v[4],3f/bounds.size.magnitude,"forward relative distance");Near(v[5],0,"relative lateral offset");Near(v[6],v[4],"distance consistency");
                Near(v[11],1,"local facing toward opponent");Near(v[12],0,"local facing sideways");Near(v[13],-1,"local opponent facing");
                Check(v.Length==35 && v.All(n=>!float.IsNaN(n)&&!float.IsInfinity(n)),"Opponent observations invalid");
                for(int index=31;index<35;index++) Check(v[index]>=0 && v[index]<=1,"Directional wall ray bounds");
                for(int i=0;i<2;i++) { bodies[i].position=2f*(Vector2)bounds.center-bodies[i].position;fighters[i].Face(-fighters[i].FacingDirection); }
                yield return Ticks(2);
                for(int index=0;index<35;index++) Near(observations[actor][index],v[index],"180-degree invariant observation "+index);
                ResetPair(actor,direction,4f);commands[0].aim=commands[1].aim=Vector2.zero;
                yield return Ticks(2); Vector2 before=bodies[actor].position;Vector2 facing=fighters[actor].FacingDirection;
                commands[actor].move=Vector2.right;yield return Ticks(4);
                Check(Vector2.Dot((bodies[actor].position-before).normalized,direction)>.999f,"Local forward did not approach");
                Near(bodies[actor].linearVelocity.magnitude,5,"Opponent-frame movement speed");
                Vector2 movingAxis=(observedOtherPositions[actor]-observedPositions[actor]).normalized;
                Vector2 expectedVelocity=new Vector2(Vector2.Dot(observedVelocities[actor],movingAxis),observedVelocities[actor].y*movingAxis.x-observedVelocities[actor].x*movingAxis.y)/12f;
                Check(observedVelocities[actor].magnitude>1,"Local velocity fixture remained stationary");
                Near(observations[actor][7],expectedVelocity.x,"Local moving velocity X");Near(observations[actor][8],expectedVelocity.y,"Local moving velocity Y");
                Near(Vector2.Distance(facing,fighters[actor].FacingDirection),0,"Opponent frame auto-aimed");
                commands[actor].move=Vector2.zero;commands[actor].aim=Vector2.right;yield return Ticks(4);
                Check(Vector2.SignedAngle(facing,fighters[actor].FacingDirection)>10,"Explicit opponent-frame turn failed");
            }
            var rectangle=new Bounds(Vector3.zero,new Vector3(12,8,0));
            Near(ArenaObservationFrame.WallDistance(rectangle,new Vector2(1,1),Vector2.right),5,"Right wall ray");
            Near(ArenaObservationFrame.WallDistance(rectangle,new Vector2(1,1),Vector2.up),3,"Upper wall ray");
            Near(ArenaObservationFrame.WallDistance(rectangle,new Vector2(1,1),new Vector2(1,1).normalized),3*Mathf.Sqrt(2),"Diagonal wall ray");
        } finally {
            foreach(var agent in agents) { relative.SetValue(agent,false);turning.SetValue(agent,false); }
        }
    }
    private IEnumerator MissRewardCase() {
        for(int actor=0;actor<2;actor++) {
            agents[actor].ConfigureMissReward(-.005f);
            try {
                foreach(int scenario in new[]{0,1,2}) {
                    ResetPair(actor,Vector2.right,scenario==0?1.4f:3f); yield return Ticks(2);
                    commands[actor].aim=scenario==2?Vector2.right:Vector2.left;
                    commands[actor].action=2; yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
                    Near(agents[actor].MissReward,-.005f,"Single penalty for completed miss");
                    Near(agents[actor].GetCumulativeReward(),-.005f,"Miss reaches learner");
                    Check(agents[actor].MissedSwings==1,"Completed miss count");
                }
                ResetPair(actor,Vector2.right); yield return Ticks(2);
                commands[actor].action=1; yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
                Near(agents[actor].MissReward,0,"Hit received miss penalty");
                Near(agents[actor].GetCumulativeReward(),.045f,"Hit reward changed");
                ResetPair(actor,Vector2.right); yield return Ticks(2);
                commands[actor].action=2; yield return Ticks(1); commands[actor].action=3; yield return Ticks(1); commands[actor].action=0;
                yield return Ticks(35); Near(agents[actor].MissReward,0,"Dodge cancellation penalized");
                Check(agents[actor].MissedSwings==0,"Cancellation counted as completed miss");
                ResetPair(actor,Vector2.right); yield return Ticks(2);
                bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
                commands[actor].action=2; yield return Ticks(1); commands[actor].action=0; yield return Ticks(15);
                commands[1-actor].action=3; yield return Ticks(1); commands[1-actor].action=0; yield return Ticks(10);
                Check(attackSamples[actor].Single(x=>x.stage=="resolve").reason=="invulnerable","Block precondition");
                Near(agents[actor].MissReward,0,"Enemy invulnerability penalized");
                agents[actor].EndArenaEpisode(); Near(agents[actor].MissReward,0,"Miss ledger reset");
                Check(agents[actor].MissedSwings==0,"Miss count reset");
            } finally { agents[actor].ConfigureMissReward(0f); }
        }
    }
    private IEnumerator RangeMissRewardCase() {
        for(int actor=0;actor<2;actor++) {
            agents[actor].ConfigureMissReward(-.01f,true);
            try {
                foreach(int scenario in new[]{0,1,2}) {
                    ResetPair(actor,Vector2.right,scenario==0?1.4f:3f); yield return Ticks(2);
                    commands[actor].aim=scenario==2?Vector2.right:Vector2.left;
                    commands[actor].action=2; yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
                    Near(agents[actor].MissReward,scenario==2?-.01f:0f,"Range-only geometry filter");
                    Near(agents[actor].GetCumulativeReward(),scenario==2?-.01f:0f,"Range reward reaches learner");
                    Check(agents[actor].MissedSwings==1,"Miss statistics retain all completed misses");
                }
                ResetPair(actor,Vector2.right); yield return Ticks(2);
                commands[actor].action=1; yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
                Near(agents[actor].MissReward,0,"Hit excluded"); Near(agents[actor].GetCumulativeReward(),.045f,"Hit reward unchanged");
                ResetPair(actor,Vector2.right,3f); yield return Ticks(2);
                commands[actor].action=2; yield return Ticks(1); commands[actor].action=3; yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
                Near(agents[actor].MissReward,0,"Own dodge cancellation excluded");
                ResetPair(actor,Vector2.right); yield return Ticks(2);
                bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
                commands[actor].action=2; yield return Ticks(1); commands[actor].action=0; yield return Ticks(15);
                commands[1-actor].action=3; yield return Ticks(1); commands[1-actor].action=0; yield return Ticks(10);
                Check(attackSamples[actor].Single(x=>x.stage=="resolve").reason=="invulnerable","Enemy dodge precondition");
                Near(agents[actor].MissReward,0,"Enemy dodge excluded");
                agents[actor].EndArenaEpisode(); Near(agents[actor].MissReward,0,"Range ledger reset");
                agents[actor].ConfigureMissReward(0f,true);
                ResetPair(actor,Vector2.right,3f); yield return Ticks(2);
                commands[actor].action=2; yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
                Near(agents[actor].MissReward,0,"Unchanged control has no penalty");
            } finally { agents[actor].ConfigureMissReward(0f); }
        }
    }
    private IEnumerator EvaluationOpponentCase() {
        var target=fighters.Select(f=>f.GetComponent<TrainingTarget>()).First(t=>t!=null);
        int actor=System.Array.FindIndex(fighters,f=>f.gameObject==target.gameObject);
        var requests=agents.Select(a=>a.GetComponent<DecisionRequester>()).ToArray();
        foreach(string mode in new[]{"stationary","approaching"}) {
            ResetPair(actor,Vector2.right,3f); yield return Ticks(2);
            Vector2 start=bodies[actor].position; float distance=Vector2.Distance(start,bodies[1-actor].position);
            int combatActions=0;
            System.Action<string,int> record=(action,amount)=> { if(new[]{"light","heavy","dodge","heal"}.Contains(action)) combatActions++; };
            fighters[actor].RecordedAction+=record;
            try {
                foreach(var request in requests) request.enabled=false;
                foreach(var agent in agents) agent.enabled=false;
                target.ResetEvaluationTactics(mode); target.enabled=true;
                yield return Ticks(100);
                Check(combatActions==0 && fighters.All(f=>f.Health==100),"Diagnostic opponent used combat actions");
                if(mode=="stationary") Check(Vector2.Distance(start,bodies[actor].position)<.001f,"Stationary target moved");
                else Check(Vector2.Distance(bodies[actor].position,bodies[1-actor].position)<distance-.2f,"Approaching target failed to approach");
            } finally {
                target.enabled=false; target.ResetBaselineTactics(); fighters[actor].RecordedAction-=record;
                foreach(var agent in agents) agent.enabled=true;
                foreach(var request in requests) request.enabled=true;
            }
        }
    }
    [Serializable] private sealed class MirrorFrame {
        public int tick, mirror, phase;
        public bool hurt;
        public double fixedTime;
        public float clock;
        public double[] botTimers, otherTimers;
        public Vector2 botPosition, otherPosition, botVelocity, otherVelocity, botFacing, otherFacing;
        public int botHp, otherHp, botCharges, otherCharges;
        public bool healing, dodging, winding, dodgeReady;
        public float[] observation;
    }
    private IEnumerator BaselineSymmetryCase() {
        var target=fighters.Select(f=>f.GetComponent<TrainingTarget>()).Single(t=>t!=null);
        int bot=Array.FindIndex(fighters,f=>f.gameObject==target.gameObject), other=1-bot;
        var request=agents[bot].GetComponent<DecisionRequester>();
        var health=typeof(MeleeFighter).GetField("<Health>k__BackingField",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        Check(health!=null,"Symmetry fixture cannot set starting HP");
        string[] timerNames={"windupRemaining","recoveryRemaining","healRemaining","dodgeEndsAt","dodgeReadyAt","knockbackEndsAt"};
        var timerFields=timerNames.Select(n=>typeof(MeleeFighter).GetField(n,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)).ToArray();
        double[] Timers(int who)=>timerFields.Select(f=>Convert.ToDouble(f.GetValue(fighters[who]))).ToArray();
        // Repeat after an odd tick offset: absolute clock phase must not change combat.
        foreach(int phase in new[]{0,7}) {
        yield return Ticks(phase);
        foreach(bool hurt in new[]{false,true}) {
            var traces=new List<MirrorFrame>[2];
            var ledgers=new Dictionary<string,int>[2];
            for(int mirror=0;mirror<2;mirror++) {
                float sign=mirror==0?1f:-1f;
                ResetPair(bot,Vector2.right*sign,3f); yield return Ticks(2);
                if(hurt) health.SetValue(fighters[bot],40);
                traces[mirror]=new List<MirrorFrame>(); ledgers[mirror]=new Dictionary<string,int>();
                var ledger=ledgers[mirror];
                Action<string,int> record=(action,amount)=> { ledger[action]=ledger.TryGetValue(action,out int count)?count+1:1; };
                fighters[bot].RecordedAction+=record;
                try {
                    request.enabled=false; agents[bot].enabled=false;
                    target.ResetBaselineTactics(); target.enabled=true;
                    for(int tick=0;tick<300;tick++) {
                        Vector2 delta=bodies[bot].position-bodies[other].position;
                        commands[other].aim=delta;
                        commands[other].move=delta.magnitude>1.3f?delta.normalized:Vector2.zero;
                        commands[other].action=tick%65==0?2:0;
                        yield return Ticks(1);
                        traces[mirror].Add(new MirrorFrame {
                            tick=tick,mirror=mirror,phase=phase,hurt=hurt,fixedTime=Time.fixedTimeAsDouble,clock=Time.time,
                            botTimers=Timers(bot),otherTimers=Timers(other),
                            botPosition=bodies[bot].position-(Vector2)bounds.center, otherPosition=bodies[other].position-(Vector2)bounds.center,
                            botVelocity=bodies[bot].linearVelocity,otherVelocity=bodies[other].linearVelocity,
                            botFacing=fighters[bot].FacingDirection,otherFacing=fighters[other].FacingDirection,
                            botHp=fighters[bot].Health,otherHp=fighters[other].Health,
                            botCharges=fighters[bot].HealCharges,otherCharges=fighters[other].HealCharges,
                            healing=fighters[bot].IsHealing,dodging=fighters[bot].IsDodging,
                            winding=fighters[bot].IsWindingUp,dodgeReady=fighters[bot].IsDodgeReady,
                            observation=(float[])observations[other].Clone()
                        });
                    }
                } finally {
                    target.enabled=false; target.ResetBaselineTactics(); fighters[bot].RecordedAction-=record;
                    agents[bot].enabled=true; request.enabled=true;
                }
            }
            // Preserve both full traces before asserting so the first divergence
            // can be diagnosed without changing tolerances or hiding failures.
            File.AppendAllLines(reportPath+".mirror.jsonl",traces.SelectMany(t=>t).Select(f=>JsonUtility.ToJson(f)));
            Check(ledgers[0].OrderBy(p=>p.Key).SequenceEqual(ledgers[1].OrderBy(p=>p.Key)),"Mirrored baseline action counts differ");
            for(int tick=0;tick<traces[0].Count;tick++) {
                var a=traces[0][tick]; var b=traces[1][tick];
                Vector2 Reflect(Vector2 v)=>new Vector2(-v.x,v.y);
                void Mirror(Vector2 first,Vector2 second,string label)=>Near(Vector2.Distance(Reflect(first),second),0,label+" tick "+tick,.003f);
                Mirror(a.botPosition,b.botPosition,"baseline position"); Mirror(a.otherPosition,b.otherPosition,"other position");
                Mirror(a.botVelocity,b.botVelocity,"baseline velocity"); Mirror(a.otherVelocity,b.otherVelocity,"other velocity");
                Mirror(a.botFacing,b.botFacing,"baseline facing"); Mirror(a.otherFacing,b.otherFacing,"other facing");
                Check(a.botHp==b.botHp && a.otherHp==b.otherHp && a.botCharges==b.botCharges && a.otherCharges==b.otherCharges,"Mirrored HP/heal charges differ tick "+tick);
                Check(a.healing==b.healing && a.dodging==b.dodging && a.winding==b.winding && a.dodgeReady==b.dodgeReady,"Mirrored combat flags differ tick "+tick);
                for(int index=0;index<35;index++) {
                    int source=index==31?32:index==32?31:index;
                    float expected=a.observation[source];
                    if(new[]{0,2,4,7,9,11,13,28,30}.Contains(index)) expected=-expected;
                    Near(b.observation[index],expected,"mirrored observation "+index+" tick "+tick,.003f);
                }
            }
            Check(ledgers[0].ContainsKey(hurt?"heal":"light"),hurt?"Heal symmetry case did not exercise heal":"Attack symmetry case did not exercise light attack");
            if(!hurt) Check(ledgers[0].ContainsKey("dodge"),"Threat symmetry case did not exercise baseline dodge");
        }
    }
    }
    private IEnumerator ApproachDepthCase() {
        for(int actor=0;actor<2;actor++) foreach(float fraction in new[]{1f,.7f}) {
            agents[actor].ConfigureEngagement(.01f,true,fraction);
            try {
                ResetPair(actor,Vector2.right,1.7f); yield return Ticks(2);
                bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
                agents[actor].ClearEpisode();
                commands[actor].move=Vector2.right; yield return Ticks(1);
                bodies[actor].position+=Vector2.right*.3f; agents[actor].AwardApproach();
                float expected=fraction==1f?0f:.003f;
                Near(agents[actor].ApproachReward,expected,"Closer-target progress within reach");
                Near(agents[actor].GetCumulativeReward(),expected,"Approach reaches learner");
                agents[actor].AwardApproach(); Near(agents[actor].ApproachReward,expected,"No stationary farming");
                bodies[actor].position-=Vector2.right*.3f; agents[actor].AwardApproach();
                bodies[actor].position+=Vector2.right*.3f; agents[actor].AwardApproach();
                Near(agents[actor].ApproachReward,expected,"No oscillation farming");
                commands[actor].move=Vector2.zero; yield return Ticks(1);
                bodies[1-actor].position-=Vector2.right*.1f; agents[actor].AwardApproach();
                Near(agents[actor].ApproachReward,expected,"Own toward input required");
                agents[actor].EndArenaEpisode(); Near(agents[actor].ApproachReward,0,"Depth ledger reset");
            } finally { agents[actor].ConfigureEngagement(0,false); }
        }
    }
    private float[] CaptureCues(int actor) {
        var field=typeof(ArenaSelfPlayAgent).GetField("attackCues",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        var legacy=new Unity.MLAgents.Sensors.VectorSensor(35);
        agents[actor].CollectObservations(legacy);
        var sensor=new Unity.MLAgents.Sensors.VectorSensor(39);
        try { field.SetValue(agents[actor],true); agents[actor].CollectObservations(sensor); }
        finally { field.SetValue(agents[actor],false); }
        var get=typeof(Unity.MLAgents.Sensors.VectorSensor).GetMethod("GetObservations",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic); var v=((IEnumerable<float>)get.Invoke(sensor,null)).ToArray(); var old=((IEnumerable<float>)get.Invoke(legacy,null)).ToArray();
        Check(v.Length==39,"Cue observation length");
        for(int i=0;i<35;i++) Near(v[i],old[i],"Unchanged legacy prefix "+i,0f);
        Check(v.All(n=>!float.IsNaN(n)&&!float.IsInfinity(n)),"Finite cue observations");
        return v;
    }
    private IEnumerator EvaluationReflectionCase() {
        var turning=typeof(ArenaSelfPlayAgent).GetField("turnRateAim",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        var movement=typeof(ArenaSelfPlayAgent).GetField("movement",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        Check(JsonUtility.FromJson<ArenaEvaluationProtocol>("{}").policyTransform=="none","Historical protocols stay untransformed");
        Check(!ArenaEvaluationRules.IsBenchmark(new ArenaEvaluationProtocol { policyTransform="reflect-right-start-v1" }),"Transformed policy excluded from benchmark");
        for(int actor=0;actor<2;actor++) for(int angle=0;angle<8;angle++) {
            ResetPair(actor,Direction(angle),3f); yield return Ticks(2);
            commands[actor].aim=Vector2.zero;
            turning.SetValue(agents[actor],true);
            try {
                fighters[actor].Face(Direction(angle+1));fighters[1-actor].Face(Direction(angle+3));
                Check(fighters[actor].TryAttack(false,fighters[actor].FacingDirection),"Own light cue fixture");
                Check(fighters[1-actor].TryAttack(true,fighters[1-actor].FacingDirection),"Other heavy cue fixture");
                yield return Ticks(2);
                bodies[actor].linearVelocity=new Vector2(2f,-1f);bodies[1-actor].linearVelocity=new Vector2(-3f,1.5f);
                var original=CaptureCues(actor);
                agents[actor].SetEvaluationReflection(true);var reflected=CaptureCues(actor);
                for(int index=0;index<39;index++) {
                    int source=index==31?32:index==32?31:index;
                    float expected=original[source];
                    if(new[]{0,2,4,7,9,11,13,28,30}.Contains(index)) expected=-expected;
                    Near(reflected[index],expected,"Reflected39 observation "+index,.00001f);
                }
                Near(reflected[35],1,"Own scalar light identity unchanged");Near(reflected[37],-1,"Opponent scalar heavy identity unchanged");
                Check(reflected[36]>0f && reflected[38]>0f,"Nonzero windup progress exercised");
                agents[actor].SetEvaluationReflection(false);var restored=CaptureCues(actor);
                for(int index=0;index<39;index++) Near(restored[index],original[index],"Disabled wrapper leaves input exact",0f);
                agents[actor].SetEvaluationReflection(true);
                Vector2 before=fighters[actor].FacingDirection;
                var actions=new ActionBuffers(new ActionSegment<float>(new[]{.3f,-.4f,.25f,0f}),new ActionSegment<int>(new[]{0}));
                agents[actor].OnActionReceived(actions);
                Vector2 mapped=(Vector2)movement.GetValue(agents[actor]);
                Near(mapped.x,-.3f,"Reflected world movement X");Near(mapped.y,-.4f,"Unchanged world movement Y");
                float radians=-.25f*360f*Time.fixedDeltaTime*Mathf.Deg2Rad;
                var expectedFacing=new Vector2(before.x*Mathf.Cos(radians)-before.y*Mathf.Sin(radians),before.x*Mathf.Sin(radians)+before.y*Mathf.Cos(radians));
                Near(Vector2.Distance(fighters[actor].FacingDirection,expectedFacing),0,"Reflected signed turn",.00001f);
                var dodge=new ActionBuffers(new ActionSegment<float>(new[]{.3f,-.4f,0f,0f}),new ActionSegment<int>(new[]{3}));
                agents[actor].OnActionReceived(dodge);
                Check(fighters[actor].IsDodging && !fighters[actor].IsWindingUp,"Mapped dodge cancels windup normally");
                Near(Vector2.Distance(fighters[actor].GetMovementVelocity(Vector2.zero).normalized,new Vector2(-.6f,-.8f)),0,"Dodge uses mapped world direction",.00001f);
                Near(agents[actor].LastAimInput.x,0,"Zero turn still holds facing");
            } finally { agents[actor].SetEvaluationReflection(false);turning.SetValue(agents[actor],false); }
        }
    }
    private IEnumerator AttackCueCase() {
        Check(ArenaSelfPlayAgent.CountForSchema(null)==35 && ArenaSelfPlayAgent.CountForSchema("combat-v1")==35 && ArenaSelfPlayAgent.CountForSchema("attack-cues-v2")==39,"Schema dimensions");
        Check(!ArenaSelfPlayAgent.ValidObservationSchema("unknown"),"Unknown schema rejected");
        Check(JsonUtility.FromJson<ArenaExperimentSettings>("{}").observationSchema=="combat-v1","Old settings default preserved");
        for(int actor=0;actor<2;actor++) for(int heavy=0;heavy<2;heavy++) {
            ResetPair(actor,Vector2.right,3f); yield return Ticks(2);
            var idle=CaptureCues(actor); for(int i=35;i<39;i++) Near(idle[i],0,"Idle cue");
            Check(fighters[actor].TryAttack(heavy!=0,Vector2.right),"Cue attack accepted");
            var a=CaptureCues(actor); var b=CaptureCues(1-actor);
            Near(a[35],heavy!=0?-1:1,"Own attack identity"); Near(b[37],a[35],"Opponent identity");
            Near(a[36],0,"Initial windup progress"); Near(b[38],a[36],"Shared windup progress");
            yield return Ticks(3); var later=CaptureCues(actor);
            Check(later[36]>a[36] && later[36]<1,"Progress advances");
            Check(fighters[actor].TryDodge(Vector2.left),"Cue cancellation dodge");
            var canceled=CaptureCues(actor); Near(canceled[35],0,"Canceled type cleared"); Near(canceled[36],0,"Canceled progress cleared");
            ResetPair(actor,Vector2.right,3f); yield return Ticks(2);
            Check(fighters[actor].TryAttack(heavy!=0,Vector2.right),"Resolution cue fixture");
            yield return Ticks(26); var resolved=CaptureCues(actor);
            Near(resolved[35],0,"Resolved type cleared"); Near(resolved[36],0,"Resolved progress cleared");
            ResetPair(actor,Vector2.right,3f); yield return Ticks(2);
            var reset=CaptureCues(actor); for(int i=35;i<39;i++) Near(reset[i],0,"Reset cue cleared");
        }
    }
    private IEnumerator DodgeTelemetryCase() {
        for(int actor=0;actor<2;actor++) {
            var d=new ArenaDodgeDiagnostics();
            Action<string,int> record=(action,amount)=>d.Record(action,fighters[actor],fighters[1-actor]);
            fighters[actor].RecordedAction+=record;
            try {
                ResetPair(actor,Vector2.right,3f); yield return Ticks(2);
                bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
                commands[actor].action=1; yield return Ticks(1); commands[actor].action=0; yield return Ticks(35);
                Check(d.lightReady==1 && d.lightCooling==0,"Ready attack classification");
                ResetPair(actor,Vector2.right,3f); yield return Ticks(2); d=new ArenaDodgeDiagnostics();
                bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
                commands[1-actor].action=3; yield return Ticks(1); commands[1-actor].action=0;
                commands[actor].action=2; yield return Ticks(1); commands[actor].action=0;
                Check(d.heavyCooling==1 && d.heavyReady==0,"Cooling attack classification");
                ResetPair(actor,Vector2.right); yield return Ticks(2); d=new ArenaDodgeDiagnostics();
                bodies[0].constraints=bodies[1].constraints=RigidbodyConstraints2D.FreezeAll;
                commands[1-actor].action=2; yield return Ticks(1); commands[1-actor].action=0; yield return Ticks(17);
                Check(fighters[1-actor].IsAboutToHit(bodies[actor].position,.12f),"Incoming threat fixture");
                d.Sample(fighters[actor],fighters[1-actor]); Check(d.readyThreatTicks==1,"Ready threat sampling");
                commands[actor].action=3; yield return Ticks(1); commands[actor].action=0; yield return Ticks(10);
                Check(d.dodges==1 && d.reactiveDodges==1 && d.invulnerableBlocks==1,"Accepted reactive dodge and block counters");
                Near(agents[actor].GetCumulativeReward(),0,"Telemetry must not change rewards");
                d=new ArenaDodgeDiagnostics(); Check(d.dodges==0 && d.heavyCooling==0,"Fresh telemetry reset");
            } finally { fighters[actor].RecordedAction-=record; }
        }
    }
    private IEnumerator GuidanceCase() {
        for(int actor=0;actor<2;actor++) {
            ResetPair(actor,Vector2.right); yield return Ticks(2);
            agents[actor].ConfigureGuidanceRewards(.02f,.001f);
            var direction=(bodies[1-actor].position-bodies[actor].position).normalized;
            fighters[actor].Face(-direction); agents[actor].AwardFacing(1f);
            Near(agents[actor].FacingReward,0,"Facing away bonus");
            fighters[actor].Face(direction); agents[actor].AwardFacing(1f);
            Near(agents[actor].FacingReward,.001f,"Facing reward per second");
            agents[actor].AwardFacing(60f); Near(agents[actor].FacingReward,.03f,"Facing episode cap");
            Near(agents[actor].GetCumulativeReward(),.03f,"Facing credited to learner");
            agents[actor].EndArenaEpisode(); Near(agents[actor].FacingReward,0,"Facing ledger reset");
            Near(agents[actor].DodgeReward,0,"Dodge ledger reset");
            agents[actor].ConfigureGuidanceRewards(0f,0f);
        }
    }
    private IEnumerator HealCase() {
        for(int actor=0;actor<2;actor++) {
            int enemy=1-actor; ResetPair(actor,Vector2.right); yield return Ticks(2);
            commands[enemy].action=2; yield return Ticks(1); commands[enemy].action=0; yield return Ticks(40);
            Check(fighters[actor].Health==70,"Heal precondition damage"); float before=agents[actor].GetCumulativeReward();
            commands[actor].action=4; yield return Ticks(1); commands[actor].action=0; yield return Ticks(2);
            Check(fighters[actor].IsHealing && fighters[actor].HealCharges==1,"Heal action/charges");
            Near(observations[actor][21],1,"heal flag"); Near(observations[enemy][22],1,"opponent heal flag"); Near(observations[enemy][18],.5f,"opponent charges");
            yield return Ticks(70); Check(fighters[actor].Health==100 && !fighters[actor].IsHealing,"Heal completion"); Near(agents[actor].GetCumulativeReward(),before,"Unconfigured heal bonus");
            // Damage again, then cancel healing through the dodge action.
            bodies[actor].position=(Vector2)bounds.center-Vector2.right*.7f; bodies[enemy].position=(Vector2)bounds.center+Vector2.right*.7f;
            commands[enemy].action=2; yield return Ticks(1); commands[enemy].action=0; yield return Ticks(40);
            Check(fighters[actor].Health==70,"Cancel-heal precondition"); commands[actor].action=4;
            yield return Ticks(1); commands[actor].action=3; yield return Ticks(1); commands[actor].action=0;
            Check(!fighters[actor].IsHealing && fighters[actor].IsDodging && fighters[actor].HealCharges==0,"Dodge failed to cancel heal");
            yield return Ticks(70); Check(fighters[actor].Health==70,"Cancelled heal restored HP");
        }
    }
    private IEnumerator KnockoutCase() {
        for(int actor=0;actor<2;actor++) {
            ResetPair(actor,Vector2.right); yield return Ticks(2);
            for(int hit=0;hit<4;hit++) {
                bodies[actor].position=(Vector2)bounds.center-Vector2.right*.7f; bodies[1-actor].position=(Vector2)bounds.center+Vector2.right*.7f;
                commands[actor].action=2; yield return Ticks(1); commands[actor].action=0; yield return Ticks(65);
            }
            Check(fighters[1-actor].Health==0 && agents[actor].Hits==4,"Knockout did not complete");
            Near(agents[actor].DamageReward,.3f,"Overkill must clip at remaining HP"); Near(agents[1-actor].DamageReward,-.3f,"Overkill penalty");
            var outcome=ArenaSelfPlayArena.AwardTerminal(agents[0],agents[1],fighters[0].Health,fighters[1].Health,1f,rewards);
            Check(outcome.label==(actor==0?"Team0Win":"Team1Win"),"Winner routed incorrectly");
            Near(agents[actor].GetCumulativeReward(),1.3f,"Win replaced damage rewards"); Near(agents[1-actor].GetCumulativeReward(),-1.3f,"Loss replaced damage rewards");
            ResetPair(actor,Vector2.right); yield return Ticks(2);
            Near(agents[0].GetCumulativeReward(),0,"episode reward reset"); Near(agents[1].DamageReward,0,"damage ledger reset"); Check(fighters.All(f=>f.Health==100 && f.HealCharges==2),"fighter reset");
        }
    }
    private IEnumerator TimeoutCase() {
        ResetPair(0,Vector2.right); yield return Ticks(2); commands[0].action=1;
        yield return Ticks(1); commands[0].action=0; yield return Ticks(35);
        var outcome=ArenaSelfPlayArena.AwardTerminal(agents[0],agents[1],fighters[0].Health,fighters[1].Health,30f,rewards);
        Check(outcome.label=="TimeoutBothLose","Timeout outcome"); Near(agents[0].GetCumulativeReward(),-.955f,"timeout attacker total"); Near(agents[1].GetCumulativeReward(),-1.045f,"timeout recipient total");
    }
    private void CaptureError(string condition,string stack,LogType type) { if(type==LogType.Error || type==LogType.Exception) pendingError=condition+"\n"+stack; }
    private void Save() { Directory.CreateDirectory(Path.GetDirectoryName(reportPath)); File.WriteAllText(reportPath,JsonUtility.ToJson(report,true)); }
    private void Restore() {
        if(restored) return; restored=true;
        SceneManager.sceneLoaded-=PrepareScene; Application.logMessageReceived-=CaptureError;
        CommunicatorFactory.Enabled=oldCommunicator; Application.runInBackground=oldBackground;
        Time.timeScale=oldScale; Time.fixedDeltaTime=oldFixed; Time.captureFramerate=oldCapture; Application.targetFrameRate=oldFrameRate;
    }
    private void OnDestroy() {
        ready=false;
        if(!finished && report!=null) { report.state="cancelled"; report.error+="Check interrupted before completion."; report.finishedUtc=DateTime.UtcNow.ToString("O"); report.cases=results.ToArray(); Save(); }
        Restore(); if(current==this) current=null;
    }
    private void OnGUI() {
        GUI.depth=-100; GUILayout.BeginArea(new Rect(15,15,800,80),GUI.skin.box);
        GUILayout.Label("Learning interface check: " + activeCase); GUILayout.Label(results.Count+" cases finished; no training or demonstrations. Results: "+reportPath); GUILayout.EndArea();
    }
}

