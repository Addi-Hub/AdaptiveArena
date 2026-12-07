using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

public static class ArenaEvaluationStore
{
    public static string Folder(string runId, string evaluationId)
    {
        ArenaExperimentStore.RunPath(evaluationId); // Apply the same traversal-safe ID validation.
        return Path.Combine(ArenaExperimentStore.RunPath(runId), "evaluations", evaluationId);
    }

    public static string Hash(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    public static ArenaEvaluationProtocol Create(string runId, string checkpoint, int seed)
    {
        ArenaExperimentStore.Load(runId);
        if (seed < 0) throw new ArgumentException("Evaluation seed must be nonnegative.");
        string source = Path.GetFullPath(checkpoint);
        string runFolder = Path.GetFullPath(ArenaExperimentStore.RunPath(runId)) + Path.DirectorySeparatorChar;
        if (!source.StartsWith(runFolder, StringComparison.OrdinalIgnoreCase) ||
            !source.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase) || !File.Exists(source))
            throw new ArgumentException("Choose an ONNX checkpoint inside the selected experiment folder.");
        var protocol = new ArenaEvaluationProtocol { runId = runId, evaluationId = "eval-" +
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8),
            sourceCheckpoint = source, checkpointSha256 = Hash(source), seed = seed,
            startedUtc = DateTime.UtcNow.ToString("O"), unityVersion = Application.unityVersion };
        string folder = Folder(runId, protocol.evaluationId);
        Directory.CreateDirectory(folder);
        string frozen = Path.Combine(folder, "policy.onnx");
        File.Copy(source, frozen);
        if (Hash(frozen) != protocol.checkpointSha256) throw new IOException("Checkpoint changed during snapshot creation.");
        ArenaExperimentStore.AtomicWrite(Path.Combine(folder, "protocol.json"), JsonUtility.ToJson(protocol, true));
        SaveSummary(protocol, new ArenaEvaluationSummary());
        return protocol;
    }

    public static void Append(ArenaEvaluationProtocol protocol, ArenaEvaluationMatch match)
    {
        File.AppendAllText(Path.Combine(Folder(protocol.runId, protocol.evaluationId), "matches.jsonl"), JsonUtility.ToJson(match) + "\n");
    }

    public static void SaveSummary(ArenaEvaluationProtocol protocol, ArenaEvaluationSummary summary) =>
        ArenaExperimentStore.AtomicWrite(Path.Combine(Folder(protocol.runId, protocol.evaluationId), "summary.json"), JsonUtility.ToJson(summary, true));

    public static ArenaEvaluationSnapshot[] ReadAll(string runId)
    {
        string root = Path.Combine(ArenaExperimentStore.RunPath(runId), "evaluations");
        if (!Directory.Exists(root)) return Array.Empty<ArenaEvaluationSnapshot>();
        return Directory.GetDirectories(root).Where(p => File.Exists(Path.Combine(p, "protocol.json")))
            .OrderByDescending(p => p).Select(folder =>
            {
                var protocol = JsonUtility.FromJson<ArenaEvaluationProtocol>(File.ReadAllText(Path.Combine(folder, "protocol.json")));
                if (protocol == null || protocol.schemaVersion != 1 || protocol.runId != runId ||
                    !string.Equals(Path.GetFullPath(Folder(runId, protocol.evaluationId)), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase) ||
                    protocol.checkpointSha256 == null || protocol.checkpointSha256.Length != 64 ||
                    protocol.matchCount < 2 || protocol.matchCount % 2 != 0)
                    throw new InvalidDataException("Invalid evaluation protocol: " + folder);
                string matchFile = Path.Combine(folder, "matches.jsonl");
                var matches = File.Exists(matchFile) ? File.ReadLines(matchFile).Where(l => !string.IsNullOrWhiteSpace(l))
                    .Select(JsonUtility.FromJson<ArenaEvaluationMatch>).ToArray()
                    : Array.Empty<ArenaEvaluationMatch>();
                if (matches.Any(m => m == null || m.evaluationId != protocol.evaluationId || m.matchIndex < 0 ||
                    m.matchIndex >= protocol.matchCount || m.pairIndex != m.matchIndex / 2 || m.policyOnLeft != (m.matchIndex % 2 == 0)))
                    throw new InvalidDataException("Invalid evaluation match identity: " + folder);
                matches = matches.OrderBy(m => m.matchIndex).ToArray();
                string summaryFile = Path.Combine(folder, "summary.json");
                var saved = File.Exists(summaryFile) ? JsonUtility.FromJson<ArenaEvaluationSummary>(File.ReadAllText(summaryFile)) : null;
                string state = saved?.state ?? "incomplete";
                if (state == "completed" && matches.Length != protocol.matchCount) state = "incomplete";
                var summary = ArenaEvaluationRules.Summarize(matches, protocol.matchCount, state);
                if (!ArenaEvaluationRules.IsBenchmark(protocol)) summary.observedTargetMet = false;
                summary.message = saved?.message ?? "No saved summary; partial records only.";
                summary.finishedUtc = saved?.finishedUtc; summary.error = saved?.error ?? "";
                return new ArenaEvaluationSnapshot { protocol = protocol, matches = matches, summary = summary };
            }).ToArray();
    }
}
