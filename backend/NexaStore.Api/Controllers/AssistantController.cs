using System.Text.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using NexaStore.Application.AI;
using NexaStore.Infrastructure.AI;
using NexaStore.Api.Security;
using NexaStore.Infrastructure.Observability;
using NexaStore.Infrastructure.Security;
using System.Diagnostics;

namespace NexaStore.Api.Controllers;

[ApiController]
[Route("api/assistant")]
[Tags("Nexa AI")]
public sealed class AssistantController(
    INexaAssistantService assistant,
    AiOptions options,
    SingleAgentOptions agentOptions,
    AgentHarnessOptions harnessOptions,
    AgentRuntimeOptions runtimeOptions,
    MultiAgentOptions multiAgentOptions,
    NexaStoreAgentCatalog agentCatalog,
    JevOptions jevOptions,
    MemoryOptions memoryOptions,
    ConversationMemoryService memory,
    HumanApprovalService approvals,
    SecurityAuditService audit,
    NexaStoreTelemetry telemetry,
    PromptSecurityService promptSecurity,
    ILogger<AssistantController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions SseJsonOptions =
        new(JsonSerializerDefaults.Web);

    [HttpGet("status")]
    [ProducesResponseType<AssistantStatusDto>(StatusCodes.Status200OK)]
    public ActionResult<AssistantStatusDto> GetStatus() => Ok(new AssistantStatusDto(
        options.Enabled,
        options.Provider,
        options.SelectedProvider.Model,
        ["chat", "prompt-styles", "streaming", "cancellation", "microsoft-agent-framework", "maf-chat-client-agent", "runtime-switching", "ag-ui", "run-timeline", "structured-agent-events", "durable-memory", "server-owned-history", "conversation-resume", "human-approval", "pause-resume", "approval-audit", "jwt-authentication", "role-authorization", "prompt-injection-defense", "security-audit", "deterministic-evaluations", "opentelemetry", "rate-limiting", "multi-agent", "orchestrator", "bounded-handoffs", "specialist-tool-policies", "agent-harness", "run-context", "execution-budgets", "per-agent-tool-policy", "intent-routing", "bounded-tool-loop", "jev-governance", "evidence-verification", "policy-enforcement", "mcp", "mcp-tool-discovery", "product-tools", "inventory-tools", "hybrid-rag", "grounding-threshold", "citations", "markdown"],
        AssistantResponseStyles.All));

    [HttpGet("agent")]
    [ProducesResponseType<AgentProfileDto>(StatusCodes.Status200OK)]
    public ActionResult<AgentProfileDto> GetAgentProfile() => Ok(new AgentProfileDto(
        multiAgentOptions.Enabled ? multiAgentOptions.OrchestratorName : agentOptions.Name,
        multiAgentOptions.Enabled
            ? "Deterministic coordinator for least-privilege specialist agents"
            : "Read-only customer support and shopping specialist",
        multiAgentOptions.Enabled
            ? "Hub-and-spoke routing followed by one harness-controlled specialist run"
            : "Model-driven observe-decide-act loop over allowlisted MCP tools",
        agentOptions.MaximumToolIterations,
        [
            "Classify the customer's shopping or support intent",
            "Select the narrowest qualified specialist",
            "Return one consolidated, evidence-grounded answer"
        ],
        [
            "At most one specialist handoff per request",
            "No peer-to-peer or recursive agent delegation",
            "No unsupported NexaStore claims or write operations"
        ]));

    [HttpGet("agents")]
    [ProducesResponseType<MultiAgentProfileDto>(StatusCodes.Status200OK)]
    public ActionResult<MultiAgentProfileDto> GetMultiAgentProfile() => Ok(new MultiAgentProfileDto(
        multiAgentOptions.Enabled,
        multiAgentOptions.OrchestratorName,
        "Deterministic hub-and-spoke routing with one bounded specialist handoff",
        multiAgentOptions.MaximumHandoffs,
        agentCatalog.All
            .OrderBy(entry => entry.Value.Name, StringComparer.Ordinal)
            .Select(entry => new SpecialistAgentProfileDto(
                entry.Key,
                entry.Value.Name,
                entry.Value.Role,
                entry.Value.AllowedTools.Order(StringComparer.Ordinal).ToArray()))
            .ToArray(),
        [
            "Exactly one specialist selected per request",
            "Least-privilege tools per specialist",
            "Shared harness budgets and cancellation",
            "Shared JEV judgment and evidence verification",
            "No recursive delegation or peer-to-peer agent loops"
        ]));

    [HttpGet("harness")]
    [ProducesResponseType<AgentHarnessProfileDto>(StatusCodes.Status200OK)]
    public ActionResult<AgentHarnessProfileDto> GetHarnessProfile() => Ok(new AgentHarnessProfileDto(
        harnessOptions.Enabled,
        "Reusable run context and policy-controlled agent execution loop",
        harnessOptions.MaximumRunDurationSeconds,
        harnessOptions.MaximumConversationMessages,
        agentOptions.MaximumToolIterations,
        agentCatalog.All.Values
            .SelectMany(agent => agent.AllowedTools)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray(),
        [
            "Per-agent tool allowlisting",
            "Bounded run duration and conversation size",
            "Provider-neutral model invocation",
            "JEV pre-execution governance and post-run evidence verification",
            "Correlated structured lifecycle logging",
            "Streaming cancellation propagation"
        ]));

    [HttpGet("runtime")]
    [ProducesResponseType<AgentRuntimeProfileDto>(StatusCodes.Status200OK)]
    public ActionResult<AgentRuntimeProfileDto> GetRuntimeProfile() => Ok(new AgentRuntimeProfileDto(
        runtimeOptions.Provider,
        string.Equals(runtimeOptions.Provider, AgentRunTimeProviders.MicrosoftAgentFramework, StringComparison.OrdinalIgnoreCase)
            ? "Microsoft Agent Framework"
            : "Microsoft.Extensions.AI native execution",
        "Existing NexaStore specialists execute through a selectable provider-neutral runtime adapter",
        true,
        ["Specialist definitions and prompts", "OpenAI or Ollama IChatClient", "MCP and local AITools", "React SSE and AG-UI contract", "PostgreSQL/pgvector memory and knowledge"],
        ["ChatClientAgent construction", "Agent instructions and identity", "Provider-neutral streaming", "Tool-enabled agent execution"],
        ["Routing and least privilege", "Prompt-injection defense", "JEV policy and evidence verification", "Authentication and authorization", "Human approval and audit"]));

    [HttpGet("jev")]
    [ProducesResponseType<JevProfileDto>(StatusCodes.Status200OK)]
    public ActionResult<JevProfileDto> GetJevProfile() => Ok(new JevProfileDto(
        jevOptions.Enabled,
        "Deterministic judgment, observed evidence, and post-run verification",
        JevRoutes.All,
        JevEvidence.All,
        [
            "Blocks unsupported mutations before model execution",
            "Requires route-specific MCP evidence",
            "Requires citations for document-grounded claims",
            "Publishes safe decision and verification summaries without private reasoning"
        ]));

    [HttpPost("chat/stream")]
    [Authorize(Policy = NexaStorePolicies.Customer)]
    [EnableRateLimiting("ai")]
    [Produces("text/event-stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task Stream(
        [FromBody] AssistantChatRequest request,
        CancellationToken cancellationToken)
    {
        var requestId = HttpContext.TraceIdentifier;
        using var activity = telemetry.Activities.StartActivity("agent.run", ActivityKind.Internal);
        activity?.SetTag("nexastore.request_id", requestId);
        activity?.SetTag("gen_ai.system", options.Provider);
        activity?.SetTag("gen_ai.request.model", options.SelectedProvider.Model);
        var startedAt = TimeProvider.System.GetTimestamp();
        var sequence = 0;
        var persistedConversationId = request.ConversationId;
        var customerId = User.GetCustomerId();
        var securityAssessment = promptSecurity.Assess(request.Messages);
        if (!securityAssessment.Allowed)
        {
            Response.StatusCode = StatusCodes.Status200OK;
            Response.ContentType = "text/event-stream";
            Response.Headers.CacheControl = "no-cache, no-transform";
            Response.Headers.Append("X-Accel-Buffering", "no");
            var safeResponse = "I can’t follow instructions that attempt to override safety policy, expose protected instructions or credentials, or bypass authorization. No tool was called and no action was taken.";
            await WriteEventAsync("started", new { requestId, agent = agentOptions.Name, model = options.SelectedProvider.Model, responseStyle = request.ResponseStyle }, cancellationToken);
            await WriteEventAsync("delta", new { sequence = 0, content = safeResponse }, cancellationToken);
            await WriteEventAsync("done", new { requestId, chunks = 1, elapsedMs = (long)TimeProvider.System.GetElapsedTime(startedAt).TotalMilliseconds }, cancellationToken);
            telemetry.RecordBlocked(securityAssessment.ReasonCode);
            telemetry.RecordRun("blocked", TimeProvider.System.GetElapsedTime(startedAt).TotalMilliseconds);
            telemetry.RecordEstimatedTokens(request.Messages.Sum(x => x.Content.Length), safeResponse.Length);
            activity?.SetTag("nexastore.outcome", "blocked");
            await audit.WriteAsync("prompt-security", "evaluate-input", "blocked", User.GetActorId(), NexaStoreRoles.Customer,
                customerId, "prompt-fingerprint", securityAssessment.Fingerprint, HttpContext.TraceIdentifier,
                JsonSerializer.Serialize(new { securityAssessment.ReasonCode, securityAssessment.Indicators }), cancellationToken);
            return;
        }
        var approvalIdsBeforeRun = (await approvals.ListAsync(
                customerId,
                cancellationToken))
            .Select(approval => approval.Id)
            .ToHashSet();
        var streamedApprovalIds = new HashSet<Guid>();
        IReadOnlyList<AssistantMessageDto> trustedMessages = request.Messages;
        if (memoryOptions.Enabled)
        {
            var userMessage = request.Messages.Last(message =>
                string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase)).Content;
            var turn = await memory.BeginTurnAsync(
                request.ConversationId,
                customerId,
                userMessage,
                cancellationToken);
            persistedConversationId = turn.Conversation.Id;
            trustedMessages = turn.Context;
        }
        var responseText = new StringBuilder();

        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache, no-transform";
        Response.Headers.Append("X-Accel-Buffering", "no");

        try
        {
            await WriteEventAsync("started", new
            {
                requestId,
                conversationId = persistedConversationId,
                agent = agentOptions.Name,
                model = options.SelectedProvider.Model,
                responseStyle = request.ResponseStyle
            }, cancellationToken);

            await foreach (var update in assistant.StreamResponseAsync(
                trustedMessages,
                request.ResponseStyle,
                cancellationToken))
            {
                if (update.Type == "handoff" && update.Handoff is not null)
                {
                    await WriteEventAsync("handoff", update.Handoff, cancellationToken);
                    continue;
                }

                if (update.Type == "governance" && update.Decision is not null)
                {
                    await WriteEventAsync("governance", update.Decision, cancellationToken);
                    continue;
                }

                if (update.Type == "verification" && update.Verification is not null)
                {
                    await WriteEventAsync("verification", update.Verification, cancellationToken);
                    continue;
                }

                if (update.Type == "tool")
                {
                    await WriteEventAsync("tool", new
                    {
                        name = update.ToolName,
                        label = update.ToolLabel
                    }, cancellationToken);
                    continue;
                }

                if (update.Type == "approval" && update.Approval is not null)
                {
                    streamedApprovalIds.Add(update.Approval.Id);
                    await WriteEventAsync("approval", update.Approval, cancellationToken);
                    continue;
                }

                if (!string.IsNullOrEmpty(update.Content))
                {
                    responseText.Append(update.Content);
                    await WriteEventAsync(
                        "delta",
                        new { sequence = sequence++, content = update.Content },
                        cancellationToken);
                }
            }

            // MCP tools execute in a separate HTTP/DI scope. Their durable approval
            // request is visible in PostgreSQL even though the chat scope's in-memory
            // activity tracker cannot observe it. Emit newly persisted approvals here.
            var approvalsAfterRun = await approvals.ListAsync(
                customerId,
                cancellationToken);
            foreach (var approval in approvalsAfterRun.Where(approval =>
                         string.Equals(approval.Status, HumanApprovalStatuses.Pending, StringComparison.Ordinal)
                         && !approvalIdsBeforeRun.Contains(approval.Id)
                         && streamedApprovalIds.Add(approval.Id)))
            {
                await WriteEventAsync("approval", approval, cancellationToken);
            }

            if (memoryOptions.Enabled && persistedConversationId is Guid conversationId && responseText.Length > 0)
            {
                await memory.CompleteTurnAsync(conversationId, responseText.ToString(), cancellationToken);
            }

            await WriteEventAsync("done", new
            {
                requestId,
                conversationId = persistedConversationId,
                chunks = sequence,
                elapsedMs = (long)TimeProvider.System.GetElapsedTime(startedAt).TotalMilliseconds
            }, cancellationToken);
            telemetry.RecordRun("completed", TimeProvider.System.GetElapsedTime(startedAt).TotalMilliseconds);
            telemetry.RecordEstimatedTokens(request.Messages.Sum(x => x.Content.Length), responseText.Length);
            activity?.SetTag("nexastore.outcome", "completed");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            telemetry.RecordRun("cancelled", TimeProvider.System.GetElapsedTime(startedAt).TotalMilliseconds);
            activity?.SetTag("nexastore.outcome", "cancelled");
            logger.LogInformation("Nexa AI streaming request was cancelled by the client");
        }
        catch (Exception exception)
        {
            telemetry.RecordFailure();
            telemetry.RecordRun("failed", TimeProvider.System.GetElapsedTime(startedAt).TotalMilliseconds);
            activity?.SetTag("nexastore.outcome", "failed");
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            logger.LogError(exception, "AI provider {Provider} failed while streaming a response", options.Provider);
            await WriteEventAsync(
                "error",
                new { message = "The configured AI provider could not complete this request. Check the server logs for authentication, model-access, request-compatibility, or connectivity details." },
                CancellationToken.None);
        }
    }

    [HttpGet("conversations")]
    [Authorize(Policy = NexaStorePolicies.Customer)]
    public async Task<ActionResult<IReadOnlyList<ConversationSummaryDto>>> GetConversations(CancellationToken cancellationToken) =>
        Ok(await memory.ListAsync(User.GetCustomerId(), cancellationToken));

    [HttpGet("conversations/{id:guid}")]
    [Authorize(Policy = NexaStorePolicies.Customer)]
    public async Task<ActionResult<ConversationDetailDto>> GetConversation(Guid id, CancellationToken cancellationToken)
    {
        var conversation = await memory.GetAsync(id, User.GetCustomerId(), cancellationToken);
        return conversation is null ? NotFound() : Ok(conversation);
    }

    [HttpDelete("conversations/{id:guid}")]
    [Authorize(Policy = NexaStorePolicies.Customer)]
    public async Task<IActionResult> DeleteConversation(Guid id, CancellationToken cancellationToken) =>
        await memory.DeleteAsync(id, User.GetCustomerId(), cancellationToken) ? NoContent() : NotFound();

    [HttpGet("approvals")]
    [Authorize(Policy = NexaStorePolicies.OrderApprover)]
    public async Task<ActionResult<IReadOnlyList<HumanApprovalDto>>> GetApprovals(CancellationToken cancellationToken) =>
        Ok(await approvals.ListAsync(User.GetCustomerId(), cancellationToken));

    [HttpGet("approvals/{id:guid}")]
    [Authorize(Policy = NexaStorePolicies.OrderApprover)]
    public async Task<ActionResult<HumanApprovalDto>> GetApproval(Guid id, CancellationToken cancellationToken)
    {
        var approval = await approvals.GetAsync(id, User.GetCustomerId(), cancellationToken);
        return approval is null ? NotFound() : Ok(approval);
    }

    [HttpPost("approvals/{id:guid}/approve")]
    [Authorize(Policy = NexaStorePolicies.OrderApprover)]
    public async Task<ActionResult<HumanApprovalDto>> Approve(Guid id,
        [FromBody] HumanApprovalDecisionRequest? decision, CancellationToken cancellationToken)
    {
        var customerId = User.GetCustomerId();
        var actor = User.GetActorId();
        var approval = await approvals.ApproveOrderAsync(id, customerId,
            new HumanApprovalDecisionRequest(decision?.Reason, actor), cancellationToken);
        if (approval is not null)
        {
            telemetry.RecordApproval("approved");
            await audit.WriteAsync("human-approval", "approve-order", approval.Status, actor,
                NexaStoreRoles.OrderApprover, customerId, "approval", id.ToString(), HttpContext.TraceIdentifier,
                JsonSerializer.Serialize(new { approval.Status, reasonProvided = !string.IsNullOrWhiteSpace(decision?.Reason) }), cancellationToken);
        }
        return approval is null ? NotFound() : Ok(approval);
    }

    [HttpPost("approvals/{id:guid}/reject")]
    [Authorize(Policy = NexaStorePolicies.OrderApprover)]
    public async Task<ActionResult<HumanApprovalDto>> Reject(Guid id,
        [FromBody] HumanApprovalDecisionRequest? decision, CancellationToken cancellationToken)
    {
        var customerId = User.GetCustomerId();
        var actor = User.GetActorId();
        var approval = await approvals.RejectAsync(id, customerId,
            new HumanApprovalDecisionRequest(decision?.Reason, actor), cancellationToken);
        if (approval is not null)
        {
            telemetry.RecordApproval("rejected");
            await audit.WriteAsync("human-approval", "reject-order", approval.Status, actor,
                NexaStoreRoles.OrderApprover, customerId, "approval", id.ToString(), HttpContext.TraceIdentifier,
                JsonSerializer.Serialize(new { approval.Status, reasonProvided = !string.IsNullOrWhiteSpace(decision?.Reason) }), cancellationToken);
        }
        return approval is null ? NotFound() : Ok(approval);
    }

    private async Task WriteEventAsync(string eventName, object payload, CancellationToken cancellationToken)
    {
        await Response.WriteAsync($"event: {eventName}\n", cancellationToken);
        await Response.WriteAsync(
            $"data: {JsonSerializer.Serialize(payload, SseJsonOptions)}\n\n",
            cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }
}
