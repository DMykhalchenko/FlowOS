// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Notifications;

// #13694 / DEC-451 — a child on a family membership has no account, so a notice about their booking goes to the membership's owner, in the owner's
// channels, with the child named beside the class. Everyone else is told as before.
internal sealed class FamilyAddressee(IMembershipRepository memberships, IClientRepository clients, IBookingRepository bookings)
{
    public async Task<(Client? Client, string? ChildName)> ForAsync(TenantId tenant, Client? booked, Guid? membershipId, CancellationToken cancellationToken)
    {
        if (booked is not { IsErased: false, LinkedActorId: null })
            return (booked, null);

        var child = new MembershipClientId(booked.Id.Value);
        if (await OwnerAsync(tenant, child, booked, membershipId, cancellationToken).ConfigureAwait(false) is not { } ownerId)
            return (booked, null);

        var owner = await clients.FindAsync(new CrmClientId(ownerId.Value), tenant, cancellationToken).ConfigureAwait(false);
        return owner is { IsErased: false } ? (owner, booked.FirstName) : (booked, null);
    }

    // For an event that names the booking and not the membership it was taken from.
    public async Task<(Client? Client, string? ChildName)> ForBookingAsync(TenantId tenant, Client? booked, Guid bookingId, CancellationToken cancellationToken)
    {
        if (booked is not { IsErased: false, LinkedActorId: null })
            return (booked, null);

        var booking = await bookings.FindAsync(new BookingId(bookingId), tenant, cancellationToken).ConfigureAwait(false);
        return await ForAsync(tenant, booked, booking?.MembershipId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<MembershipClientId?> OwnerAsync(
        TenantId tenant, MembershipClientId child, Client booked, Guid? membershipId, CancellationToken cancellationToken)
    {
        if (membershipId is { } id
            && await memberships.FindAsync(new MembershipId(id), tenant, cancellationToken).ConfigureAwait(false) is { } drawnFrom
            && drawnFrom.ClientId != child)
        {
            var member = drawnFrom.Members.FirstOrDefault(m => m.ClientId == child);
            // Removed from the membership, the booking stays (owner 28.12): a card with no way to reach it is the child's card.
            if (member?.IsChild ?? string.IsNullOrWhiteSpace(booked.Email))
                return drawnFrom.ClientId;
        }

        var shared = await memberships.GetSharedWithClientAsync(tenant, child, cancellationToken).ConfigureAwait(false);
        return shared.FirstOrDefault(m => m.Members.Any(x => x.ClientId == child && x.IsChild))?.ClientId;
    }
}
