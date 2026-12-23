using System.Security;

namespace NexaStore.Application.AI
{
    public sealed record AssistantMessageDto(string Role, string Content);
    public sealed record AssistantChatRequest(
        IReadOnlyList<AssistantMessageDto> Messages,
        string ResponseStyle = AssistantResponseStyles.Balanced,
        Guid? ConversationId = null);

    public static class AssistantResponseStyles
    {
        public const string Concise = "concise";
        public const string Balanced = "balanced";
        public const string Detailed = "detailed";

        public static readonly IReadOnlyList<string> All = [Concise, Balanced, Detailed];
    }
    public sealed record AssistantStatusDto(
        bool Enabled,
        string Provider,
        string Model,
        IReadOnlyList<string> Capabilities,
        IReadOnlyList<string> ResponseStyles);
    public sealed record AgentProfileDto(
        string Name,
        string Role,
        string Orchestration,
        int MaximumToolIterations,
        IReadOnlyList<string> Goals,
        IReadOnlyList<string> Boundaries
        );

    public sealed record JevDecisionDto(
        string Route,
        string Risk,
        string EvidenceRequirement,
        bool Allowed,
        string ReasonCode,
        IReadOnlyList<string> RequiredTools);

    public sealed record JevVerificationDto(
        bool Passed,
        string Status,
        IReadOnlyList<string> EvidenceUsed,
        IReadOnlyList<string> MissingEvidence);

    public sealed record JevProfileDto(
        bool Enabled,
        string Strategy,
        IReadOnlyList<string> Routes,
        IReadOnlyList<string> EvidencePolicies,
        IReadOnlyList<string> Enforcement);

    public sealed record AgentHarnessProfileDto
        (
            bool Enabled,
            string Strategy,
            int MaximumRunDurationSeconds,
            int MaximumConversationMessages,
            int MaximumToolIterations,
            IReadOnlyList<string> AllowedTools,
            IReadOnlyList<string> Controls
        );

    public sealed record AgentRuntimeProfileDto(
        string Provider,
        string Framework,
        string ExecutionModel,
        bool RunsLocally,
        IReadOnlyList<string> ReusedComponents,
        IReadOnlyList<string> FrameworkResponsibilities,
        IReadOnlyList<string> ApplicationResponsibilities
        );

    public sealed record SpecialistAgentProfileDto(
        string Id,
        string Name,
        string Role,
        IReadOnlyList<string> AllowedTools);

    public sealed record MultiAgentProfileDto(
        bool Enabled,
        string Orchestrator,
        string Strategy,
        int MaximumHandoffs,
        IReadOnlyList<SpecialistAgentProfileDto> Agents,
        IReadOnlyList<string> Controls);

    public sealed record AgentHandoffDto(
        string FromAgent,
        string ToAgent,
        string Intent,
        string ReasonCode);

    public sealed record HumanApprovalDto(
        Guid Id,
        string Action,
        string Risk,
        string Status,
        string Summary,
        DateTimeOffset ExpiresAt,
        Guid? OrderId = null,
        string? OrderNumber = null,
        string? Error = null);

    public sealed record AssistantStreamUpdate(
        string Type,
        string? Content = null,
        string? ToolName = null,
        string? ToolLabel = null,
        JevDecisionDto? Decision = null,
        JevVerificationDto? Verification = null,
        AgentHandoffDto? Handoff = null,
        HumanApprovalDto? Approval = null)
    {
        public static AssistantStreamUpdate Delta(string content) => new("delta", Content: content);
        public static AssistantStreamUpdate Tool(string name, string label) => new("tool", ToolName:name, ToolLabel: label);
        public static AssistantStreamUpdate GovernanceDecision(JevDecisionDto decision) =>
            new("governance", Decision:decision);
        public static AssistantStreamUpdate GovernanceVerification(JevVerificationDto verification) =>
            new("verification", Verification:verification);
        public static AssistantStreamUpdate AgentHandoff(AgentHandoffDto handoff) =>
            new("handoff", Handoff:handoff);
        public static AssistantStreamUpdate HumanApproval(HumanApprovalDto approval) =>
            new("approval", Approval: approval);
    }

    public interface INexaAssistantService
    {
        IAsyncEnumerable<AssistantStreamUpdate> StreamResponseAsync(
            IReadOnlyList<AssistantMessageDto> messages,
            string responseStyle = AssistantResponseStyles.Balanced,
            CancellationToken cancellationToken = default);
    }
}
