// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// One settled payment of the order a client merge left paid twice (#7486 layer 8d, boards MergeDoublePay / DeskMergeDoublePay): how it was paid and when. `IsDuplicate` is the payment settled
// LATER — the one «Повернути одну» pays back (owner 20.11); the sheet says «з дубля» on it.
public sealed record MergeDoublePayment(Guid PaymentId, long AmountKopecks, string? AcceptedMethod, string? Provider, DateTimeOffset SettledAtUtc, bool IsDuplicate);

// What the sheet of a «Подвійна оплата після злиття» row asks of the host's money and of the item itself. Each operation resolves its handlers from a fresh scope (ADR-0014): the sheet shares
// the circuit with the page and the payments cell, and two overlapping reads on one DbContext is #2453.
public interface IMergeDoublePaidClient
{
    /// <summary>The two settled payments of the order, the one settled first first.</summary>
    Task<IReadOnlyList<MergeDoublePayment>> GetPaymentsAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken);

    /// <summary>«Повернути одну»: the payment settled later is marked owed back and the merge item closes at once — the one «Повернути» item that follows is the only open item about this money.</summary>
    Task<PaymentDto> ReturnOneAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken);

    /// <summary>«Залишити як переплату»: the money stays on the order by agreement, and the item closes.</summary>
    Task KeepAsOverpaymentAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken);
}

public sealed class MergeDoublePaidClient : IMergeDoublePaidClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;

    private readonly IServiceProvider? _circuit;

    // `circuit` IS the circuit's scope, asked who is signed in at the moment of a key press (as HostPaymentClient does).
    public MergeDoublePaidClient(IServiceScopeFactory scopeFactory, TimeProvider time, IServiceProvider? circuit = null)
    {
        _scopeFactory = scopeFactory;
        _time = time;
        _circuit = circuit;
    }

    public async Task<IReadOnlyList<MergeDoublePayment>> GetPaymentsAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var settlements = await scope.ServiceProvider.GetRequiredService<IPaymentRepository>()
            .GetByOrderAsync(new OrderId(orderId), new TenantId(tenantId), cancellationToken).ConfigureAwait(false);

        var settled = settlements
            .Where(p => p.Kind is SettlementKind.Charge or SettlementKind.Cash && p.Status is PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed)
            .OrderBy(MarkMergeDuplicateRefundOwedHandler.SettledAt)
            .ToList();

        return [.. settled.Select((p, index) => new MergeDoublePayment(
            p.Id.Value, p.AmountKopecks, p.AcceptedMethod, p.Provider?.ToString(), MarkMergeDuplicateRefundOwedHandler.SettledAt(p), IsDuplicate: settled.Count > 1 && index == settled.Count - 1))];
    }

    public async Task<PaymentDto> ReturnOneAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);
        var now = _time.GetUtcNow();

        // The payee is read in a unit of work of its own: the command takes the order's lock and reads again, and would be handed an instance already held here.
        ConnectionOwner acting;
        await using (var read = _scopeFactory.CreateAsyncScope())
        {
            var order = await read.ServiceProvider.GetRequiredService<IOrderRepository>().FindAsync(new OrderId(orderId), tenant, cancellationToken).ConfigureAwait(false);
            acting = PractitionerMoney.ActingParty(tenant, order, await SignedInActor.OfAsync(_circuit).ConfigureAwait(false));
        }

        // The payment is marked first: if closing the item fails after it, a second press finds the row already owed and only closes the item.
        var payment = await sp.GetRequiredService<MarkMergeDuplicateRefundOwedHandler>()
            .HandleAsync(new MarkMergeDuplicateRefundOwedCommand(tenant, acting, new OrderId(orderId), now), cancellationToken)
            .ConfigureAwait(false);
        await CloseItemAsync(sp, orderId, now, cancellationToken).ConfigureAwait(false);
        return await PaymentDto.FromAsync(payment, sp.GetRequiredService<IPaymentRepository>(), cancellationToken).ConfigureAwait(false);
    }

    public async Task KeepAsOverpaymentAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await CloseItemAsync(scope.ServiceProvider, orderId, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }

    private static Task<int> CloseItemAsync(IServiceProvider sp, Guid orderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        sp.GetRequiredService<ResolveActionItemsHandler>().HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MergeDoublePaid, ActionItemSubjectKind.Order, orderId, now, ClosedBy: ActionItemClosedBy.Person),
            cancellationToken);
}
