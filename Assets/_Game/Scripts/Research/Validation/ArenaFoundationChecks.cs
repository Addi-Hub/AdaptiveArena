#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run with -batchmode -executeMethod ArenaFoundationChecks.Run. Uses isolated test storage.
public static class ArenaFoundationChecks
{
    private static void Assert(bool condition, string message)
    { if (!condition) throw new Exception(message); }
    private static void Set(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);
    private static void Call(object target, string name) =>
        target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, null);
    private static void Hp(MeleeFighter target, int hp) => Set(target, "<Health>k__BackingField", hp);

    public static void Run()
    {
        string output = Environment.GetEnvironmentVariable("ARENA_FOUNDATION_CHECK_ROOT");
        if (string.IsNullOrEmpty(output)) throw new Exception("Set ARENA_FOUNDATION_CHECK_ROOT to a test output directory.");
        string isolated = Path.Combine(output, "fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolated);
        ArenaExperimentStore.TestRoot = isolated;
        GameObject a = null, b = null;
        try
        {
            var empty = ArenaExperimentStore.Snapshot();
            Assert(empty.runs.Length == 0, "Expected empty state");
            ArenaNotebookExporter.Export(empty, Path.Combine(output, "AdaptiveArena-empty-master.ipynb"));
            var settings = new ArenaExperimentSettings { mode = "gameplay-recording", reasoning = "Quotes: \"test\"; newlines\nUnicode: \u2192" };
            Assert(settings.Validate(out _), "Default settings invalid");
            settings.learningRate = float.NaN;
            Assert(!settings.Validate(out _), "Nonfinite setting accepted");
            settings.learningRate = .0003f;
            settings.bufferSize = settings.batchSize + 1;
            Assert(!settings.Validate(out _), "Nonmultiple buffer accepted");
            settings.bufferSize = 10240;
            string run = ArenaExperimentStore.Create(settings);
            Assert(settings.id == null, "Create mutated draft settings");
            Assert(ArenaExperimentStore.Load(run).reasoning == settings.reasoning, "Settings failed round trip");
            ArenaExperimentStore.SaveNotes(run, "Reviewed rationale", "Insufficient evidence to claim optimality");
            Assert(ArenaExperimentStore.Load(run).reasoning == "Reviewed rationale", "Notes failed to save");
            try { ArenaExperimentStore.RunPath("../escape"); throw new Exception("Traversal accepted"); }
            catch (ArgumentException) { }

            a = new GameObject("Test human", typeof(Rigidbody2D), typeof(SpriteRenderer), typeof(MeleeFighter));
            b = new GameObject("Test bot", typeof(Rigidbody2D), typeof(SpriteRenderer), typeof(MeleeFighter));
            var human = a.GetComponent<MeleeFighter>(); var bot = b.GetComponent<MeleeFighter>();
            Set(human, "opponent", bot); Set(bot, "opponent", human);
            // Normal MonoBehaviour Awake is not invoked by edit-mode construction.
            Call(human, "Awake"); Call(bot, "Awake");
            b.GetComponent<Rigidbody2D>().position = Vector2.right;
            var round = a.AddComponent<ArenaRound>(); Set(round, "player", human); Set(round, "opponent", bot);
            var recorder = a.AddComponent<ArenaMatchRecorder>(); recorder.Initialize(round, human, bot);

            Assert(human.TryAttack(false, Vector2.right), "Light attack rejected");
            Set(human, "windupRemaining", .0001f); Call(human, "FixedUpdate");
            Assert(bot.Health == 85, "Light attack did not deal 15 HP");
            Assert(bot.TryHeal(), "Bot heal rejected"); Set(bot, "healRemaining", .0001f); Call(bot, "FixedUpdate");
            Assert(bot.Health == 100, "Heal did not cap to max HP");
            Set(human, "recoveryRemaining", 0f);
            Assert(human.TryAttack(true, Vector2.right), "Heavy attack rejected");
            Assert(human.TryDodge(Vector2.left), "Attack cancel dodge rejected");
            Set(human, "dodgeEndsAt", 0f); Set(human, "dodgeReadyAt", 0f); Hp(human, 50);
            Assert(human.TryHeal(), "Human heal rejected");
            Assert(human.TryDodge(Vector2.left), "Heal cancel dodge rejected");
            Assert(human.Health == 50 && human.HealCharges == 1, "Canceled heal restored HP or refunded charge");
            Call(recorder, "FixedUpdate");
            // Untimed gameplay stays active even with no combat.
            Call(round, "FixedUpdate"); Assert(round.Result == ArenaRound.Outcome.InProgress, "Unexpected timeout");
            Hp(human, 0); Hp(bot, 0); Call(round, "FixedUpdate");
            var matches = ArenaExperimentStore.ReadLines<ArenaMatchRecord>(run, "matches.jsonl");
            Assert(matches.Length == 1 && matches[0].humanWin && matches[0].opponentWin, "Double KO win policy failed");
            Assert(matches[0].human.damageDealt == 15 && matches[0].bot.damageTaken == 15, "Actual damage counters failed");
            Assert(matches[0].bot.hpHealed == 15, "Overheal counted");
            Assert(matches[0].human.attacksCancelled == 1 && matches[0].human.healsCancelled == 1, "Cancellation counters failed");
            Assert(matches[0].human.heavyAttacks == 1 && matches[0].human.lightAttacks == 1, "Attack counters failed");
            round.ResetRound(); Call(recorder, "FixedUpdate"); round.ResetRound();
            recorder.enabled = false; Call(recorder, "OnDisable");
            matches = ArenaExperimentStore.ReadLines<ArenaMatchRecord>(run, "matches.jsonl");
            Assert(matches.Length == 3 && matches.Count(m => m.status == "completed") == 1, "Restart/exit classification failed");
            var frames = ArenaExperimentStore.ReadLines<ArenaStateFrame>(run, matches[0].matchId + "-states.jsonl");
            Assert(frames.Length >= 2 && frames[0].human.hp == 100, "State recording missing");
            var events = ArenaExperimentStore.ReadLines<ArenaRecordedEvent>(run, matches[0].matchId + "-events.jsonl");
            Assert(events.Any(e => e.action == "hit" && e.amount == 15), "Hit event missing");
            ArenaExperimentStore.TryAppend(run, "metrics.jsonl", new ArenaMetric { step = 10, metric = "test/fixture", value = .5f });
            ArenaNotebookExporter.Export(ArenaExperimentStore.Snapshot(), Path.Combine(output, "AdaptiveArena-fixture-master.ipynb"));
            string path = Path.Combine(ArenaExperimentStore.RunPath(run), "matches.jsonl");
            File.AppendAllText(path, "{broken json\n");
            bool rejected = false;
            try { ArenaExperimentStore.ReadLines<ArenaMatchRecord>(run, "matches.jsonl"); }
            catch (ArgumentException) { rejected = true; }
            Assert(rejected, "Corrupt input silently accepted");
            File.WriteAllText(Path.Combine(output, "foundation-checks.txt"), "PASS: settings, notes, input validation, combat telemetry, healing, cancellation, double KO, restart/exit, state frames, notebook export.");
            Debug.Log("ARENA FOUNDATION CHECKS PASSED");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            File.WriteAllText(Path.Combine(output, "foundation-checks.txt"), "FAIL: " + error);
            EditorApplication.Exit(1);
        }
        finally
        {
            if (a != null) UnityEngine.Object.DestroyImmediate(a);
            if (b != null) UnityEngine.Object.DestroyImmediate(b);
            ArenaExperimentStore.TestRoot = null;
        }
    }
}
#endif
