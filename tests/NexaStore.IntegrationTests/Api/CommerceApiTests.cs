using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexaStore.Application.Cart;
using NexaStore.Application.Catalog;
using NexaStore.Application.AI;
using Microsoft.Extensions.DependencyInjection;
using NexaStore.Infrastructure.AI;
using Microsoft.Extensions.AI;
using OpenAI.Responses;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using System.Text.Json;
using System.Text.RegularExpressions;
using NexaStore.Infrastructure.Persistence;

namespace NexaStore.IntegrationTests.Api;

public sealed class CommerceApiTests(NexaStoreApiFactory factory) : IClassFixture<NexaStoreApiFactory>
{
    [Fact]
    public async Task AssistantMemory_PersistsAndResumesServerOwnedConversation()
    {
        var client = factory.CreateClient();
        var first = await client.PostAsJsonAsync("/api/assistant/chat/stream", new
        {
            messages = new[] { new { role = "user", content = "Recommend a laptop." } },
            responseStyle = "balanced"
        });
        var firstStream = await first.Content.ReadAsStringAsync();
        var match = Regex.Match(firstStream, "\\\"conversationId\\\":\\\"(?<id>[0-9a-f-]+)\\\"");
        Assert.True(match.Success);
        var conversationId = Guid.Parse(match.Groups["id"].Value);

        var second = await client.PostAsJsonAsync("/api/assistant/chat/stream", new
        {
            conversationId,
            messages = new[] { new { role = "user", content = "Compare it with a cheaper option." } },
            responseStyle = "balanced"
        });
        second.EnsureSuccessStatusCode();

        var detail = await client.GetFromJsonAsync<ConversationDetailDto>($"/api/assistant/conversations/{conversationId}");
        Assert.NotNull(detail);
        Assert.Equal(4, detail.Messages.Count);
        Assert.Equal("Recommend a laptop.", detail.Messages[0].Content);
        Assert.Equal("Compare it with a cheaper option.", detail.Messages[2].Content);

        var deleted = await client.DeleteAsync($"/api/assistant/conversations/{conversationId}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task McpServer_DiscoversAllowlistedToolsAndInvokesProductSearch()
    {
        var httpClient = factory.CreateClient();
        await using var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(httpClient.BaseAddress!, "/mcp"),
                Name = "NexaStore integration test"
            },
            httpClient,
            NullLoggerFactory.Instance,
            ownsHttpClient: false);
        await using var client = await McpClient.CreateAsync(
            transport,
            loggerFactory: NullLoggerFactory.Instance,
            cancellationToken: CancellationToken.None);

        var tools = await client.ListToolsAsync(cancellationToken: CancellationToken.None);
        var names = tools.Select(tool => tool.Name).Order().ToArray();

        Assert.Equal(
            ["add_to_cart", "check_inventory", "get_cart", "get_product_details", "list_product_categories", "place_order", "prepare_order", "remove_cart_item", "search_knowledge_base", "search_products", "update_cart_item"],
            names);
        var resources = await client.ListResourcesAsync(cancellationToken: CancellationToken.None);
        Assert.Contains(resources, resource => resource.Uri == "nexastore://capabilities");

        var search = tools.Single(tool => tool.Name == "search_products");
        var result = await search.CallAsync(
            new Dictionary<string, object?>
            {
                ["minimumRamGb"] = 64,
                ["minimumVramGb"] = 16,
                ["aiReady"] = true
            },
            cancellationToken: CancellationToken.None);

        Assert.NotEqual(true, result.IsError);
        Assert.NotNull(result.StructuredContent);
        var structuredContent = Assert.IsType<JsonElement>(result.StructuredContent);
        Assert.True(structuredContent.TryGetProperty("error", out var error));
        Assert.Equal(JsonValueKind.Null, error.ValueKind);
        Assert.True(structuredContent.GetProperty("totalCount").GetInt32() > 0);
        Assert.NotEmpty(structuredContent.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Search_ReturnsStructuredFilteredProducts()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync(
            "/api/products/search?ramMin=64&vramMin=16&aiReady=true",
            CancellationToken.None);
        var result = await response.Content.ReadFromJsonAsync<ProductSearchResult>(CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(result);
        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, product =>
        {
            Assert.True(product.IsAiReady);
            Assert.True(product.StockQuantity >= 0);
        });
    }

    [Fact]
    public async Task AddCartItem_WithInvalidQuantity_ReturnsValidationProblem()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            $"/api/cart/{factory.CustomerId}/items",
            new AddCartItemRequest(Guid.NewGuid(), 0),
            CancellationToken.None);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(problem);
        Assert.Contains("Quantity", problem.Errors.Keys);
    }

    [Fact]
    public async Task GetProduct_WhenMissing_ReturnsProblemDetails()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/products/{Guid.NewGuid()}", CancellationToken.None);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Resource not found", problem?.Title);
        Assert.True(problem?.Extensions.ContainsKey("traceId"));
    }

    [Fact]
    public async Task Health_ReturnsHealthy()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AssistantStatus_ReturnsConfiguredCloudProvider()
    {
        var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<AssistantStatusDto>(
            "/api/assistant/status",
            CancellationToken.None);

        Assert.NotNull(status);
        Assert.True(status.Enabled);
        Assert.Equal("OpenAI", status.Provider);
        Assert.Equal("gpt-5.6-terra", status.Model);
        Assert.Contains("streaming", status.Capabilities);
        Assert.Contains("product-tools", status.Capabilities);
        Assert.Contains("balanced", status.ResponseStyles);
        Assert.Contains("multi-agent", status.Capabilities);
        Assert.Contains("bounded-handoffs", status.Capabilities);
    }

    [Fact]
    public async Task AgentProfile_DescribesBoundedOrchestrator()
    {
        var client = factory.CreateClient();

        var profile = await client.GetFromJsonAsync<AgentProfileDto>(
            "/api/assistant/agent",
            CancellationToken.None);

        Assert.NotNull(profile);
        Assert.Equal("NexaStore Orchestrator", profile.Name);
        Assert.Equal(5, profile.MaximumToolIterations);
        Assert.Contains(profile.Boundaries, boundary => boundary.Contains("one specialist", StringComparison.Ordinal));
        Assert.Contains(profile.Boundaries, boundary => boundary.Contains("recursive", StringComparison.Ordinal));
    }

    [Fact]
    public async Task JevProfile_DescribesGovernanceAndEvidencePolicies()
    {
        var client = factory.CreateClient();

        var profile = await client.GetFromJsonAsync<JevProfileDto>(
            "/api/assistant/jev",
            CancellationToken.None);

        Assert.NotNull(profile);
        Assert.True(profile.Enabled);
        Assert.Contains(JevRoutes.Restricted, profile.Routes);
        Assert.Contains(JevEvidence.Combined, profile.EvidencePolicies);
        Assert.Contains(profile.Enforcement, item => item.Contains("unsupported mutations", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AgentHarnessProfile_DescribesRuntimeBudgetsAndToolPolicy()
    {
        var client = factory.CreateClient();

        var profile = await client.GetFromJsonAsync<AgentHarnessProfileDto>(
            "/api/assistant/harness",
            CancellationToken.None);

        Assert.NotNull(profile);
        Assert.True(profile.Enabled);
        Assert.Equal(120, profile.MaximumRunDurationSeconds);
        Assert.Equal(20, profile.MaximumConversationMessages);
        Assert.Equal(5, profile.MaximumToolIterations);
        Assert.Contains("search_products", profile.AllowedTools);
        Assert.Contains(profile.Controls, item => item.Contains("tool allowlisting", StringComparison.Ordinal));
        Assert.Contains(profile.Controls, item => item.Contains("JEV", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MultiAgentProfile_DescribesOrchestratorAndSpecialists()
    {
        var client = factory.CreateClient();

        var profile = await client.GetFromJsonAsync<MultiAgentProfileDto>(
            "/api/assistant/agents",
            CancellationToken.None);

        Assert.NotNull(profile);
        Assert.True(profile.Enabled);
        Assert.Equal("NexaStore Orchestrator", profile.Orchestrator);
        Assert.Equal(1, profile.MaximumHandoffs);
        Assert.Equal(6, profile.Agents.Count);
        Assert.Contains(profile.Agents, agent => agent.Id == NexaStoreAgentIds.Policy);
        Assert.Contains(profile.Agents, agent => agent.Id == NexaStoreAgentIds.Enterprise);
        Assert.Contains(profile.Agents, agent => agent.Id == NexaStoreAgentIds.CommerceOperations);
        Assert.Contains(profile.Controls, item => item.Contains("least-privilege", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AgentRuntimeProfile_DescribesMafBoundary()
    {
        var client = factory.CreateClient();

        var profile = await client.GetFromJsonAsync<AgentRuntimeProfileDto>(
            "/api/assistant/runtime",
            CancellationToken.None);

        Assert.NotNull(profile);
        Assert.Equal(AgentRunTimeProviders.MicrosoftAgentFramework, profile.Provider);
        Assert.Equal("Microsoft Agent Framework", profile.Framework);
        Assert.True(profile.RunsLocally);
        Assert.Contains(profile.FrameworkResponsibilities, item => item.Contains("ChatClientAgent", StringComparison.Ordinal));
        Assert.Contains(profile.ApplicationResponsibilities, item => item.Contains("JEV", StringComparison.Ordinal));
        Assert.Contains(profile.ReusedComponents, item => item.Contains("MCP", StringComparison.Ordinal));
    }

    [Fact]
    public void AgentRuntime_ResolvesMicrosoftAgentFrameworkAdapter()
    {
        using var scope = factory.Services.CreateScope();

        var runtime = scope.ServiceProvider.GetRequiredService<IAgentExecutionRuntime>();

        Assert.IsType<MicrosoftAgentFrameworkExecutionRuntime>(runtime);
        Assert.Equal(AgentRunTimeProviders.MicrosoftAgentFramework, runtime.Name);
    }

    [Fact]
#pragma warning disable OPENAI001 // Verifies the intentionally selected Responses API adapter.
    public void OpenAiProvider_UsesResponsesApiAdapter()
    {
        var chatClient = factory.Services.GetRequiredService<IChatClient>();

        Assert.NotNull(chatClient.GetService<ResponsesClient>());
    }
#pragma warning restore OPENAI001

    [Fact]
    public async Task AssistantStream_ReturnsServerSentEvents()
    {
        var client = factory.CreateClient();
        var request = new AssistantChatRequest(
            [new AssistantMessageDto("user", "What is VRAM?")]);

        var response = await client.PostAsJsonAsync(
            "/api/assistant/chat/stream",
            request,
            CancellationToken.None);
        var body = await response.Content.ReadAsStringAsync(CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("event: started", body);
        Assert.Contains("\"responseStyle\":\"balanced\"", body);
        Assert.Contains("event: delta", body);
        Assert.Contains("event: tool", body);
        Assert.Contains("event: handoff", body);
        Assert.Contains("\"toAgent\":\"NexaStore Sales Agent\"", body);
        Assert.Contains("event: governance", body);
        Assert.Contains("event: verification", body);
        Assert.Contains("\"route\":", body);
        Assert.Contains("\"evidenceRequirement\":", body);
        Assert.Contains("\"passed\":true", body);
        Assert.DoesNotContain("\"Route\":", body);
        Assert.DoesNotContain("\"Passed\":", body);
        Assert.Contains("search_products", body);
        Assert.Contains("Test response", body);
        Assert.Contains("event: done", body);
        Assert.Contains("\"chunks\":1", body);
    }

    [Fact]
    public async Task AiTools_SearchSeededCatalogAndExposeGovernedOperations()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tools = scope.ServiceProvider.GetRequiredService<NexaStoreAiTools>();

        var search = await tools.SearchProductsAsync(
            keyword: null,
            category: null,
            brand: null,
            maximumPrice: null,
            minimumRamGb: 64,
            minimumVramGb: 16,
            aiReady: true,
            localLlmReady: true,
            CancellationToken.None);
        var names = tools.CreateAll().Select(tool => tool.Name).ToArray();

        Assert.Null(search.Error);
        Assert.NotEmpty(search.Items);
        Assert.All(search.Items, product =>
        {
            Assert.True(product.AiReady);
            Assert.True(product.LocalLlmReady);
        });
        Assert.Equal(
            ["search_products", "get_product_details", "list_product_categories", "check_inventory", "search_knowledge_base", "get_cart", "add_to_cart", "update_cart_item", "remove_cart_item", "prepare_order", "place_order"],
            names);
    }

    [Fact]
    public async Task CommerceAgentTools_PausesForHumanApprovalAndExecutesIdempotently()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tools = scope.ServiceProvider.GetRequiredService<NexaStoreAiTools>();
        var product = (await tools.SearchProductsAsync(
            keyword: "NexaBook AI Studio 16",
            cancellationToken: CancellationToken.None)).Items.Single();

        var cart = await tools.AddToCartAsync(product.ProductId, 1, CancellationToken.None);
        var preview = await tools.PrepareOrderAsync(
            "Aarav Sharma",
            "101 Developer Avenue",
            "Bengaluru",
            "Karnataka",
            "560001",
            "IN",
            CancellationToken.None);

        Assert.True(cart.Success);
        Assert.True(preview.Success);
        Assert.NotNull(preview.ConfirmationCode);
        Assert.True(preview.TotalAmount > preview.Subtotal);
        var db = scope.ServiceProvider.GetRequiredService<NexaStoreDbContext>();
        var workflow = await db.AgentWorkflowStates.AsNoTracking().SingleAsync();
        Assert.Equal(64, workflow.ConfirmationHash.Length);
        Assert.DoesNotContain(preview.ConfirmationCode!, workflow.Payload, StringComparison.OrdinalIgnoreCase);

        var pending = await tools.PlaceOrderAsync(preview.ConfirmationCode!, CancellationToken.None);
        var pendingReplay = await tools.PlaceOrderAsync(preview.ConfirmationCode!, CancellationToken.None);

        Assert.False(pending.Success);
        Assert.True(pending.ApprovalRequired);
        Assert.Equal(pending.ApprovalId, pendingReplay.ApprovalId);
        var approvals = scope.ServiceProvider.GetRequiredService<HumanApprovalService>();
        var executed = await approvals.ApproveOrderAsync(
            pending.ApprovalId!.Value,
            workflow.CustomerId,
            new HumanApprovalDecisionRequest("Approved during integration test", "integration-test"),
            CancellationToken.None);
        var replay = await approvals.ApproveOrderAsync(
            pending.ApprovalId.Value,
            workflow.CustomerId,
            new HumanApprovalDecisionRequest("Replay", "integration-test"),
            CancellationToken.None);

        Assert.Equal(HumanApprovalStatuses.Executed, executed!.Status);
        Assert.NotNull(executed.OrderId);
        Assert.Equal(executed.OrderId, replay!.OrderId);
    }

    [Fact]
    public async Task CommerceAgentTools_DuplicateParallelAddExecutesOnlyOncePerAgentRun()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tools = scope.ServiceProvider.GetRequiredService<NexaStoreAiTools>();
        var product = (await tools.SearchProductsAsync(
            keyword: "NexaGPU A6000",
            cancellationToken: CancellationToken.None)).Items.Single();
        var before = await tools.GetCartAsync(CancellationToken.None);
        var originalQuantity = before.Cart?.Items
            .SingleOrDefault(item => item.ProductId == product.ProductId)?.Quantity ?? 0;

        try
        {
            var calls = await Task.WhenAll(
                tools.AddToCartAsync(product.ProductId, 1, CancellationToken.None),
                tools.AddToCartAsync(product.ProductId, 1, CancellationToken.None));
            Assert.All(
                calls,
                result => Assert.True(result.Success, result.Error));

            var after = await tools.GetCartAsync(CancellationToken.None);
            var resultingQuantity = after.Cart!.Items
                .Single(item => item.ProductId == product.ProductId).Quantity;

            Assert.Equal(originalQuantity + 1, resultingQuantity);
        }
        finally
        {
            var current = await tools.GetCartAsync(CancellationToken.None);
            var currentQuantity = current.Cart?.Items
                .SingleOrDefault(item => item.ProductId == product.ProductId)?.Quantity ?? 0;
            if (originalQuantity == 0 && currentQuantity > 0)
            {
                await tools.RemoveCartItemAsync(product.ProductId, CancellationToken.None);
            }
            else if (originalQuantity > 0 && currentQuantity != originalQuantity)
            {
                await tools.UpdateCartItemAsync(
                    product.ProductId,
                    originalQuantity,
                    CancellationToken.None);
            }
        }
    }

    [Fact]
    public async Task AiInventoryTool_RejectsUnsafeQuantityWithoutReadingInventory()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tools = scope.ServiceProvider.GetRequiredService<NexaStoreAiTools>();

        var result = await tools.CheckInventoryAsync(Guid.NewGuid(), 21, CancellationToken.None);

        Assert.False(result.IsAvailable);
        Assert.Equal("Quantity must be between 1 and 20.", result.Error);
    }

    [Fact]
    public async Task LiveHealth_DoesNotDependOnDatabaseChecks()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health/live", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Preflight_FromConfiguredFrontend_ReturnsCorsHeaders()
    {
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/products");
        request.Headers.Add("Origin", "http://localhost:5173");
        request.Headers.Add("Access-Control-Request-Method", "GET");

        var response = await client.SendAsync(request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(
            "http://localhost:5173",
            response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }
}
