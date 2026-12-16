using Microsoft.EntityFrameworkCore;
using NexaStore.Application.Abstractions;
using NexaStore.Application.AI;
using NexaStore.Application.Cart;
using NexaStore.Application.Common;
using NexaStore.Application.Orders;
using NexaStore.Infrastructure.Persistence;

namespace NexaStore.Infrastructure.AI
{
    public sealed record HumanApprovalDecisionRequest(string? Reason = null, string Actor = "demo-human-operator");

    public sealed class HumanApprovalService(
        NexaStoreDbContext db,
        ICartService carts,
        IOrderService orders,
        OrderConfirmationStore confirmations,
        TimeProvider timeProvider)
    {
        public async Task<HumanApprovalDto> RequestOrderApprovalAsync(
            PendingOrderConfirmation confirmation,
            CartDto cart,
            CancellationToken cancellationToken)
        {
            var existing = await db.HumanApprovalRequests
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.WorkflowStateId == confirmation.StateId, cancellationToken);
            if (existing is not null) return await ToDtoAsync(existing, cancellationToken);

            var request = new HumanApprovalRequest(
                confirmation.CustomerId,
                confirmation.StateId,
                "place-order",
                $"Place an order containing {cart.Items.Sum(x => x.Quantity)} item(s) with cart subtotal {cart.Currency} {cart.Subtotal:N2}.",
                timeProvider.GetUtcNow(),
                confirmation.ExpiresAt);
            db.HumanApprovalRequests.Add(request);
            await db.SaveChangesAsync(cancellationToken);
            return ToDto(request);
        }

        public async Task<IReadOnlyList<HumanApprovalDto>> ListAsync(Guid customerId, CancellationToken cancellationToken)
        {
            var query = db.HumanApprovalRequests.AsNoTracking().Where(x => x.CustomerId == customerId);
            var requests = db.Database.ProviderName?.Contains("Sqlite", StringComparison.Ordinal) == true
                ? (await query.ToListAsync(cancellationToken)).OrderByDescending(x => x.CreatedAt).Take(25).ToList()
                : await query.OrderByDescending(x => x.CreatedAt).Take(25).ToListAsync(cancellationToken);
            var result = new List<HumanApprovalDto>(requests.Count);
            foreach (var request in requests) result.Add(await ToDtoAsync(request, cancellationToken));
            return result;
        }

        public async Task<HumanApprovalDto?> GetAsync(Guid id, Guid customerId, CancellationToken cancellationToken)
        {
            var request = await db.HumanApprovalRequests.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == id && x.CustomerId == customerId, cancellationToken);
            return request is null ? null : await ToDtoAsync(request, cancellationToken);
        }

        public async Task<HumanApprovalDto?> RejectAsync(Guid id, Guid customerId, HumanApprovalDecisionRequest decision,
            CancellationToken cancellationToken)
        {
            var request = await db.HumanApprovalRequests
                .SingleOrDefaultAsync(x => x.Id == id && x.CustomerId == customerId, cancellationToken);
            if (request is null) return null;
            if (request.Status == HumanApprovalStatuses.Pending)
            {
                request.Reject(NormalizeActor(decision.Actor), decision.Reason?.Trim(), timeProvider.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
            }
            return await ToDtoAsync(request, cancellationToken);
        }

        public async Task<HumanApprovalDto?> ApproveOrderAsync(Guid id, Guid customerId,
            HumanApprovalDecisionRequest decision, CancellationToken cancellationToken)
        {
            var request = await db.HumanApprovalRequests
                .SingleOrDefaultAsync(x => x.Id == id && x.CustomerId == customerId, cancellationToken);
            if (request is null) return null;
            if (request.Status is HumanApprovalStatuses.Executed or HumanApprovalStatuses.Rejected or HumanApprovalStatuses.Failed)
                return await ToDtoAsync(request, cancellationToken);

            var confirmation = await confirmations.FindByStateIdAsync(request.WorkflowStateId, cancellationToken);
            if (confirmation is null || confirmation.ExpiresAt <= timeProvider.GetUtcNow())
            {
                request.Expire(timeProvider.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
                return ToDto(request);
            }

            await confirmation.Gate.WaitAsync(cancellationToken);
            try
            {
                await db.Entry(request).ReloadAsync(cancellationToken);
                if (request.Status == HumanApprovalStatuses.Executed) return await ToDtoAsync(request, cancellationToken);
                if (request.Status != HumanApprovalStatuses.Pending) return await ToDtoAsync(request, cancellationToken);

                request.Approve(NormalizeActor(decision.Actor), decision.Reason?.Trim(), timeProvider.GetUtcNow());
                var cart = await carts.GetCartAsync(customerId, cancellationToken);
                if (!string.Equals(confirmation.CartFingerprint, CreateCartFingerprint(cart), StringComparison.Ordinal))
                {
                    request.Fail("The cart changed after approval was requested. Prepare the order again.");
                    await db.SaveChangesAsync(cancellationToken);
                    return ToDto(request);
                }

                var order = await orders.CreateOrderAsync(
                    new CreateOrderRequest(customerId, confirmation.ShippingAddress, confirmation.BillingAddress),
                    cancellationToken);
                request.Complete(order.Id);
                await confirmations.CompleteAsync(confirmation.StateId, order.Id, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                return ToDto(request, order);
            }
            catch (Exception exception) when (exception is NotFoundException or ApplicationValidationException)
            {
                request.Fail(exception.Message);
                await db.SaveChangesAsync(cancellationToken);
                return ToDto(request);
            }
            finally { confirmation.Gate.Release(); }
        }

        private async Task<HumanApprovalDto> ToDtoAsync(HumanApprovalRequest request, CancellationToken cancellationToken)
        {
            OrderDto? order = null;
            if (request.OrderId is Guid orderId)
            {
                try { order = await orders.GetOrderAsync(orderId, cancellationToken); }
                catch (NotFoundException) { }
            }
            return ToDto(request, order);
        }

        private static HumanApprovalDto ToDto(HumanApprovalRequest request, OrderDto? order = null) =>
            new(request.Id, request.Action, "high", request.Status, request.Summary, request.ExpiresAt,
                request.OrderId, order?.OrderNumber, request.Error);

        private static string NormalizeActor(string actor) =>
            string.IsNullOrWhiteSpace(actor) ? "demo-human-operator" : actor.Trim()[..Math.Min(actor.Trim().Length, 200)];

        private static string CreateCartFingerprint(CartDto cart) =>
            $"{cart.Currency}:{cart.Subtotal}:{string.Join('|', cart.Items.OrderBy(item => item.ProductId).Select(item => $"{item.ProductId:N}:{item.Quantity}:{item.UnitPrice}"))}";
    }
}