using System;
using System.IO;
using UnityEngine;

[DefaultExecutionOrder(200)]
public sealed class ArenaMatchRecorder : MonoBehaviour
{
    private ArenaRound round;
    private MeleeFighter human, bot;
    private ArenaMatchRecord match;
    private StreamWriter states, events;
    private float startedAt, nextFlush;
    private int tick;
    private bool finished;
    public string Error { get; private set; }

    public void Initialize(ArenaRound arenaRound, MeleeFighter player, MeleeFighter opponent)
    {
        round = arenaRound; human = player; bot = opponent;
        round.RoundEnded += End;
        round.RoundReset += Restart;
        human.RecordedAction += HumanAction;
        bot.RecordedAction += BotAction;
        Begin();
    }

    private void Begin()
    {
        finished = false; tick = 0; Error = null; match = null;
        startedAt = Time.fixedTime; nextFlush = startedAt + 1f;
        try
        {
            string runId = ArenaExperimentStore.EnsureGameplayRun();
            var settings = ArenaExperimentStore.Load(runId);
            var trained = round.GetComponent<ArenaTrainedOpponent>();
            match = new ArenaMatchRecord { matchId = Guid.NewGuid().ToString("N"), runId = runId,
                startedUtc = DateTime.UtcNow.ToString("O"), checkpoint = settings.checkpoint,
                context = trained != null ? "human-vs-frozen-policy" : "human-vs-scripted",
                policyRunId = trained != null ? ArenaTrainedOpponent.SourceRun : "",
                policySha256 = trained != null ? ArenaTrainedOpponent.ModelSha256 : "",
                policyTransform = trained != null ? ArenaTrainedOpponent.Transform : "none",
                policyReflectedWorldX = trained != null && trained.Reflected,
                opponent = trained != null ? "Trained AI (5M, mirrored)" : bot.GetComponent<TrainingTarget>()?.IsBaseline == true ? "Baseline Bot" : "Sparring Partner",
                fixedDeltaTime = Time.fixedDeltaTime, humanMaxHp = human.MaxHealth, opponentMaxHp = bot.MaxHealth };
            string folder = ArenaExperimentStore.RunPath(runId);
            states = new StreamWriter(Path.Combine(folder, match.matchId + "-states.jsonl"));
            events = new StreamWriter(Path.Combine(folder, match.matchId + "-events.jsonl"));
            WriteFrame();
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
        { Fail(error); }
    }

    private void FixedUpdate()
    {
        if (finished || match == null || states == null) return;
        WriteFrame();
        if (Time.fixedTime >= nextFlush)
        {
            try { states?.Flush(); events?.Flush(); }
            catch (IOException error) { Fail(error); }
            nextFlush = Time.fixedTime + 1f;
        }
    }

    private static ArenaFighterState State(MeleeFighter fighter)
    {
        var body = fighter.GetComponent<Rigidbody2D>();
        return new ArenaFighterState { x = body.position.x, y = body.position.y,
            vx = body.linearVelocity.x, vy = body.linearVelocity.y,
            facingX = fighter.FacingDirection.x, facingY = fighter.FacingDirection.y,
            moveX = fighter.LastMovementInput.x, moveY = fighter.LastMovementInput.y,
            hp = fighter.Health, healCharges = fighter.HealCharges,
            windingUp = fighter.IsWindingUp, healing = fighter.IsHealing,
            dodging = fighter.IsDodging, dodgeReady = fighter.IsDodgeReady };
    }

    private void WriteFrame()
    {
        if (states == null) return;
        try
        {
            states.WriteLine(JsonUtility.ToJson(new ArenaStateFrame { matchId = match.matchId,
                tick = tick++, seconds = Time.fixedTime - startedAt, human = State(human), bot = State(bot) }));
        }
        catch (IOException error) { Fail(error); }
    }

    private void HumanAction(string action, int amount) => Record("human", match?.human, action, amount);
    private void BotAction(string action, int amount) => Record("bot", match?.bot, action, amount);

    private void Record(string fighter, ArenaFightStats stats, string action, int amount)
    {
        if (finished || stats == null) return;
        stats.Record(action, amount);
        try
        {
            events?.WriteLine(JsonUtility.ToJson(new ArenaRecordedEvent { matchId = match.matchId,
                fighter = fighter, action = action, amount = amount, seconds = Time.fixedTime - startedAt }));
        }
        catch (IOException error) { Fail(error); }
    }

    private void End(ArenaRound.Outcome outcome)
    {
        if (finished) return;
        WriteFrame();
        Finish("completed", outcome.ToString(), outcome == ArenaRound.Outcome.PlayerWin || outcome == ArenaRound.Outcome.DoubleKnockout,
            outcome == ArenaRound.Outcome.OpponentWin || outcome == ArenaRound.Outcome.DoubleKnockout);
    }

    private void Restart()
    {
        if (!finished) Finish("aborted", "Restarted", false, false);
        CloseStreams();
        Begin();
    }

    private void Finish(string status, string outcome, bool humanWin, bool botWin)
    {
        if (finished || match == null) return;
        finished = true;
        match.outcome = outcome; match.humanWin = humanWin; match.opponentWin = botWin;
        match.seconds = Time.fixedTime - startedAt;
        match.humanHp = human.Health; match.opponentHp = bot.Health;
        match.endedUtc = DateTime.UtcNow.ToString("O");
        CloseStreams();
        match.status = Error == null ? status : "recording-error";
        if (!ArenaExperimentStore.TryAppend(match.runId, "matches.jsonl", match))
            Error = ArenaExperimentStore.LastError;
    }

    private void Fail(Exception error)
    {
        Error = error.Message;
        Debug.LogWarning("Match recording failed: " + error.Message);
        CloseStreams();
    }

    private void CloseStreams()
    {
        try { states?.Dispose(); }
        catch (IOException error) { Error = error.Message; }
        finally { states = null; }
        try { events?.Dispose(); }
        catch (IOException error) { Error = error.Message; }
        finally { events = null; }
    }

    private void OnDisable()
    {
        if (round == null) return;
        if (!finished) Finish("aborted", "LeftArena", false, false);
        CloseStreams();
        round.RoundEnded -= End; round.RoundReset -= Restart;
        human.RecordedAction -= HumanAction; bot.RecordedAction -= BotAction;
    }
}
