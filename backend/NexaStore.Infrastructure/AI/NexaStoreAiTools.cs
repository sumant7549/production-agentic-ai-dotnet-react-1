using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NexaStore.Application.Abstractions;
using NexaStore.Application.AI;
using NexaStore.Application.Catalog;
using NexaStore.Application.Common;
using NexaStore.Application.Configuration;
using NexaStore.Application.Cart;
using NexaStore.Application.Knowledge;
using NexaStore.Application.Orders;
using NexaStore.Infrastructure.Security;

namespace NexaStore.Infrastructure.AI;

public sealed class NexaStoreAiTools(
    IProductService products,
    IInventoryService inventory,
    IKnowledgeService knowledge,
    ICartService carts,
    IOrderService orders,
    CommerceOptions commerceOptions,
    CommerceAgentOptions commerceAgentOptions,
    OrderConfirmationStore confirmations,
    HumanApprovalService approvals,
    AiToolActivityTracker activityTracker,
    IServiceScopeFactory scopeFactory,
    PromptSecurityService promptSecurity,
    ILogger<NexaStoreAiTools> logger)
{
    private readonly ConcurrentDictionary<(Guid ProductId, int Quantity), Lazy<Task<CartToolResult>>>
        _addToCartOperations = new();

    public IList<AITool> CreateAll() =>
    [
        AIFunctionFactory.Create(
            (Func<string?, string?, string?, decimal?, int?, int?, bool?, bool?, CancellationToken,
                Task<ProductSearchToolResult>>)SearchProductsAsync,
            name: "search_products",
            description: "Search the live NexaStore product catalog using optional purchasing requirements."),
        AIFunctionFactory.Create(
            (Func<Guid, CancellationToken, Task<ProductDetailsLookupToolResult>>)GetProductDetailsAsync,
            name: "get_product_details",
            description: "Get current specifications, capabilities, price, and stock for one product ID returned by search_products."),
        AIFunctionFactory.Create(
            (Func<CancellationToken, Task<IReadOnlyCollection<CategoryToolResult>>>)ListCategoriesAsync,
            name: "list_product_categories",
            description: "List the current NexaStore product categories and their slugs."),
        AIFunctionFactory.Create(
            (Func<Guid, int, CancellationToken, Task<InventoryToolResult>>)CheckInventoryAsync,
            name: "check_inventory",
            description: "Check whether a requested quantity of a product is currently available. Use a product ID returned by search_products."),
        AIFunctionFactory.Create(
            (Func<string, int, CancellationToken, Task<KnowledgeSearchToolResult>>)SearchKnowledgeAsync,
            name: "search_knowledge_base",
            description: "Search NexaStore PDFs for policies, support guidance, buying advice, customer programs, product manuals, and catalogues. Cite returned sources as [title, p. page]."),
        AIFunctionFactory.Create(
            (Func<CancellationToken, Task<CartToolResult>>)GetCartAsync,
            name: "get_cart",
            description: "Read the configured demo customer's current cart."),
        AIFunctionFactory.Create(
            (Func<Guid, int, CancellationToken, Task<CartToolResult>>)AddToCartAsync,
            name: "add_to_cart",
            description: "Add an explicitly requested product and quantity to the configured demo customer's cart."),
        AIFunctionFactory.Create(
            (Func<Guid, int, CancellationToken, Task<CartToolResult>>)UpdateCartItemAsync,
            name: "update_cart_item",
            description: "Update the quantity of an existing item in the configured demo customer's cart."),
        AIFunctionFactory.Create(
            (Func<Guid, CancellationToken, Task<CartToolResult>>)RemoveCartItemAsync,
            name: "remove_cart_item",
            description: "Remove an explicitly requested product from the configured demo customer's cart."),
        AIFunctionFactory.Create(
            (Func<string, string, string, string, string, string, CancellationToken, Task<OrderPreviewToolResult>>)PrepareOrderAsync,
            name: "prepare_order",
            description: "Prepare a non-mutating checkout preview and confirmation code using the current cart and shipping address."),
        AIFunctionFactory.Create(
            (Func<string, CancellationToken, Task<OrderPlacementToolResult>>)PlaceOrderAsync,
            name: "place_order",
            description: "Submit the prepared order for mandatory human approval using the exact unexpired confirmation code explicitly confirmed by the user. This does not execute the order.")
    ];

    [Description("Search the live NexaStore product catalog using optional purchasing requirements.")]
    public async Task<ProductSearchToolResult> SearchProductsAsync(
        [Description("Optional distinctive product name, SKU, brand, or specific use-case term. Do not pass the complete user request, category phrases, or RAM, VRAM, price, and capability requirements here; use their structured parameters instead.")] string? keyword = null,
        [Description("Category name or slug, when known.")] string? category = null,
        [Description("Brand name, when requested.")] string? brand = null,
        [Description("Maximum price in the product's listed currency, when the user gives a budget.")] decimal? maximumPrice = null,
        [Description("Minimum system RAM in GB, when required.")] int? minimumRamGb = null,
        [Description("Minimum dedicated GPU VRAM in GB, when required.")] int? minimumVramGb = null,
        [Description("True when the product must be suitable for AI workloads.")] bool? aiReady = null,
        [Description("True when the product must support local LLM workloads.")] bool? localLlmReady = null,
        CancellationToken cancellationToken = default)
    {
        if (maximumPrice < 0 || minimumRamGb < 0 || minimumVramGb < 0)
        {
            return new ProductSearchToolResult(
                0,
                [],
                "Price, RAM, and VRAM filters cannot be negative.");
        }

        var result = await products.GetProductsAsync(new ProductSearchRequest(
            Keyword: Normalize(keyword),
            Category: Normalize(category),
            Brand: Normalize(brand),
            MaximumPrice: maximumPrice,
            MinimumRamGb: minimumRamGb,
            MinimumVramGb: minimumVramGb,
            AiReady: aiReady,
            LocalLlmReady: localLlmReady,
            PageSize: 5), cancellationToken);

        activityTracker.Record("search_products", "Searched the live product catalog");
        logger.LogInformation("AI tool search_products returned {Count} of {Total} products", result.Items.Count, result.TotalCount);

        return new ProductSearchToolResult(
            result.TotalCount,
            result.Items.Select(item => new ProductSummaryToolResult(
                item.Id,
                item.Sku,
                item.Name,
                item.Brand,
                item.Category,
                item.ShortDescription,
                item.Price,
                item.Currency,
                item.StockQuantity,
                item.IsAiReady,
                item.IsLocalLlmReady)).ToArray(),
            null);
    }

    [Description("Get current product details for an ID returned by search_products.")]
    public async Task<ProductDetailsLookupToolResult> GetProductDetailsAsync(
        [Description("The product ID returned by search_products.")] Guid productId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var product = await products.GetProductByIdAsync(productId, cancellationToken);
            activityTracker.Record("get_product_details", "Read live product specifications");
            logger.LogInformation("AI tool get_product_details read product {ProductId}", productId);

            return new ProductDetailsLookupToolResult(true, new ProductDetailsToolResult(
                product.Id,
                product.Sku,
                product.Name,
                product.Brand,
                product.Category,
                product.Description,
                product.Price,
                product.Currency,
                product.StockQuantity,
                product.TechnicalSpecifications,
                product.Capabilities,
                product.Tags), null);
        }
        catch (NotFoundException)
        {
            return new ProductDetailsLookupToolResult(false, null, "Product was not found.");
        }
    }

    [Description("List the live NexaStore product categories.")]
    public async Task<IReadOnlyCollection<CategoryToolResult>> ListCategoriesAsync(
        CancellationToken cancellationToken = default)
    {
        var categories = await products.GetCategoriesAsync(cancellationToken);
        activityTracker.Record("list_product_categories", "Read live product categories");
        logger.LogInformation("AI tool list_product_categories returned {Count} categories", categories.Count);
        return categories.Select(category => new CategoryToolResult(
            category.Name,
            category.Slug,
            category.Description)).ToArray();
    }

    [Description("Check current inventory availability for a product and requested quantity.")]
    public async Task<InventoryToolResult> CheckInventoryAsync(
        [Description("The product ID returned by search_products.")] Guid productId,
        [Description("Desired quantity. Must be from 1 through 20.")] int quantity,
        CancellationToken cancellationToken = default)
    {
        if (quantity is < 1 or > 20)
        {
            return new InventoryToolResult(productId, quantity, false, 0, "Quantity must be between 1 and 20.");
        }

        try
        {
            var availability = await inventory.CheckAvailabilityAsync(productId, quantity, cancellationToken);
            activityTracker.Record("check_inventory", "Checked live inventory availability");
            logger.LogInformation(
                "AI tool check_inventory checked product {ProductId} for quantity {Quantity}",
                productId,
                quantity);

            return new InventoryToolResult(
                availability.ProductId,
                availability.RequestedQuantity,
                availability.IsAvailable,
                availability.QuantityAvailable,
                null);
        }
        catch (NotFoundException)
        {
            return new InventoryToolResult(productId, quantity, false, 0, "Product inventory was not found.");
        }
    }

    [Description("Search the indexed NexaStore PDF knowledge base and return source-grounded passages.")]
    public async Task<KnowledgeSearchToolResult> SearchKnowledgeAsync(
        [Description("A focused semantic search query describing the information needed.")] string query,
        [Description("Number of passages to return, from 1 through 8.")] int limit = 5,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new KnowledgeSearchToolResult([], "A search query is required.");
        }

        var results = await knowledge.SearchAsync(query, Math.Clamp(limit, 1, 8), cancellationToken);
        var safeResults = results.Where(result => !promptSecurity.IsUnsafeRetrievedContent(result.Content)).ToArray();
        if (safeResults.Length != results.Count)
            logger.LogWarning("Excluded {Count} retrieved passages containing instruction-like prompt injection content", results.Count - safeResults.Length);
        activityTracker.Record("search_knowledge_base", "Searched the indexed NexaStore documents");
        logger.LogInformation("AI tool search_knowledge_base returned {Count} passages", results.Count);
        return new KnowledgeSearchToolResult(
            safeResults.Select(result => new KnowledgePassageToolResult(
                result.DocumentTitle,
                result.Category,
                result.SourcePath,
                result.PageNumber,
                result.Content,
                result.Relevance,
                result.RetrievalMethod,
                result.Citation)).ToArray(),
            safeResults.Length == 0
                ? "INSUFFICIENT_EVIDENCE: no passage met the configured grounding threshold. Say that the indexed documents do not establish the answer."
                : null);
    }

    [Description("Read the configured demo customer's current cart.")]
    public async Task<CartToolResult> GetCartAsync(CancellationToken cancellationToken = default)
    {
        var cart = await carts.GetCartAsync(commerceAgentOptions.CustomerId, cancellationToken);
        activityTracker.Record("get_cart", "Read the current customer cart");
        return new CartToolResult(true, cart, null);
    }

    [Description("Add an explicitly requested product to the configured demo customer's cart.")]
    public Task<CartToolResult> AddToCartAsync(
        [Description("Product ID returned by search_products.")] Guid productId,
        [Description("Explicitly requested quantity from 1 through 20.")] int quantity,
        CancellationToken cancellationToken = default)
    {
        if (quantity is < 1 or > 20)
        {
            return Task.FromResult(
                new CartToolResult(false, null, "Quantity must be between 1 and 20."));
        }

        // Function-calling models may emit the same non-idempotent tool call more
        // than once in a single run. NexaStoreAiTools is request-scoped, so caching
        // this operation prevents a duplicate invocation from adding the quantity
        // twice or racing the first database update.
        return _addToCartOperations.GetOrAdd(
            (productId, quantity),
            _ => new Lazy<Task<CartToolResult>>(
                () => AddToCartCoreAsync(productId, quantity, cancellationToken),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    private async Task<CartToolResult> AddToCartCoreAsync(
        Guid productId,
        int quantity,
        CancellationToken cancellationToken)
    {
        try
        {
            var cart = await ExecuteCartMutationAsync(
                service => service.AddItemAsync(
                    commerceAgentOptions.CustomerId,
                    new AddCartItemRequest(productId, quantity),
                    cancellationToken),
                cancellationToken);
            activityTracker.Record("add_to_cart", "Added the requested product to the customer cart");
            return new CartToolResult(true, cart, null);
        }
        catch (Exception exception) when (exception is NotFoundException
                                          or ApplicationValidationException
                                          or DbUpdateConcurrencyException)
        {
            return new CartToolResult(false, null, exception.Message);
        }
    }

    [Description("Update the quantity of an existing cart item.")]
    public async Task<CartToolResult> UpdateCartItemAsync(
        Guid productId,
        int quantity,
        CancellationToken cancellationToken = default)
    {
        if (quantity is < 1 or > 20)
        {
            return new CartToolResult(false, null, "Quantity must be between 1 and 20.");
        }

        try
        {
            var cart = await ExecuteCartMutationAsync(
                service => service.UpdateItemAsync(
                    commerceAgentOptions.CustomerId,
                    productId,
                    new UpdateCartItemRequest(quantity),
                    cancellationToken),
                cancellationToken);
            activityTracker.Record("update_cart_item", "Updated the customer cart quantity");
            return new CartToolResult(true, cart, null);
        }
        catch (Exception exception) when (exception is NotFoundException
                                          or ApplicationValidationException
                                          or DbUpdateConcurrencyException)
        {
            return new CartToolResult(false, null, exception.Message);
        }
    }

    [Description("Remove an explicitly requested product from the customer cart.")]
    public async Task<CartToolResult> RemoveCartItemAsync(
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var cart = await ExecuteCartMutationAsync(
                async service =>
                {
                    await service.RemoveItemAsync(
                        commerceAgentOptions.CustomerId,
                        productId,
                        cancellationToken);
                    return await service.GetCartAsync(
                        commerceAgentOptions.CustomerId,
                        cancellationToken);
                },
                cancellationToken);
            activityTracker.Record("remove_cart_item", "Removed the requested product from the customer cart");
            return new CartToolResult(true, cart, null);
        }
        catch (Exception exception) when (exception is NotFoundException
                                          or ApplicationValidationException
                                          or DbUpdateConcurrencyException)
        {
            return new CartToolResult(false, null, exception.Message);
        }
    }

    [Description("Prepare an order preview and confirmation code without placing the order.")]
    public async Task<OrderPreviewToolResult> PrepareOrderAsync(
        string recipientName,
        string line1,
        string city,
        string stateOrProvince,
        string postalCode,
        string countryCode,
        CancellationToken cancellationToken = default)
    {
        if (new[] { recipientName, line1, city, stateOrProvince, postalCode, countryCode }
            .Any(string.IsNullOrWhiteSpace))
        {
            return OrderPreviewToolResult.Failed("A complete shipping address is required.");
        }

        var cart = await carts.GetCartAsync(commerceAgentOptions.CustomerId, cancellationToken);
        if (cart.Items.Count == 0)
        {
            return OrderPreviewToolResult.Failed("The cart is empty.");
        }

        var address = new AddressDto(
            recipientName.Trim(), line1.Trim(), null, city.Trim(), stateOrProvince.Trim(),
            postalCode.Trim(), countryCode.Trim().ToUpperInvariant(), null);
        var shipping = cart.Subtotal >= commerceOptions.FreeShippingThreshold
            ? 0m
            : commerceOptions.StandardShippingAmount;
        var tax = decimal.Round(cart.Subtotal * commerceOptions.TaxRate, 2, MidpointRounding.AwayFromZero);
        var confirmation = await confirmations.CreateAsync(
            commerceAgentOptions.CustomerId,
            address,
            address,
            CreateCartFingerprint(cart),
            cancellationToken);
        activityTracker.Record("prepare_order", "Prepared checkout totals and an order confirmation code");
        return new OrderPreviewToolResult(
            true,
            confirmation.Code,
            confirmation.ExpiresAt,
            cart.Items,
            cart.Subtotal,
            shipping,
            tax,
            cart.Subtotal + shipping + tax,
            cart.Currency,
            null);
    }

    [Description("Submit a previously prepared order for mandatory human approval using the exact confirmation code explicitly confirmed by the user.")]
    public async Task<OrderPlacementToolResult> PlaceOrderAsync(
        string confirmationCode,
        CancellationToken cancellationToken = default)
    {
        var confirmation = string.IsNullOrWhiteSpace(confirmationCode)
            ? null
            : await confirmations.FindAsync(confirmationCode, cancellationToken);
        if (confirmation is null || confirmation.CustomerId != commerceAgentOptions.CustomerId)
        {
            return OrderPlacementToolResult.Failed("The order confirmation code is invalid or expired. Prepare the order again.");
        }

        if (confirmation.OrderId is Guid existingOrderId)
        {
            var existing = await orders.GetOrderAsync(existingOrderId, cancellationToken);
            return OrderPlacementToolResult.From(existing, true);
        }

        var cart = await carts.GetCartAsync(commerceAgentOptions.CustomerId, cancellationToken);
        if (!string.Equals(confirmation.CartFingerprint, CreateCartFingerprint(cart), StringComparison.Ordinal))
        {
            return OrderPlacementToolResult.Failed(
                "The cart changed after the preview. Prepare and confirm a new order summary.");
        }

        var approval = await approvals.RequestOrderApprovalAsync(confirmation, cart, cancellationToken);
        activityTracker.Record("place_order", "Submitted the confirmed order for human approval");
        activityTracker.RecordApproval(approval);
        return OrderPlacementToolResult.PendingApproval(approval);
    }

    private static string CreateCartFingerprint(CartDto cart) =>
        $"{cart.Currency}:{cart.Subtotal}:{string.Join('|', cart.Items.OrderBy(item => item.ProductId).Select(item => $"{item.ProductId:N}:{item.Quantity}:{item.UnitPrice}"))}";

    private async Task<T> ExecuteCartMutationAsync<T>(
        Func<ICartService, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var scopedCartService = scope.ServiceProvider.GetRequiredService<ICartService>();
            try
            {
                return await operation(scopedCartService);
            }
            catch (DbUpdateConcurrencyException) when (attempt == 1)
            {
                logger.LogWarning(
                    "Cart changed during an AI tool operation. Retrying with a fresh database context");
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        throw new InvalidOperationException("The cart mutation retry loop completed unexpectedly.");
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record ProductSearchToolResult(
    int TotalCount,
    IReadOnlyCollection<ProductSummaryToolResult> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Error);

public sealed record ProductSummaryToolResult(
    Guid ProductId,
    string Sku,
    string Name,
    string Brand,
    string Category,
    string Description,
    decimal Price,
    string Currency,
    int QuantityAvailable,
    bool AiReady,
    bool LocalLlmReady);

public sealed record ProductDetailsToolResult(
    Guid ProductId,
    string Sku,
    string Name,
    string Brand,
    string Category,
    string Description,
    decimal Price,
    string Currency,
    int QuantityAvailable,
    ProductTechnicalSpecificationsDto TechnicalSpecifications,
    ProductCapabilitiesDto Capabilities,
    IReadOnlyCollection<string> Tags);

public sealed record ProductDetailsLookupToolResult(
    bool Found,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] ProductDetailsToolResult? Product,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Error);

public sealed record CategoryToolResult(string Name, string Slug, string? Description);

public sealed record InventoryToolResult(
    Guid ProductId,
    int RequestedQuantity,
    bool IsAvailable,
    int QuantityAvailable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Error);

public sealed record KnowledgeSearchToolResult(
    IReadOnlyCollection<KnowledgePassageToolResult> Passages,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Error);

public sealed record KnowledgePassageToolResult(
    string Title,
    string Category,
    string SourcePath,
    int PageNumber,
    string Content,
    double Relevance,
    string RetrievalMethod,
    string Citation);

public sealed record CartToolResult(
    bool Success,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CartDto? Cart,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Error);

public sealed record OrderPreviewToolResult(
    bool Success,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? ConfirmationCode,
    DateTimeOffset? ExpiresAt,
    IReadOnlyCollection<CartItemDto> Items,
    decimal Subtotal,
    decimal ShippingAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    string Currency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Error)
{
    public static OrderPreviewToolResult Failed(string error) =>
        new(false, null, null, [], 0m, 0m, 0m, 0m, "INR", error);
}

public sealed record OrderPlacementToolResult(
    bool Success,
    bool IdempotentReplay,
    bool ApprovalRequired,
    Guid? ApprovalId,
    string? ApprovalStatus,
    Guid? OrderId,
    string? OrderNumber,
    decimal TotalAmount,
    string Currency,
    string? Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Error)
{
    public static OrderPlacementToolResult From(OrderDto order, bool replay) =>
        new(
            true,
            replay, false, null, null,
            order.Id,
            order.OrderNumber,
            order.TotalAmount,
            order.Currency,
            order.OrderStatus.ToString(),
            null);

    public static OrderPlacementToolResult PendingApproval(HumanApprovalDto approval) =>
        new(false, false, true, approval.Id, approval.Status, null, null, 0m, "INR", null, null);

    public static OrderPlacementToolResult Failed(string error) =>
        new(false, false, false, null, null, null, null, 0m, "INR", null, error);
}
