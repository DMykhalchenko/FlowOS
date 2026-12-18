// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using ClassBooking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Geo;
using FlowOS.Web.Profile;

namespace FlowOS.Web.Wallet;

// Builds the pass content of one booking (#10876). Scoped: resolve it in the scope that loaded the booking.
// It reads the class itself, not the public page's query, which hides by-invitation and started classes that still have a pass.
public sealed class WalletPassContentBuilder(
    IScheduleSlotRepository slots,
    ITenantRepository tenants,
    IHallRepository halls,
    IStudioInstructorRepository instructors,
    IPractitionerProfileRepository profiles,
    IPersonAvatarClient avatars)
{
    // Null: this booking has no pass. A confidential class has none (owner, 2026-12-18).
    public async Task<WalletPassContent?> BuildAsync(ClassBooking booking, CancellationToken cancellationToken)
    {
        var slot = await slots.FindByIdAsync(new ScheduleSlotId(booking.SlotId.Value), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.IsConfidential || slot.TimeRange is not { } time)
            return null;

        var tenant = slot.TenantId is { } tenantId ? await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false) : null;
        var leader = slot is { InstructorId: { } instructorId, TenantId: { } rosterTenant }
            ? (await instructors.FindAsync(instructorId, rosterTenant, cancellationToken).ConfigureAwait(false))?.DisplayName
            : null;

        // D26-K11: the organiser of the class, not the owner of the walls. A teacher's class in a rented hall carries the hall's tenant.
        string? organiser;
        string? image;
        if (slot.Owner.Kind == SlotOwnerKind.Practitioner)
        {
            var teacher = new PlatformActorId(slot.Owner.Id);
            var profile = await profiles.FindByActorAsync(teacher, cancellationToken).ConfigureAwait(false);
            organiser = profile?.DisplayName ?? leader;
            image = await avatars.GetAsync(teacher, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            organiser = tenant?.Name;
            image = tenant?.LogoRef;
        }

        if (string.IsNullOrWhiteSpace(organiser))
            return null;

        var hall = slot is { HallId: { } hallId, TenantId: { } hallTenant }
            ? await halls.FindAsync(hallId, hallTenant, cancellationToken).ConfigureAwait(false)
            : null;
        var placeLine = slot.Format == ClassFormat.Online
            ? null
            : hall is null ? Clean(slot.Location) : HallLine(hall.Name, tenant, rented: slot.Owner.Kind == SlotOwnerKind.Practitioner);

        return new WalletPassContent(
            organiser,
            image,
            slot.Title,
            time.StartUtc,
            time.EndUtc,
            IsOnline: slot.Format is ClassFormat.Online or ClassFormat.Hybrid,
            placeLine,
            // ADR-0030 §6: no venue, no geo.
            Coordinates: placeLine is null ? null : hall is null ? slot.GeoLocation : tenant?.Coordinates,
            LeaderName: leader == organiser ? null : leader,
            WhatToBring: Clean(slot.WhatToBring),
            IsCancelled: booking.Status == BookingStatus.Cancelled || slot.Status == ScheduleSlotStatus.Cancelled);
    }

    // «hall · address»; a rented hall also names the studio that lends it, since the organiser above is the teacher.
    private static string HallLine(string hallName, FlowOS.Modules.Platform.Domain.Tenants.Tenant? tenant, bool rented)
    {
        var parts = new[] { hallName, rented ? tenant?.Name : null, SpaceAddress.Line(tenant?.StreetAddress, tenant?.AddressLocality, tenant?.AddressNote) };
        return string.Join(SpaceAddress.NoteSeparator, parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
