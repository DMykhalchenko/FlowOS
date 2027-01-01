// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;

namespace FlowOS.Web.Integrations;

// #13976 — the modules that know are Booking, Memberships and Payments, and Integrations references none of them.
internal sealed class AdsConversionFacts(
    IBookingRepository bookings,
    IMembershipPurchaseRepository purchases,
    IOrderRepository orders,
    IPaymentRepository payments,
    ITeacherMembershipRepository teacherMemberships,
    ITenantRepository tenants,
    IPractitionerProfileRepository profiles,
    IConfiguration configuration) : IAdsConversionFacts
{
    private static readonly AdsConversionFact Waiting = new AdsConversionFact.Waiting();
    private static readonly AdsConversionFact WillNotHappen = new AdsConversionFact.WillNotHappen();

    public async Task<AdsConversionFact> ReadAsync(AdsRecipient recipient, AdsConversionKind kind, Guid subjectId, CancellationToken cancellationToken) => (kind, recipient) switch
    {
        (AdsConversionKind.Booking, _) => await BookingAsync(recipient, subjectId, cancellationToken).ConfigureAwait(false),
        (AdsConversionKind.MembershipPurchase, AdsRecipient.Space space) => await PurchaseAsync(space, subjectId, cancellationToken).ConfigureAwait(false),
        (AdsConversionKind.TeacherGiftOrder, AdsRecipient.Teacher teacher) => await GiftAsync(teacher, subjectId, cancellationToken).ConfigureAwait(false),
        _ => WillNotHappen,
    };

    private async Task<AdsConversionFact> BookingAsync(AdsRecipient recipient, Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = (await bookings.GetByIdsAsync([new BookingId(bookingId)], cancellationToken).ConfigureAwait(false)).SingleOrDefault();
        return booking switch
        {
            { Status: BookingStatus.Confirmed, ConfirmedAtUtc: { } at } => await HappenedAsync(recipient, at, null, cancellationToken).ConfigureAwait(false),
            { Status: BookingStatus.Requested } => Waiting,
            _ => WillNotHappen,
        };
    }

    private async Task<AdsConversionFact> PurchaseAsync(AdsRecipient.Space space, Guid purchaseId, CancellationToken cancellationToken)
    {
        var purchase = await purchases.FindAsync(new MembershipPurchaseId(purchaseId), space.TenantId, cancellationToken).ConfigureAwait(false);
        if (purchase is { Status: MembershipPurchaseStatus.Requested })
            return Waiting;
        if (purchase is not { Status: MembershipPurchaseStatus.Completed, CompletedAt: { } at })
            return WillNotHappen;

        // A completed purchase is not yet a paid one: a waived one is completed too. The sum is what was paid, a discount included.
        var order = await orders.FindBySubjectRefAsync(space.TenantId, MembershipPurchaseOrderId.For(purchaseId), cancellationToken).ConfigureAwait(false);
        if (order is null)
            return WillNotHappen;

        var paid = (await payments.GetByOrderAsync(order.Id, space.TenantId, cancellationToken).ConfigureAwait(false))
            .Where(p => p is { Kind: SettlementKind.Charge or SettlementKind.Cash, Status: PaymentStatus.Completed or PaymentStatus.Accepted })
            .Sum(p => p.AmountKopecks);
        return paid > 0 ? await HappenedAsync(space, at, paid, cancellationToken).ConfigureAwait(false) : WillNotHappen;
    }

    private async Task<AdsConversionFact> GiftAsync(AdsRecipient.Teacher teacher, Guid orderId, CancellationToken cancellationToken)
    {
        var order = await teacherMemberships.FindGiftOrderOfTeacherAsync(new TeacherGiftOrderId(orderId), teacher.ActorId, cancellationToken).ConfigureAwait(false);
        return order switch
        {
            { Status: TeacherGiftOrderStatus.AwaitingPayment } => Waiting,
            { Status: TeacherGiftOrderStatus.Confirmed, ClosedAt: { } at } => await HappenedAsync(teacher, at, order.PriceKopecks, cancellationToken).ConfigureAwait(false),
            _ => WillNotHappen,
        };
    }

    // The owner's page and not the page of the booking: that address carries the class's id, and by it anyone reads the class's title (rule 5).
    private async Task<AdsConversionFact> HappenedAsync(AdsRecipient recipient, DateTimeOffset at, long? paidKopecks, CancellationToken cancellationToken)
    {
        // A host that does not know its public address has none to name; prod and staging both set it.
        if (PublicOrigin.Configured(configuration) is not { } origin)
            return Waiting;

        var path = recipient switch
        {
            AdsRecipient.Space space => await tenants.FindAsync(space.TenantId, cancellationToken).ConfigureAwait(false) is { } tenant ? $"/s/{tenant.Slug}" : null,
            AdsRecipient.Teacher teacher => await profiles.FindByActorAsync(teacher.ActorId, cancellationToken).ConfigureAwait(false) is { } profile ? $"/p/{profile.Slug.Value}" : null,
            _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
        };
        return path is null ? WillNotHappen : new AdsConversionFact.Happened(at, origin + path, paidKopecks);
    }
}
