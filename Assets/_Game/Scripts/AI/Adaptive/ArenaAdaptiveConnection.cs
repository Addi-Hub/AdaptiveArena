using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

// Loopback transport for opt-in adaptive sessions and isolated integration checks.
// Callers must supply exact pre-action observations and rewards from the actual adapter.
public sealed class ArenaAdaptiveConnection : IDisposable
{
    [Serializable] public sealed class Rewards {
        public float damage, dodge, facing, approach, terminal;
    }
    [Serializable] private sealed class Request {
        public string kind, matchId, policyTransform = "reflect-right-start-v1", outcome, reason;
        public int version, tick;
        public bool reflected;
        public float[] observation, mask, previousApplied;
        public Rewards rewards = new Rewards();
    }
    [Serializable] public sealed class Reply {
        public bool ok, updated;
        public string error, state;
        public int version, tick, discrete, samples;
        public float[] continuous, rawContinuous;
        public float logProbability, value;
    }
    private readonly TcpClient client;
    private readonly StreamReader reader;
    private readonly StreamWriter writer;
    private string matchId;
    private int nextTick;
    public int Version { get; private set; }
    public ArenaAdaptiveConnection(int port = 5017, int initialVersion = 0)
    {
        if (port < 1024 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        if(initialVersion < 0) throw new ArgumentOutOfRangeException(nameof(initialVersion));
        Version = initialVersion;
        client = new TcpClient { NoDelay = true, ReceiveTimeout = 10000, SendTimeout = 10000 };
        try {
            var connect = client.ConnectAsync("127.0.0.1", port);
            if (!connect.Wait(10000)) throw new IOException("Adaptive trainer connection timed out.");
            connect.GetAwaiter().GetResult();
            reader = new StreamReader(client.GetStream(), Encoding.UTF8, false, 4096, true);
            writer = new StreamWriter(client.GetStream(), new UTF8Encoding(false), 4096, true) { AutoFlush = true };
        } catch { client.Dispose(); throw; }
    }
    private Reply Send(Request request)
    {
        writer.WriteLine(JsonUtility.ToJson(request));
        string line = reader.ReadLine();
        if (line == null || line.Length > 1000000) throw new IOException("Adaptive trainer disconnected or sent an invalid response.");
        var reply = JsonUtility.FromJson<Reply>(line);
        if (reply == null || !reply.ok) throw new IOException(reply?.error ?? "Invalid adaptive response.");
        return reply;
    }
    public void Begin(string id, bool reflected)
    {
        if (matchId != null) throw new InvalidOperationException("Finish or abort the current match first.");
        var reply = Send(new Request { kind = "begin", matchId = id, version = Version, reflected = reflected });
        if (reply.version != Version) throw new IOException("Adaptive version mismatch.");
        matchId = id; nextTick = 0;
    }
    public Reply Decide(float[] exactPolicyObservation, Rewards previousRewards, float[] previousApplied)
    {
        if (matchId == null) throw new InvalidOperationException("No active adaptive match.");
        var reply = Send(new Request { kind = "decision", matchId = matchId, tick = nextTick,
            observation = exactPolicyObservation, mask = new[] {1f,1f,1f,1f,1f},
            rewards = previousRewards, previousApplied = previousApplied });
        if (reply.version != Version || reply.tick != nextTick || reply.continuous == null || reply.continuous.Length != 3 || reply.discrete < 0 || reply.discrete > 4)
            throw new IOException("Adaptive action identity or shape mismatch.");
        foreach (float value in reply.continuous)
            if (float.IsNaN(value) || float.IsInfinity(value) || value < -1f || value > 1f) throw new IOException("Invalid adaptive action.");
        nextTick++;
        return reply;
    }
    public Reply Finish(string outcome, Rewards finalRewards)
    {
        if (matchId == null) throw new InvalidOperationException("No active adaptive match.");
        client.ReceiveTimeout = 120000;
        try {
            var reply = Send(new Request { kind = "finish", matchId = matchId, outcome = outcome, rewards = finalRewards });
            Version = reply.version; matchId = null; return reply;
        } finally { client.ReceiveTimeout = 10000; }
    }
    public void Abort(string reason)
    {
        if (matchId == null) return;
        Send(new Request { kind = "abort", matchId = matchId, reason = reason });
        matchId = null;
    }
    public void Dispose() { writer?.Dispose(); reader?.Dispose(); client?.Dispose(); }
}
