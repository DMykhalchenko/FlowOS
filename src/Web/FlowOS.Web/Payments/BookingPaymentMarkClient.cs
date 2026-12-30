// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

// #5622 — the CARD-facing "did you pay for this" mark, distinct from BookingPaymentState
// (EventDetailClient), which also loads the slot's own price/flow for the DETAIL sheet's pay step.
// A feed row already knows everything it needs except the money state, so this stays a single-purpose
// read: one PaymentStatusView per booking, looped in ONE DI scope (mirrors
// CollaborationClient.GetPendingRequestsByTenantAsync's per-row loop) rather than the heavier
// per-call GetAsync(slotId) round trip GetBookingPaymentStateAsync would cost per row.
// #8150 — what a booking still owes, read from the same PaymentStatusView as its mark: the sum, and the order's «Оплатіть до» moment when it has one (null = no deadline).
public readonly record struct BookingPaymentDue(long OutstandingKopecks, DateTimeOffset? PayByUtc);

// The marks and, for the bookings that await payment, what they owe — one Payments read per booking serves both.
// #12800 — OnSiteOnly: the awaiting bookings whose payee has no online rail that can charge (the flow resolves to StudioOnly), so the money is handed over at the place and nothing can be paid on screen.
public sealed record BookingPaymentRead(IReadOnlyDictionary<Guid, BookingPaymentMark> Marks, IReadOnlyDictionary<Guid, BookingPaymentDue> Dues, IReadOnlySet<Guid>? OnSiteOnly = null)
{
    // One booking's part of the read, as the class row and the first-party API (#13817) take it.
    public BookingPaymentFacts FactsFor(Guid bookingId) => new(
        Marks.GetValueOrDefault(bookingId, BookingPaymentMark.None),
        Dues.TryGetValue(bookingId, out var due) ? due.OutstandingKopecks : null,
        Dues.TryGetValue(bookingId, out var dueBy) ? dueBy.PayByUtc : null,
        OnSiteOnly?.Contains(bookingId) ?? false);
}

public interface IBookingPaymentMarkClient
{
    Task<IReadOnlyDictionary<Guid, BookingPaymentMark>> GetManyAsync(
        IReadOnlyList<(TenantId TenantId, Guid BookingId, bool IsFromMembership)> bookings,
        CancellationToken cancellationToken);

    Task<BookingPaymentRead> ReadManyAsync(
        IReadOnlyList<(TenantId TenantId, Guid BookingId, bool IsFromMembership)> bookings,
        CancellationToken cancellationToken);
}

public sealed class BookingPaymentMarkClient : IBookingPaymentMarkClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public BookingPaymentMarkClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyDictionary<Guid, BookingPaymentMark>> GetManyAsync(
        IReadOnlyList<(TenantId TenantId, Guid BookingId, bool IsFromMembership)> bookings,
        CancellationToken cancellationToken) =>
        (await ReadManyAsync(bookings, cancellationToken).ConfigureAwait(false)).Marks;

    public async Task<BookingPaymentRead> ReadManyAsync(
        IReadOnlyList<(TenantId TenantId, Guid BookingId, bool IsFromMembership)> bookings,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, BookingPaymentMark>();
        var dues = new Dictionary<Guid, BookingPaymentDue>();
        var onSiteOnly = new HashSet<Guid>();
        if (bookings.Count == 0) return new BookingPaymentRead(result, dues, onSiteOnly);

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
            if (result[bookingId] == BookingPaymentMark.AwaitingPayment && status.OutstandingKopecks is > 0 and var owed)
            {
                dues[bookingId] = new BookingPaymentDue(owed, status.PayByUtc);
                if (await IsOnSiteOnlyAsync(scope.ServiceProvider, tenantId, bookingId, cancellationToken).ConfigureAwait(false))
                    onSiteOnly.Add(bookingId);
            }
        }

        return new BookingPaymentRead(result, dues, onSiteOnly);
    }

    // #12800 — the detail sheet's own answer to «can this booking be paid online», so the feed and the sheet cannot disagree: StudioOnly = no rail that can charge (or the owner chose no online payment).
    private static async Task<bool> IsOnSiteOnlyAsync(IServiceProvider sp, TenantId tenantId, Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await sp.GetRequiredService<IBookingRepository>()
            .FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
        if (booking is null)
            return false;

        var state = await sp.GetRequiredService<IEventDetailClient>()
            .GetBookingPaymentStateAsync(booking.SlotId.Value, bookingId, cancellationToken).ConfigureAwait(false);
        return state is { Flow: BookingPayFlow.StudioOnly };
    }

    // #11736 (D52-X48: a seat can be paid in parts) — what a roster says of one seat. `Resolve` reads a settled row as Paid whatever is still outstanding, which is right for the payer's own card and wrong for
    // the owner's list: a seat with money still owed is awaiting payment, and says what came in and what is left. Paid in full (or over-settled) keeps Paid.
    internal static (BookingPaymentMark Mark, long PaidKopecks, long OwedKopecks) ResolveSeat(PaymentStatusView status)
    {
        var mark = Resolve(status);
        // A settled row is the LAST part taken, so what came in is the order's due less what is outstanding (two parts, 100 and 200, are 300 whichever came last).
        var received = status is { OrderAmountDueKopecks: { } due, OutstandingKopecks: { } open } ? Math.Max(status.AmountKopecks, due - open) : status.AmountKopecks;
        if (mark != BookingPaymentMark.Paid)
            return (mark, status.AmountKopecks, 0);

        return status.OutstandingKopecks is > 0 and var owed
            ? (BookingPaymentMark.AwaitingPayment, received, owed)
            : (BookingPaymentMark.Paid, received, 0);
    }

    // #12188 layer 4 (review of #12205) — what a seat with nothing settled still owes, as «Прийняти оплату» will take it: the order's outstanding sum, never the slot's list price (a first-visit price,
    // a promo or any per-booking price makes the two differ). 0 for a seat that is not awaiting payment; a part-paid seat says its rest through ResolveSeat's OwedKopecks.
    internal static long SeatDue(PaymentStatusView status)
        => Resolve(status) == BookingPaymentMark.AwaitingPayment ? Math.Max(0, status.OutstandingKopecks ?? status.OrderAmountDueKopecks ?? 0) : 0;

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
