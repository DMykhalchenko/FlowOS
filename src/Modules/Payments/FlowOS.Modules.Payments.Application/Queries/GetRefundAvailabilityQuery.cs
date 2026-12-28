// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #7600 (DEC-329 S2) — «Повернути» is offered only where a refund of this payment can be made: the answer is read before the sheet is opened, by the same rules the refund itself applies
// (RefundByChosenWayHandler). A payment the host took by hand, or one the studio returns in cash, never needs a rail; any other goes back on the rail that took the money, and a rail
// with no refund provider cannot. Null = it can; otherwise the error code the refund would have refused with, so the sheet can say the reason in the same words.
public sealed record GetRefundAvailabilityQuery(TenantId TenantId, PaymentId PaymentId);

public sealed class GetRefundAvailabilityHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ITenantPaymentPolicyRepository _policies;
    private readonly IRefundProviderRegistry _providers;

    public GetRefundAvailabilityHandler(
        IPaymentRepository payments, IOrderRepository orders, ITenantPaymentPolicyRepository policies, IRefundProviderRegistry providers)
    {
        _payments = payments;
        _orders = orders;
        _policies = policies;
        _providers = providers;
    }

    public async Task<string?> HandleAsync(GetRefundAvailabilityQuery query, CancellationToken cancellationToken)
    {
        var original = await _payments.FindAsync(query.PaymentId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (original is null || original.Status is not PaymentStatus.RefundOwed)
            return null;

        var takenByHand = original.AcceptedAt is not null && original.Kind is SettlementKind.Charge or SettlementKind.Cash;
        if (takenByHand)
            return null;

        var order = await _orders.FindAsync(original.OrderId, query.TenantId, cancellationToken).ConfigureAwait(false);
        var policy = order is { Payee.Kind: ConnectionOwnerKind.Studio }
            ? await _policies.FindByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false)
            : null;

        var settlements = await _payments.GetByOrderAsync(original.OrderId, query.TenantId, cancellationToken).ConfigureAwait(false);
        var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements);
        var wholePayment = alreadyRefunded == 0 && original.RefundDueKopecks - alreadyRefunded == original.ReceivedKopecks;
        var way = RefundWay.Resolve(policy?.RefundDestination ?? RefundDestination.SameWay, policy?.CashAccepted ?? true, wholePayment);
        if (way.Way is RefundDestination.Cash)
            return null;

        // The Tap-to-Phone rail refunds through its own terminal call, not through a registered provider (StartMonobankTerminalRefundCommand).
        return original.Provider is PaymentProvider.MonobankTerminal || _providers.For(original.Provider) is not null
            ? null
            : DomainErrorCodes.Payment.RefundProviderUnsupported;
    }
}
