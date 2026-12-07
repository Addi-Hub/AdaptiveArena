using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.MLAgents;
using UnityEngine;
using UnityEngine.SceneManagement;

// Owns one new adaptive session. All exported versions remain separate from the frozen baseline.
public sealed class ArenaAdaptiveSession : MonoBehaviour
{
    public static ArenaAdaptiveSession Active { get; private set; }
    public const float SidebarWidth = 224f;
    private System.Diagnostics.Process trainer;
    private volatile bool listening;
    private ArenaAdaptiveOpponent opponent;
    private string resumeFrom;
    private int seed;
    private string folder, error, lastState="Starting Python trainer…";
    private int wins, losses, doubles, updates, samples, version;
    private readonly Queue<bool> recent=new Queue<bool>();
    private bool closing, enteredArena, previousCommunicator;
    private float previousScale, previousFixed;
    private GUIStyle text, sidebarText;
    private Camera arenaCamera;
    private Rect originalCameraRect;
    private float originalCameraSize, originalCameraAspect;
    private int layoutWidth, layoutHeight;

    [Serializable] private sealed class Summary {
        public string scope="human-vs-adaptive-sampled-policy", sourceRun=ArenaTrainedOpponent.SourceRun;
        public string transform=ArenaTrainedOpponent.Transform, status, error;
        public int aiWins, aiLosses, doubleKnockouts, updates, version, lastUpdateSamples;
        public bool resumeSupported=true;
        public string resumeFrom;
        public int seed;
        public bool[] recentWins;
    }
    public static void StartNew(string savedVersion=null)
    {
        if(Active!=null) return;
        var owner=new GameObject("Adaptive player session").AddComponent<ArenaAdaptiveSession>();
        owner.resumeFrom=savedVersion;
        Active=owner;DontDestroyOnLoad(owner.gameObject);owner.StartCoroutine(owner.Launch());
    }
    [Serializable] private sealed class Commit { public int version; }
    [Serializable] private sealed class SavedFinish { public string kind,outcome; }
    public static string[] SavedVersions()
    {
        string root=Path.Combine(Application.persistentDataPath,"PlayerAdaptation");
        var saved=(!Directory.Exists(root) ? new string[0] : Directory.GetDirectories(root)).OrderByDescending(Path.GetFileName)
            .Select(d=>Path.Combine(d,"trainer")).Where(Directory.Exists)
            .Select(d=>Directory.GetDirectories(d,"version-*").Where(v=>File.Exists(Path.Combine(v,"COMMITTED.json"))).OrderByDescending(Path.GetFileName).FirstOrDefault())
            .Where(d=>d!=null);
        var packaged=Directory.Exists(ArenaModelPaths.PackagedTrainer)
            ? Directory.GetDirectories(ArenaModelPaths.PackagedTrainer,"version-*").Where(v=>File.Exists(Path.Combine(v,"COMMITTED.json"))).OrderByDescending(Path.GetFileName).Take(1)
            : Enumerable.Empty<string>();
        return saved.Concat(packaged).ToArray();
    }
    private void RestoreSummary()
    {
        if(resumeFrom==null) return;
        resumeFrom=Path.GetFullPath(resumeFrom);
        version=JsonUtility.FromJson<Commit>(File.ReadAllText(Path.Combine(resumeFrom,"COMMITTED.json"))).version;
        string parent=Path.GetDirectoryName(Path.GetDirectoryName(resumeFrom));
        var saved=JsonUtility.FromJson<Summary>(File.ReadAllText(Path.Combine(parent,"session.json")));
        if(saved.version!=version || saved.scope!="human-vs-adaptive-sampled-policy" || saved.sourceRun!=ArenaTrainedOpponent.SourceRun || saved.transform!=ArenaTrainedOpponent.Transform)
            throw new InvalidDataException("Saved session summary does not match the selected version.");
        wins=saved.aiWins;losses=saved.aiLosses;doubles=saved.doubleKnockouts;updates=saved.updates;samples=saved.lastUpdateSamples;
        // Reconstruct the prior rolling window from immutable completed outcomes.
        if(saved.recentWins!=null) foreach(bool win in saved.recentWins.Skip(Math.Max(0,saved.recentWins.Length-10))) recent.Enqueue(win);
        else foreach(string line in File.ReadLines(Path.Combine(parent,"trainer/rollouts.jsonl"))) {
            var row=JsonUtility.FromJson<SavedFinish>(line);
            if(row.kind=="finish") {recent.Enqueue(row.outcome!="AILoss");while(recent.Count>10) recent.Dequeue();}
        }
    }
    private IEnumerator Launch()
    {
        previousScale=Time.timeScale;previousFixed=Time.fixedDeltaTime;previousCommunicator=CommunicatorFactory.Enabled;
        try {
            if(ArenaSelfPlaySession.Busy || ArenaEvaluationSession.Busy || ArenaLearningInterfaceChecks.Busy ||
               (Academy.IsInitialized && Academy.Instance.IsCommunicatorOn))
                throw new InvalidOperationException("Stop the research trainer and re-enter Play Mode first.");
            string python=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"anaconda3/envs/adaptive-arena/python.exe");
            string script=Path.Combine(Path.GetDirectoryName(Application.dataPath),"training/adaptive_bridge.py");
            string source=ArenaModelPaths.SourceCheckpoint;
            if(!File.Exists(python) || !File.Exists(script) || !File.Exists(source))
                throw new FileNotFoundException("Adaptive Python environment, bridge or original trainable checkpoint is missing.");
            RestoreSummary();seed=Guid.NewGuid().GetHashCode() & int.MaxValue;
            folder=Path.Combine(Application.persistentDataPath,"PlayerAdaptation",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(folder);Save();
            trainer=new System.Diagnostics.Process {StartInfo=new System.Diagnostics.ProcessStartInfo {
                FileName=python,Arguments="\""+script+"\" --checkpoint \""+source+"\" --output \""+Path.Combine(folder,"trainer")+"\" --port 5017 --seed "+seed+(resumeFrom==null ? "" : " --resume-from \""+resumeFrom+"\""),
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden,
                RedirectStandardOutput=true,RedirectStandardError=true }};
            trainer.OutputDataReceived+=(s,e)=>{if(e.Data!=null) {File.AppendAllText(Path.Combine(folder,"trainer-stdout.log"),e.Data+"\n");if(e.Data.Contains("listening on")) listening=true;}};
            trainer.ErrorDataReceived+=(s,e)=>{if(e.Data!=null) File.AppendAllText(Path.Combine(folder,"trainer-stderr.log"),e.Data+"\n");};
            trainer.Start();trainer.BeginOutputReadLine();trainer.BeginErrorReadLine();
        } catch(Exception ex) {error=ex.Message;Save();}
        float deadline=Time.realtimeSinceStartup+30f;
        while(error==null && !listening && !trainer.HasExited && Time.realtimeSinceStartup<deadline) yield return null;
        if(error!=null) yield break;
        if(!listening) {error="Trainer did not become ready. See saved trainer logs.";Save();yield break;}
        CommunicatorFactory.Enabled=false;Time.timeScale=1f;Time.fixedDeltaTime=.02f;
        lastState="Playing — sampled policy, learns after AI losses";Save();
        SceneManager.sceneLoaded+=SceneLoaded;
        SceneManager.LoadScene("Arena");
    }
    private void SceneLoaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.name=="Arena") enteredArena=true;
        else if(enteredArena) Close(false);
    }
    public void Attach(ArenaRound round,MeleeFighter human,MeleeFighter bot)
    {
        try {
            var floor=FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Single(s=>s.name=="Floor" && s.gameObject.scene==round.gameObject.scene);
            opponent=round.gameObject.AddComponent<ArenaAdaptiveOpponent>();
            opponent.Initialize(round,human,bot,floor.bounds,Path.Combine(folder,"unity.jsonl"),initialVersion:version);
            opponent.Completed+=Completed;
            arenaCamera=FindObjectsByType<Camera>(FindObjectsSortMode.None).Single(c=>c.enabled && c.gameObject.scene==round.gameObject.scene);
            originalCameraRect=arenaCamera.rect;originalCameraSize=arenaCamera.orthographicSize;originalCameraAspect=arenaCamera.aspect;
            UpdateArenaViewport();
        } catch(Exception ex) {error=ex.Message;human.EndRound();bot.EndRound();Save();}
    }
    private void Completed(ArenaRound.Outcome outcome,ArenaAdaptiveConnection.Reply reply)
    {
        bool aiWin=outcome!=ArenaRound.Outcome.PlayerWin;
        if(outcome==ArenaRound.Outcome.DoubleKnockout) doubles++;
        else if(aiWin) wins++; else losses++;
        recent.Enqueue(aiWin);while(recent.Count>10) recent.Dequeue();
        version=reply.version;if(reply.updated) {updates++;samples=reply.samples;}
        lastState=reply.updated ? "Update saved — next fight uses version "+version : reply.state=="insufficient-data" ? "Loss recorded — more completed transitions needed" : "Fight recorded — no update";
        Save();
    }
    private void UpdateArenaViewport()
    {
        if(arenaCamera==null || Screen.width<=0 || Screen.height<=0) return;
        layoutWidth=Screen.width;layoutHeight=Screen.height;
        float scale=Mathf.Min(Screen.width/960f,Screen.height/540f);
        float reserved=SidebarWidth*scale;
        arenaCamera.rect=new Rect(0,0,Mathf.Max(.1f,1f-reserved/Screen.width),1);
        // Preserve the original visible world extents when the viewport becomes narrower.
        if(arenaCamera.orthographic) arenaCamera.orthographicSize=originalCameraSize*Mathf.Max(1f,originalCameraAspect/arenaCamera.aspect);
    }
    private void Update()
    {
        if(arenaCamera!=null && (layoutWidth!=Screen.width || layoutHeight!=Screen.height)) UpdateArenaViewport();
        if(opponent!=null && opponent.Error!=null && error==null) {error=opponent.Error;Save();}
        if(enteredArena && !closing && error==null && trainer!=null && trainer.HasExited) {error="Trainer exited. End the session and check its saved logs.";Save();}
    }
    private void Save()
    {
        if(folder==null) return;
        File.WriteAllText(Path.Combine(folder,"session.json"),JsonUtility.ToJson(new Summary {status=lastState,error=error,aiWins=wins,aiLosses=losses,doubleKnockouts=doubles,updates=updates,version=version,lastUpdateSamples=samples,resumeFrom=resumeFrom,seed=seed,recentWins=recent.ToArray()},true));
    }
    private void OnGUI()
    {
        text??=new GUIStyle(GUI.skin.label) {fontSize=16,wordWrap=true};text.normal.textColor=Color.white;
        float scale=Mathf.Min(Screen.width/960f,Screen.height/540f);if(scale<=0) return;
        var previous=GUI.matrix;GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1))*previous;
        float width=Screen.width/scale,height=Screen.height/scale;
        if(enteredArena) {
            int previousDepth=GUI.depth;GUI.depth=10; // Sidebar background stays behind the combat HUD.
            DrawSidebar(width,height);GUI.depth=previousDepth;GUI.matrix=previous;return;
        }
        Rect panel=enteredArena ? new Rect(16,height-142,width-32,130) : new Rect(100,140,width-200,275);
        var color=GUI.color;GUI.color=new Color(.025f,.04f,.065f,.97f);GUI.DrawTexture(panel,Texture2D.whiteTexture);GUI.color=color;
        string record=recent.Count==0 ? "No completed fights" : $"Last {recent.Count}: {recent.Count(x=>x)} AI wins (double KO counts as both win)";
        GUI.Label(new Rect(panel.x+12,panel.y+6,panel.width-24,67),
            $"ADAPTIVE AI | Version {version} | Updates {updates} | Last update samples {samples}\n"+
            $"AI wins {wins} / losses {losses} / double KO {doubles} | {record}\n"+(error??lastState),text);
        if(!enteredArena) GUI.Label(new Rect(panel.x+12,panel.y+85,panel.width-24,75),(resumeFrom==null ? "Preparing a new session. Keep Unity running.\n" : "Restoring saved model and optimizer. Keep Unity running.\n")+(folder??""),text);
        if(GUI.Button(new Rect(panel.x+12,panel.yMax-43,150,30),enteredArena ? "End session / menu":"Cancel / back")) Close(enteredArena);
        if(folder!=null && GUI.Button(new Rect(panel.x+174,panel.yMax-43,150,30),"Open saved results")) Application.OpenURL(new Uri(folder+Path.DirectorySeparatorChar).AbsoluteUri);
        GUI.Label(new Rect(panel.x+340,panel.yMax-45,panel.width-355,40),"R: restart | Esc: end | Updates may briefly pause the game",text);
        GUI.matrix=previous;
    }
    private void DrawSidebar(float width,float height)
    {
        sidebarText??=new GUIStyle(text) {fontSize=14};
        var backgroundColor=GUI.color;GUI.color=new Color(.025f,.04f,.065f,1f);
        GUI.DrawTexture(new Rect(width-SidebarWidth,0,SidebarWidth,height),Texture2D.whiteTexture);GUI.color=backgroundColor;
        Rect panel=new Rect(width-212,112,200,height-124);
        var color=GUI.color;GUI.color=new Color(.025f,.04f,.065f,.98f);GUI.DrawTexture(panel,Texture2D.whiteTexture);GUI.color=color;
        float x=panel.x+12,w=panel.width-24;
        GUI.Label(new Rect(x,panel.y+8,w,25),"ADAPTIVE AI",text);
        string record=recent.Count==0 ? "No completed fights" : $"Last {recent.Count}: {recent.Count(v=>v)} AI wins";
        GUI.Label(new Rect(x,panel.y+40,w,120),$"Model version: {version}\nUpdates: {updates}\nLast update: {samples} samples\nAI wins: {wins}  Losses: {losses}\nDouble KO: {doubles}\n{record}",sidebarText);
        GUI.Label(new Rect(x,panel.y+167,w,95),error??lastState,sidebarText);
        GUI.Label(new Rect(x,panel.yMax-164,w,80),"R: restart / next fight\nEsc: end session\nUpdates pause play briefly.",sidebarText);
        if(GUI.Button(new Rect(x,panel.yMax-76,w,30),"Open saved results") && folder!=null) Application.OpenURL(new Uri(folder+Path.DirectorySeparatorChar).AbsoluteUri);
        if(GUI.Button(new Rect(x,panel.yMax-38,w,30),"End session / menu")) Close(true);
    }
    private void Close(bool loadMenu)
    {
        if(closing) return;closing=true;StopAllCoroutines();
        SceneManager.sceneLoaded-=SceneLoaded;
        try {if(opponent!=null) {opponent.Completed-=Completed;opponent.Shutdown();}} catch(Exception ex) {error=ex.Message;}
        if(arenaCamera!=null) {arenaCamera.rect=originalCameraRect;arenaCamera.orthographicSize=originalCameraSize;}
        lastState="Session ended; artifacts retained";Save();StopTrainer();
        Time.timeScale=previousScale;Time.fixedDeltaTime=previousFixed;CommunicatorFactory.Enabled=previousCommunicator;
        Active=null;if(loadMenu) SceneManager.LoadScene(ArenaMainMenu.SceneName);Destroy(gameObject);
    }
    private void StopTrainer()
    {
        if(trainer==null) return;
        try {if(!trainer.HasExited && !trainer.WaitForExit(1500)) trainer.Kill();} catch(InvalidOperationException) { }
        trainer.Dispose();trainer=null;
    }
    private void OnDestroy() {if(!closing) Close(false);}
}
