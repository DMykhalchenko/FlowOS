// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

/// <summary>
/// #7680 layer 2 (DEC-355 item 6, board EventRentOwner) — what the owner of a hall is told about a practitioner's rented class besides the count:
/// who rents it, what the rent is and whether it is paid, and how far the shelter is. <see cref="RentPaid"/> is true only when the rent charge is
/// posted as settled (the landlord's own attestation, DEC-096); a rental that is confirmed and not settled reads «до оплати». <see cref="RentKopecks"/>
/// is null for a rental with nothing owed (a free window, a forgiven or cancelled charge), and then the screen draws no rent line.
/// </summary>
public sealed record RentedClassFacts(
    string? RenterName, Guid RenterActorId, long? RentKopecks, bool RentPaid, int? ShelterMinutes, bool HasShelter, int DurationMinutes, ShelterAlarmOutcome? AlarmRule = null, Guid? RequestId = null);

internal static class RentedClassFactsReader
{
    // #8360: the link is derived, never stored, so a rental that is cancelled or whose window moves off the class stops covering it on the next read. True when a confirmed rental
    // of this studio's hall, by the class's own leader, holds the class — the class is then the renter's, and whoever owns only the space is told a count (D50-E6).
    internal static async Task<bool> IsRentedOutAsync(IServiceProvider sp, ScheduleSlot slot, CancellationToken cancellationToken) =>
        slot.TenantId is { } landlord && await FindConfirmedRentalAsync(sp, slot, landlord, cancellationToken).ConfigureAwait(false) is not null;

    private static async Task<HallRentalRequest?> FindConfirmedRentalAsync(IServiceProvider sp, ScheduleSlot slot, TenantId landlord, CancellationToken cancellationToken)
    {
        if (slot.HallId is not { } hallId || slot.Owner.Kind != SlotOwnerKind.Practitioner)
            return null;

        var renter = new PlatformActorId(slot.Owner.Id);
        var range = slot.ScheduledRange;
        return (await sp.GetRequiredService<IHallRentalRequestRepository>()
                .ListForLandlordAsync(landlord, cancellationToken).ConfigureAwait(false))
            .Where(r => r.Status == HallRentalStatus.Confirmed && r.HallId == hallId.Value && r.RequesterActorId == renter
                && r.WindowStartUtc <= range.StartUtc && r.WindowEndUtc >= range.EndUtc)
            .OrderBy(r => r.WindowStartUtc)
            .FirstOrDefault();
    }

    // A class carries no link to its rental request (a slot stores no creation instant and no lease either), so the rental is found the way the lease's class list
    // finds a class: by the fields both sides have — this studio's hall, the renter, and a confirmed window that holds the class.
    internal static async Task<RentedClassFacts?> ReadAsync(IServiceProvider sp, ScheduleSlot slot, TenantId landlord, CancellationToken cancellationToken)
    {
        if (slot.HallId is null || slot.Owner.Kind != SlotOwnerKind.Practitioner)
            return null;

        var renter = new PlatformActorId(slot.Owner.Id);
        var range = slot.ScheduledRange;
        var request = await FindConfirmedRentalAsync(sp, slot, landlord, cancellationToken).ConfigureAwait(false);

        long? rent = null;
        var paid = false;
        if (request is { PriceKopecks: > 0 })
        {
            var charge = await sp.GetRequiredService<IRentChargeRepository>()
                .FindByOccurrenceAsync(landlord, RentCharge.RentalOccurrenceRef(request.Id.Value), cancellationToken).ConfigureAwait(false);
            switch (charge?.Status)
            {
                case RentChargeStatus.Settled:
                    (rent, paid) = (request.PriceKopecks, true);
                    break;
                case null or RentChargeStatus.Due:
                    rent = request.PriceKopecks;
                    break;
            }
        }

        var name = (await sp.GetRequiredService<IPractitionerProfileRepository>()
            .FindByActorAsync(renter, cancellationToken).ConfigureAwait(false))?.DisplayName;

        var shelter = (await sp.GetRequiredService<IPlaceCharacteristicsRepository>()
                .FindAsync(landlord, cancellationToken).ConfigureAwait(false))
            ?.Amenities.FirstOrDefault(a => a.Key == PlaceAmenity.ShelterKey);

        return new RentedClassFacts(
            string.IsNullOrWhiteSpace(name) ? null : name, renter.Value, rent, paid, shelter?.ShelterMinutes, shelter is not null,
            (int)Math.Round((range.EndUtc - range.StartUtc).TotalMinutes), shelter?.ShelterOutcome, request?.Id.Value);
    }
}
