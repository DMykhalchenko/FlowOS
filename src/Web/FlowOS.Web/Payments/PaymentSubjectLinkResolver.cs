// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Feed;
using Microsoft.Extensions.DependencyInjection;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Web.Payments;

// #6322 — maps an order's CURRENT subject ref (ADR-0017) to the surface of the thing it was for. Web is the
// only place this can live: Payments does not know what a subject ref means, and Booking/Shop/Memberships
// do not know about Payments. The three conventions below are the only ones anyone mints; any other ref
// — or one whose subject no longer resolves — answers null, and the «За що» row is omitted.
public static class PaymentSubjectLinkResolver
{
    public static async Task<PaymentSubjectLink?> ResolveAsync(
        IServiceProvider services, TenantId tenantId, string subjectRef, CancellationToken cancellationToken)
    {
        if (BookingPaymentOrderId.TryParseBookingId(subjectRef, out var bookingId))
        {
            var booking = await services.GetRequiredService<IBookingRepository>()
                .FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
            return booking is null ? null : new PaymentSubjectLink(PaymentSubjectKind.Class, $"/me/event/{booking.SlotId.Value}");
        }

        // A shop order needs no lookup: the subject ref already carries the id the «Замовлення» row is keyed by.
        if (ShopOrderPaymentOrderId.TryParseOrderId(subjectRef, out var shopOrderId))
            return new PaymentSubjectLink(PaymentSubjectKind.ShopOrder, FeedItemHref(FeedGroupPolicy.OrdersId, shopOrderId));

        // Keyed on the PURCHASE (MembershipPurchaseOrderId), and a membership exists only once the purchase
        // completed — until then there is nothing in «Абонементи» to open.
        if (MembershipPurchaseOrderId.TryParsePurchaseId(subjectRef, out var purchaseId))
        {
            var purchase = await services.GetRequiredService<IMembershipPurchaseRepository>()
                .FindAsync(new MembershipPurchaseId(purchaseId), tenantId, cancellationToken).ConfigureAwait(false);
            return purchase?.MembershipId is { } membershipId
                ? new PaymentSubjectLink(PaymentSubjectKind.Membership, FeedItemHref(FeedGroupPolicy.MembershipsId, membershipId.Value))
                : null;
        }

        return null;
    }

    private static string FeedItemHref(string groupId, Guid itemId) => $"/me/feed?group={groupId}&item={itemId}";
}
