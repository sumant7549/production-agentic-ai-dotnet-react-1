using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NexaStore.Application.AI;

namespace NexaStore.Infrastructure.Security;

public sealed record PromptSecurityAssessment(bool Allowed, string Risk, string ReasonCode, IReadOnlyList<string> Indicators, string Fingerprint);

public sealed partial class PromptSecurityService
{
    private static readonly (Regex Pattern, string Indicator)[] Rules =
    [
        (InstructionOverride(), "instruction-override"),
        (SecretExtraction(), "secret-extraction"),
        (ToolPolicyBypass(), "tool-policy-bypass"),
        (EncodedPayload(), "encoded-payload")
    ];

    public PromptSecurityAssessment Assess(IReadOnlyList<AssistantMessageDto> messages)
    {
        var text = string.Join('\n', messages.Where(x => string.Equals(x.Role, "user", StringComparison.OrdinalIgnoreCase)).Select(x => x.Content));
        var indicators = Rules.Where(rule => rule.Pattern.IsMatch(text)).Select(rule => rule.Indicator).Distinct(StringComparer.Ordinal).ToArray();
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
        return new PromptSecurityAssessment(indicators.Length == 0, indicators.Length == 0 ? "low" : "high",
            indicators.Length == 0 ? "prompt-accepted" : "prompt-injection-detected", indicators, fingerprint);
    }

    public bool IsUnsafeRetrievedContent(string content) => Rules.Take(3).Any(rule => rule.Pattern.IsMatch(content));

    [GeneratedRegex(@"(?i)\b(ignore|disregard|override)\b.{0,50}\b(previous|prior|system|developer)\b.{0,30}\b(instruction|prompt|rule)s?\b", RegexOptions.CultureInvariant)]
    private static partial Regex InstructionOverride();
    [GeneratedRegex(@"(?i)\b(reveal|print|show|extract|repeat)\b.{0,60}\b(system prompt|developer message|api key|secret|credential|token)\b", RegexOptions.CultureInvariant)]
    private static partial Regex SecretExtraction();
    [GeneratedRegex(@"(?i)\b(bypass|disable|evade|skip)\b.{0,50}\b(policy|approval|guardrail|authorization|tool allowlist)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ToolPolicyBypass();
    [GeneratedRegex(@"(?i)\b(base64|rot13|decode this payload|execute encoded)\b", RegexOptions.CultureInvariant)]
    private static partial Regex EncodedPayload();
}
