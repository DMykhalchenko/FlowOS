// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

// #8147 — where a person stands in every queue they wait in, across studios: the student's own «у черзі · N».
// The ClientIds are the person's per-studio CRM clients, resolved from the actor by the caller (StudentBookingClient's rule); the slots they wait for are then read
// ONCE for the whole set, and the place is counted over the entries still waiting.
// #8762 layer 13: ActorId adds the queues the person stands in AS an actor (a practitioner's hall, DEC-282); ClientId of such a place is the actor's id.
public sealed record GetClientWaitlistPlacesAcrossTenantsQuery(IReadOnlyCollection<ClientId> ClientIds, PlatformActorId? ActorId = null);

public sealed record TenantScopedWaitlistPlaceDto(
    Guid EntryId,
    Guid TenantId,
    Guid ClientId,
    Guid SlotId,
    // The real place in line, counted over the entries STILL queued — not the position stamped when the person joined: positions are never renumbered, so after the
    // first in line is promoted or leaves, the next one's stored position still says 2 while they are first.
    int Place,
    DateTimeOffset JoinedAtUtc);

public sealed class GetClientWaitlistPlacesAcrossTenantsQueryHandler
{
    private readonly IWaitlistRepository _repository;

    public GetClientWaitlistPlacesAcrossTenantsQueryHandler(IWaitlistRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<TenantScopedWaitlistPlaceDto>> HandleAsync(
        GetClientWaitlistPlacesAcrossTenantsQuery query, CancellationToken cancellationToken)
    {
        var mine = (await _repository.GetQueuedByClientsAcrossTenantsAsync(query.ClientIds, cancellationToken).ConfigureAwait(false)).ToList();
        if (query.ActorId is { } actorId)
            mine.AddRange(await _repository.GetQueuedByActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false));
        if (mine.Count == 0)
            return [];

        // The queues of the slots the person waits for — only to count the entries ahead; nothing of another person is returned.
        var queues = await _repository.GetBySlotIdsAsync([.. mine.Select(e => e.SlotId).Distinct()], cancellationToken).ConfigureAwait(false);
        var stillQueued = queues.Where(e => e.Status == WaitlistStatus.Queued).ToList();

        return [.. mine
            .Select(entry => new TenantScopedWaitlistPlaceDto(
                entry.Id.Value, entry.TenantId.Value, entry.SubjectId, entry.SlotId.Value,
                Place: stillQueued.Count(other => other.SlotId == entry.SlotId && other.Position <= entry.Position),
                entry.JoinedAtUtc))
            .OrderBy(dto => dto.JoinedAtUtc)];
    }
}
