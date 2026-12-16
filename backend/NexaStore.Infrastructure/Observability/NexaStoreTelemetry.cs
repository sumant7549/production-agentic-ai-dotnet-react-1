using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace NexaStore.Infrastructure.Observability
{
    public sealed class NexaStoreTelemetry
    {
        public const string SourceName = "NexaStore.AgenticAI";
        public ActivitySource Activities { get; } = new(SourceName);
        private readonly Meter meter = new(SourceName);
        private readonly Counter<long> runs;
        private readonly Counter<long> failures;
        private readonly Counter<long> blocked;
        private readonly Counter<long> approvals;
        private readonly Histogram<double> duration;
        private readonly Counter<long> estimatedTokens;
        private readonly ConcurrentDictionary<string, long> snapshot = new(StringComparer.Ordinal);

        public NexaStoreTelemetry()
        {
            runs = meter.CreateCounter<long>("nexastore.agent.runs");
            failures = meter.CreateCounter<long>("nexastore.agent.failures");
            blocked = meter.CreateCounter<long>("nexastore.security.prompts_blocked");
            approvals = meter.CreateCounter<long>("nexastore.approvals.decisions");
            duration = meter.CreateHistogram<double>("nexastore.agent.duration", "ms");
            estimatedTokens = meter.CreateCounter<long>("nexastore.ai.tokens.estimated", "tokens", "Development estimate; use provider usage metadata for billing.");
        }

        public void RecordRun(string outcome, double elapsedMs)
        { runs.Add(1, new KeyValuePair<string, object?>("outcome", outcome)); duration.Record(elapsedMs, new KeyValuePair<string, object?>("outcome", outcome)); snapshot.AddOrUpdate($"runs.{outcome}", 1, (_, x) => x + 1); }
        public void RecordFailure() { failures.Add(1); snapshot.AddOrUpdate("failures", 1, (_, x) => x + 1); }
        public void RecordBlocked(string reason) { blocked.Add(1, new KeyValuePair<string, object?>("reason", reason)); snapshot.AddOrUpdate("security.blocked", 1, (_, x) => x + 1); }
        public void RecordApproval(string decision) { approvals.Add(1, new KeyValuePair<string, object?>("decision", decision)); snapshot.AddOrUpdate($"approvals.{decision}", 1, (_, x) => x + 1); }
        public void RecordEstimatedTokens(int inputCharacters, int outputCharacters)
        {
            var input = Math.Max(0, inputCharacters / 4); var output = Math.Max(0, outputCharacters / 4);
            estimatedTokens.Add(input, new KeyValuePair<string, object?>("direction", "input"));
            estimatedTokens.Add(output, new KeyValuePair<string, object?>("direction", "output"));
            snapshot.AddOrUpdate("tokens.estimated.input", input, (_, x) => x + input);
            snapshot.AddOrUpdate("tokens.estimated.output", output, (_, x) => x + output);
        }
        public IReadOnlyDictionary<string, long> GetSnapshot() => new Dictionary<string, long>(snapshot);
    }
}
