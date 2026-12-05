// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Relationships;

/// <summary>
/// The match of «Шукаю» requests with published classes (D52-X63q, #12147 layer 15). A sweep, not a reaction to one publication: a person gets
/// one notice in 7 days with up to three classes. Scoped: it composes Relationships, Scheduling, Booking and Platform, so it lives in the host.
/// </summary>
internal sealed class SeekMatchSweep(IServiceProvider services, ISeekMatchNoticeRepository notices, ISlotOfferReader offers, IBookingRepository bookings, IClientRepository clients, TimeProvider clock)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var requests = await notices.GetOpenSeekRequestsAsync(now, cancellationToken).ConfigureAwait(false);
        if (requests.Count == 0)
            return 0;

        var candidates = await CandidatesAsync(now, cancellationToken).ConfigureAwait(false);
        if (candidates.Count == 0)
            return 0;

        var told = 0;
        foreach (var student in requests.GroupBy(r => r.StudentId))
        {
            var past = await notices.GetOfStudentAsync(student.Key, cancellationToken).ConfigureAwait(false);
            var items = SeekNoticePlan.For(
                [.. student],
                // Nobody is told about their own class.
                [.. candidates.Where(c => c.Class.Teacher != student.Key.Value)],
                // What was told before, and what the person has booked already, is not news.
                past.SelectMany(n => n.Items).Select(i => i.Offer).Concat(await BookedOffersAsync(student.Key, cancellationToken).ConfigureAwait(false)).ToHashSet(),
                past.Count > 0 ? past[0].NotifiedAtUtc : null,
                now);
            if (items.Count == 0)
                continue;

            await notices.AddAsync(SeekMatchNotice.Tell(student.Key, items, now), cancellationToken).ConfigureAwait(false);
            await notices.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            told++;
        }

        return told;
    }

    // The series (or single class) of every booking the person holds: under their account, or on a space's client card linked to it.
    private async Task<IReadOnlyList<Guid>> BookedOffersAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        var slots = (await bookings.FindByActorSubjectAsync(person, cancellationToken).ConfigureAwait(false))
            .Where(b => b.Status != BookingStatus.Cancelled)
            .Select(b => b.SlotId.Value)
            .ToHashSet();
        foreach (var card in await clients.GetByLinkedActorAcrossTenantsAsync(person, cancellationToken).ConfigureAwait(false))
        {
            var held = await bookings.GetActiveSlotIdsByClientsAsync(
                card.TenantId, [new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(card.Id.Value)], cancellationToken).ConfigureAwait(false);
            slots.UnionWith(held.Values.SelectMany(ids => ids).Select(id => id.Value));
        }

        if (slots.Count == 0)
            return [];

        return [.. (await offers.GetAsync([.. slots], cancellationToken).ConfigureAwait(false)).Select(o => o.Offer)];
    }

    // Confidential classes are never told about; a full one is not in the reading at all.
    private async Task<IReadOnlyList<SeekCandidate>> CandidatesAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var free = (await FreeOfferedClasses.ReadAsync(services, now, cancellationToken).ConfigureAwait(false))
            .Where(c => !c.Slot.Confidential)
            .ToList();
        var bySlot = (await offers.GetAsync([.. free.Select(c => c.Slot.SlotId)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(o => o.SlotId);

        var candidates = new List<SeekCandidate>();
        foreach (var c in free)
        {
            // An offer with no recorded opening is older than the field: not news.
            if (!bySlot.TryGetValue(c.Slot.SlotId, out var offer) || offer.FirstOpenedAtUtc is not { } opened)
                continue;

            candidates.Add(new SeekCandidate(offer.Offer, opened, c.Slot.SlotId, c.Slot.StartUtc, new OfferedClass(
                c.Slot.OwnerActorId ?? c.Slot.InstructorActorId, c.Slot.TenantId, c.Slot.Discipline, c.Format, c.City,
                c.LocalStart.DayOfWeek, PartOfDayBands.Of(TimeOnly.FromDateTime(c.LocalStart)))));
        }

        return candidates;
    }
}
