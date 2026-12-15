// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// A confidential class is fed from the leader's switch on the slot (#7673) through ClassConfidentiality, the one reading; a class in a hall rented to someone else (#8360) is read from the
// confirmed rental that holds it (RentedClassFactsReader, derived hall + renter + window). A follower's «closed / private / blocked» needs neither, the follow legs do not return such a class.
internal sealed class EventAccessClient : IEventAccessClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public EventAccessClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<EventAccessResult> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var occurrence = await scope.ServiceProvider.GetRequiredService<PersonOccurrenceReader>()
            .GetOneAsync(actor, new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);

        if (occurrence is null)
            return EventAccessResult.Nothing;

        // The «Роль» filter chooses WHICH of several relations a list shows; a detail is opened from a row that is already in. «Усі» leaves a follow out, so a person whose only
        // relation is a follow must be asked as «Стежу» or EventAccess would answer Hidden for the very class they opened.
        var filter = occurrence.Roles == PersonOccurrenceRoles.Following ? PersonOccurrenceRoles.Following : PersonOccurrenceRoles.None;
        var slot = await scope.ServiceProvider.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        var rentedOut = slot is not null && await RentedClassFactsReader.IsRentedOutAsync(scope.ServiceProvider, slot, cancellationToken).ConfigureAwait(false);
        var facts = new EventFacts(Confidential: slot is { IsConfidential: true }, RentedOutToOther: rentedOut);
        return new EventAccessResult(occurrence.Roles, EventAccess.For(occurrence, facts, filter));
    }
}
