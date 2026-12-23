namespace NexaStore.Infrastructure.AI
{
    public static class AgentRunTimeProviders
    {
        public const string Native = "Native";
        public const string MicrosoftAgentFramework = "MicrosoftAgentFramework";
        public static readonly IReadOnlyList<string> All = [Native, MicrosoftAgentFramework];
    }

    public sealed class AgentRuntimeOptions
    {
        public const string SectionName = "AgentRuntime";
        public string Provider { get; init; } = AgentRunTimeProviders.MicrosoftAgentFramework;

        public void Validate()
        {
            if(!AgentRunTimeProviders.All.Contains(Provider, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"AgentRuntime:Provider must be one of: {string.Join(", ", AgentRunTimeProviders.All)}.");
            }
        }
    }
}
