// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// The facts that need a source nobody has yet — a confidential class (after the privacy review, #8359) and a hall rented to someone else (#8360) — are left at their
// defaults (false), not guessed: a follower's «closed / private / blocked» needs none, the follow legs do not return such a class.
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
        return new EventAccessResult(occurrence.Roles, EventAccess.For(occurrence, new EventFacts(), filter));
    }
}
