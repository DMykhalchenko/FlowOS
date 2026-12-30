// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #8074 (DEC-455) — what to charge for a class booked a moment ago. The order takes the client's coupon when the booking's outbox event is handled,
// so a checkout opened before that would charge the list price: with a coupon in hand the order is waited for, never guessed.
public sealed class BookingCouponCharge
{
    private const int OrderPolls = 20;
    private static readonly TimeSpan OrderPollInterval = TimeSpan.FromMilliseconds(250);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BookingCouponCharge> _logger;

    public BookingCouponCharge(IServiceScopeFactory scopeFactory, ILogger<BookingCouponCharge> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Null: the client holds a coupon and the order is not there yet, so nobody can say the amount. Zero: the coupon covers the whole class.
    public async Task<long?> ResolveAsync(TenantId tenantId, Guid bookingId, SlotOwner owner, long listPriceKopecks, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // The coupon is read BEFORE the order: a coupon already spent means its order is committed, and the read after finds it.
        var booking = await sp.GetRequiredService<IBookingRepository>().FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
        var holdsCoupon = booking is not null && await HoldsUsableAsync(sp, tenantId, booking, owner, cancellationToken).ConfigureAwait(false);

        if (await OwedAsync(sp, tenantId, bookingId, cancellationToken).ConfigureAwait(false) is { } owed)
            return owed;
        if (!holdsCoupon)
            return listPriceKopecks;

        await FlowOS.Web.Booking.PublicBookingGuestRegisterEndpoints.DrainOutboxAsync(sp, _logger, cancellationToken).ConfigureAwait(false);
        // The background worker may hold the message already, and then the drain above skipped it: the order is a moment away.
        var clock = sp.GetRequiredService<TimeProvider>();
        for (var attempt = 0; attempt < OrderPolls; attempt++)
        {
            if (await OwedAsync(sp, tenantId, bookingId, cancellationToken).ConfigureAwait(false) is { } due)
                return due;
            await Task.Delay(OrderPollInterval, clock, cancellationToken).ConfigureAwait(false);
        }

        return await OwedAsync(sp, tenantId, bookingId, cancellationToken).ConfigureAwait(false);
    }

    // #13818 — the price shown BEFORE the booking: the coupon the order of this class will take, in a scope of its own (a circuit's page asks it while drawing).
    // A trial and a membership visit take none; the caller knows which of them the student is offered.
    public async Task<FlowOS.Web.Booking.CouponOffer?> FindOfferAsync(
        TenantId tenantId, PlatformActorId actor, SlotOwner owner, long? listPriceKopecks, CancellationToken cancellationToken)
    {
        if (listPriceKopecks is not { } list || list <= 0 || !IsSoldByStudio(owner))
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (await sp.GetRequiredService<IClientRepository>().FindByLinkedActorAsync(tenantId, actor, cancellationToken).ConfigureAwait(false) is not { } client)
            return null;

        var coupon = await FindUsableAsync(sp, tenantId, client.Id.Value, cancellationToken).ConfigureAwait(false);
        return coupon is null ? null : new(coupon.Percent, coupon.PriceFor(list));
    }

    // For a caller that read the status before the coupon: an order committed between the two reads has already spent the coupon, so «no order and no
    // coupon» is believed only after the order was looked for once more. IsDiscounted means the list price is known to be wrong and no order names the right one yet.
    internal static async Task<(PaymentStatusView Status, bool IsDiscounted)> WithPriceKnownAsync(
        IServiceProvider sp, TenantId tenantId, PaymentStatusView status, FlowOS.Modules.Booking.Domain.Entities.Booking? booking, SlotOwner owner, CancellationToken cancellationToken)
    {
        if (booking is null || status.OutstandingKopecks is not null)
            return (status, false);
        if (booking.IsDiscountedTrial || await HoldsUsableAsync(sp, tenantId, booking, owner, cancellationToken).ConfigureAwait(false))
            return (status, true);

        return (await StatusAsync(sp, tenantId, booking.Id.Value, cancellationToken).ConfigureAwait(false), false);
    }

    // Only a class the studio sells takes a coupon, the same line OrderOnBookingConfirmedHandler draws.
    private static bool IsSoldByStudio(SlotOwner owner) => owner.ToPayee().Kind == ConnectionOwnerKind.Studio;

    private static Task<DiscountCoupon?> FindUsableAsync(IServiceProvider sp, TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => sp.GetRequiredService<IDiscountCouponRepository>()
            .FindUsableAsync(tenantId, clientId, sp.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken);

    internal static async Task<bool> HoldsUsableAsync(
        IServiceProvider sp, TenantId tenantId, FlowOS.Modules.Booking.Domain.Entities.Booking booking, SlotOwner owner, CancellationToken cancellationToken)
        => booking.SubjectKind == BookingSubjectKind.Client
            && IsSoldByStudio(owner)
            && await FindUsableAsync(sp, tenantId, booking.ClientId.Value, cancellationToken).ConfigureAwait(false) is not null;

    private static async Task<long?> OwedAsync(IServiceProvider sp, TenantId tenantId, Guid bookingId, CancellationToken cancellationToken)
        => (await StatusAsync(sp, tenantId, bookingId, cancellationToken).ConfigureAwait(false)).OutstandingKopecks;

    private static Task<PaymentStatusView> StatusAsync(IServiceProvider sp, TenantId tenantId, Guid bookingId, CancellationToken cancellationToken)
        => sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenantId, BookingPaymentOrderId.For(bookingId)), cancellationToken);
}
