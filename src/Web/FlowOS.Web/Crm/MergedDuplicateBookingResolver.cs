// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Payments;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Web.Crm;

// A booking pair the merge found for one class: Kept stays, Cancelled was cancelled as the duplicate, KeptOrderId is the order that now holds the money.
public sealed record DoublePaidPair(BookingId KeptBookingId, BookingId CancelledBookingId, Guid KeptOrderId);

public sealed record MergedDuplicateBookingResult(int Cancelled, IReadOnlyList<DoublePaidPair> DoublePaid);

// #7486 / DEC-277 item 5, layer 8b — after the bookings step of a client merge, a retired client's active booking that the survivor also holds for the same class (the step
// keeps it on the tombstone) is resolved: one of the two is cancelled as the duplicate, so the person is not booked twice and no seat is held twice. It lives in the composition
// root because it reads Booking, Scheduling and Payments, which may not reference each other.
//
// Which one stays — the one that carries more: real money (a settled charge or cash on its order) > a membership cover > nothing; a tie keeps the SURVIVOR's. Money moves only
// when both were really paid: the retired booking's settled rows are re-pointed onto the order of the booking that stays (so that order reads «зібране двічі» and the host can
// refund one — layer 8c/8d), and only THEN is the booking cancelled, because a cancel followed by a failed move would leave money on a cancelled booking with no item. A class
// that has already started keeps both rows: nothing about its seat or attendance is for the merge to decide. Re-runnable: a redelivery finds the cancelled one already cancelled.
public sealed class MergedDuplicateBookingResolver
{
    private const string VoidReason = "merge.duplicate";

    private readonly IBookingRepository _bookings;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly GetSlotsByIdsQueryHandler _slots;
    private readonly TimeProvider _clock;
    private readonly ILogger<MergedDuplicateBookingResolver> _logger;

    public MergedDuplicateBookingResolver(
        IBookingRepository bookings, IOrderRepository orders, IPaymentRepository payments,
        GetSlotsByIdsQueryHandler slots, TimeProvider clock, ILogger<MergedDuplicateBookingResolver> logger)
    {
        _bookings = bookings;
        _orders = orders;
        _payments = payments;
        _slots = slots;
        _clock = clock;
        _logger = logger;
    }

    public async Task<MergedDuplicateBookingResult> ResolveAsync(
        TenantId tenant, BookingClientId survivor, IReadOnlyList<BookingId> keptRetiredBookings, CancellationToken cancellationToken)
    {
        if (keptRetiredBookings.Count == 0)
            return new MergedDuplicateBookingResult(0, []);

        var now = _clock.GetUtcNow();
        var survivorBookings = await _bookings.FindAllByClientAsync(tenant, survivor, cancellationToken).ConfigureAwait(false);
        var retired = await _bookings.GetByIdsAsync(keptRetiredBookings, cancellationToken).ConfigureAwait(false);

        var starts = (await _slots.HandleAsync(new GetSlotsByIdsQuery(tenant, retired.Select(b => b.SlotId.Value).ToList()), cancellationToken).ConfigureAwait(false))
            .ToDictionary(s => s.Id, s => s.StartUtc);

        var cancelled = 0;
        var doublePaid = new List<DoublePaidPair>();
        foreach (var duplicate in retired)
        {
            var stays = survivorBookings.FirstOrDefault(b => b.SlotId == duplicate.SlotId && b.Status != BookingStatus.Cancelled);
            if (duplicate.Status == BookingStatus.Cancelled || stays is null)
                continue;

            if (!starts.TryGetValue(duplicate.SlotId.Value, out var start) || start <= now)
            {
                _logger.LogInformation(
                    "Booking {BookingId} and {SurvivorBookingId} are both active for a class that has started or cannot be read: the merge leaves both (#7486).",
                    duplicate.Id.Value, stays.Id.Value);
                continue;
            }

            var duplicateRank = await RankAsync(tenant, duplicate, cancellationToken).ConfigureAwait(false);
            var staysRank = await RankAsync(tenant, stays, cancellationToken).ConfigureAwait(false);

            if (duplicateRank.Level > staysRank.Level)
            {
                // The retired client's booking carries more: the survivor's is the duplicate. The bookings step run again moves the retired one onto the survivor.
                stays.CancelBecauseMergeDuplicate(now);
                cancelled++;
                continue;
            }

            if (duplicateRank.Level == BookingRank.RealMoney && staysRank.Level == BookingRank.RealMoney)
            {
                await MoveMoneyAsync(tenant, duplicateRank.Order!, staysRank.Order!, now, cancellationToken).ConfigureAwait(false);
                doublePaid.Add(new DoublePaidPair(stays.Id, duplicate.Id, staysRank.Order!.Id.Value));
            }

            duplicate.CancelBecauseMergeDuplicate(now);
            cancelled++;
        }

        if (cancelled > 0)
            await _bookings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MergedDuplicateBookingResult(cancelled, doublePaid);
    }

    private async Task<BookingRank> RankAsync(TenantId tenant, BookingAggregate booking, CancellationToken cancellationToken)
    {
        var subjectRef = BookingPaymentOrderId.For(booking.Id.Value);
        var order = await _orders.FindBySubjectRefAsync(tenant, subjectRef, cancellationToken).ConfigureAwait(false);

        // An order moved on to a successor booking (a reschedule) is the successor's money, not this booking's.
        if (order is not null && order.CurrentSubjectRef == subjectRef)
        {
            var rows = await _payments.GetByOrderAsync(order.Id, tenant, cancellationToken).ConfigureAwait(false);
            if (rows.Any(IsRealMoney))
                return new BookingRank(BookingRank.RealMoney, order);
        }

        return booking.MembershipId is not null ? new BookingRank(BookingRank.Covered, null) : new BookingRank(BookingRank.Unpaid, null);
    }

    private async Task MoveMoneyAsync(TenantId tenant, Order from, Order to, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rows = await _payments.GetByOrderAsync(from.Id, tenant, cancellationToken).ConfigureAwait(false);
        foreach (var row in rows.Where(IsRealMoney))
            row.MoveToOrderOnMerge(to.Id, now);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var remaining = await _payments.GetByOrderAsync(from.Id, tenant, cancellationToken).ConfigureAwait(false);
        from.Void(remaining.Select(SettlementLine.From), VoidReason, now);
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool IsRealMoney(Payment p) =>
        p.Kind is SettlementKind.Charge or SettlementKind.Cash && p.Status is PaymentStatus.Completed or PaymentStatus.Accepted;

    private readonly record struct BookingRank(int Level, Order? Order)
    {
        public const int Unpaid = 0;
        public const int Covered = 1;
        public const int RealMoney = 2;
    }
}
