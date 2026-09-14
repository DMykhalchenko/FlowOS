// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

// #5622 — the CARD-facing "did you pay for this" mark, distinct from BookingPaymentState
// (EventDetailClient), which also loads the slot's own price/flow for the DETAIL sheet's pay step.
// A feed row already knows everything it needs except the money state, so this stays a single-purpose
// read: one PaymentStatusView per booking, looped in ONE DI scope (mirrors
// CollaborationClient.GetPendingRequestsByTenantAsync's per-row loop) rather than the heavier
// per-call GetAsync(slotId) round trip GetBookingPaymentStateAsync would cost per row.
public interface IBookingPaymentMarkClient
{
    Task<IReadOnlyDictionary<Guid, BookingPaymentMark>> GetManyAsync(
        IReadOnlyList<(TenantId TenantId, Guid BookingId, bool IsFromMembership)> bookings,
        CancellationToken cancellationToken);
}

public sealed class BookingPaymentMarkClient : IBookingPaymentMarkClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingPaymentMarkClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyDictionary<Guid, BookingPaymentMark>> GetManyAsync(
        IReadOnlyList<(TenantId TenantId, Guid BookingId, bool IsFromMembership)> bookings,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, BookingPaymentMark>();
        if (bookings.Count == 0) return result;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>();

        foreach (var (tenantId, bookingId, isFromMembership) in bookings)
        {
            // A membership-drawn seat needs no Payments read at all — MembershipId is the whole answer,
            // and asking Payments too would risk a second, disagreeing opinion about the same booking.
            if (isFromMembership)
            {
                result[bookingId] = BookingPaymentMark.Membership;
                continue;
            }

            var status = await handler
                .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenantId, BookingPaymentOrderId.For(bookingId)), cancellationToken)
                .ConfigureAwait(false);

            result[bookingId] = Resolve(status);
        }

        return result;
    }

    // #5622 owner ruling — четыре состояния: Оплачено / Очікує оплату / Абонемент (handled above,
    // before this is reached) / Повернено; a free class (no order, nothing ever owed) gets no mark.
    // internal, not private — FlowOS.Tests.Component exercises the mapping directly (InternalsVisibleTo).
    internal static BookingPaymentMark Resolve(PaymentStatusView status)
    {
        // #3656 — OrderOnBookingConfirmedHandler provisions a ZERO-debt order even for a free class, so
        // Status is null only while that outbox event has not drained yet (#3656's own comment) or for a
        // booking confirmed before it shipped — both read as "nothing to say yet", same as a genuine free
        // class, rather than as a debt this card can name.
        if (status.Status is null)
            return status.OutstandingKopecks is > 0 ? BookingPaymentMark.AwaitingPayment : BookingPaymentMark.None;

        return status.Status switch
        {
            Modules.Payments.Domain.Aggregates.PaymentStatus.Refunded => BookingPaymentMark.Refunded,
            // DEC-069 — the charge itself stays RefundOwed until a human settles it (#3419); the payer's
            // own card reads it as "getting money back", not as a debt they owe, so it maps with Refunded.
            Modules.Payments.Domain.Aggregates.PaymentStatus.RefundOwed => BookingPaymentMark.Refunded,
            Modules.Payments.Domain.Aggregates.PaymentStatus.Completed => BookingPaymentMark.Paid,
            Modules.Payments.Domain.Aggregates.PaymentStatus.Accepted => BookingPaymentMark.Paid,
            _ => status.HasOutstandingDebt ? BookingPaymentMark.AwaitingPayment : BookingPaymentMark.None,
        };
    }
}
