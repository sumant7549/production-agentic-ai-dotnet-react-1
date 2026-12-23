using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;

namespace NexaStore.Infrastructure.AI
{
    public sealed record AgentExecutionRequest(
    AgentDefinition Definition,
    string Instructions,
    IReadOnlyList<ChatMessage> Messages,
    ChatOptions ChatOptions);

    public interface IAgentExecutionRuntime
    {
        string Name { get; }

        IAsyncEnumerable<string> StreamAsync(
            AgentExecutionRequest request,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Keeps the pre-MAF execution path available for comparison and rollback.
    /// </summary>
    public sealed class NativeAgentExecutionRuntime(IChatClient chatClient) : IAgentExecutionRuntime
    {
        public string Name => AgentRunTimeProviders.Native;

        public async IAsyncEnumerable<string> StreamAsync(
            AgentExecutionRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var messages = new List<ChatMessage>(request.Messages.Count + 1)
        {
            new(ChatRole.System, request.Instructions)
        };
            messages.AddRange(request.Messages);

            await foreach (var update in chatClient.GetStreamingResponseAsync(
                messages,
                request.ChatOptions,
                cancellationToken))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    yield return update.Text;
                }
            }
        }
    }

    /// <summary>
    /// Adapts NexaStore's provider-neutral IChatClient and AITools to a MAF ChatClientAgent.
    /// NexaStore remains responsible for governance, authorization, evidence and HITL.
    /// </summary>
    public sealed class MicrosoftAgentFrameworkExecutionRuntime(
        IChatClient chatClient,
        ILoggerFactory loggerFactory,
        IServiceProvider services,
        ILogger<MicrosoftAgentFrameworkExecutionRuntime> logger) : IAgentExecutionRuntime
    {
        public string Name => AgentRunTimeProviders.MicrosoftAgentFramework;

        public async IAsyncEnumerable<string> StreamAsync(
            AgentExecutionRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var agent = new ChatClientAgent(
                chatClient,
                instructions: request.Instructions,
                name: ToAgentName(request.Definition.Name),
                description: request.Definition.Role,
                // Tools remain run-scoped so the harness's per-specialist intersection
                // is the only capability set presented for this invocation.
                tools: null,
                loggerFactory: loggerFactory,
                services: services);

            logger.LogInformation(
                "Executing {AgentName} through Microsoft Agent Framework with {ToolCount} tools",
                request.Definition.Name,
                request.ChatOptions.Tools?.Count ?? 0);

            var runOptions = new ChatClientAgentRunOptions(request.ChatOptions);
            await foreach (var update in agent.RunStreamingAsync(
                request.Messages,
                session: null,
                runOptions,
                cancellationToken))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    yield return update.Text;
                }
            }
        }

        private static string ToAgentName(string name) =>
            string.Concat(name.Where(character => char.IsLetterOrDigit(character) || character == '_'));
    }
}