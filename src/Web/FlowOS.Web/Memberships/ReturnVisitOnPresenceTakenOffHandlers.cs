// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;

namespace FlowOS.Web.Memberships;

// #14053 — «came» taken off a closed class: the visit drawn for that attendance goes back. Through the outbox, so a failure is retried
// rather than lost; the return itself is idempotent. The record is re-read first: a mark put back before this ran keeps its visit.
public sealed class TakenOffVisitReturn(IActOccurrenceRepository occurrences, ReturnVisitHandler handler)
{
    public async Task ReturnAsync(ActOccurrenceId occurrenceId, TenantId? tenantId, Guid partId, CancellationToken cancellationToken)
    {
        // Empty on an event written before it carried the attendance: such a correction could not be of a drawn visit.
        if (partId == Guid.Empty)
            return;

        var occurrence = await occurrences.FindAsync(occurrenceId, tenantId, cancellationToken).ConfigureAwait(false);
        if (occurrence?.Parts.Any(p => p.Id.Value == partId && p.Fulfilment == PartFulfilment.Present) == true)
            return;

        await handler.HandleAsync(new ReturnVisitCommand(tenantId, partId), cancellationToken).ConfigureAwait(false);
    }
}

public sealed class ReturnVisitOnPresenceCorrectedHandler(TakenOffVisitReturn visits) : IOutboxEventHandler
{
    public string EventType => typeof(OccurrencePresenceCorrected).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.occurrence_presence_corrected_unreadable");

        return payload.Now == PartFulfilment.Present
            ? Task.CompletedTask
            : visits.ReturnAsync(payload.OccurrenceId, payload.TenantId, payload.PartId, cancellationToken);
    }

    private sealed record Payload(ActOccurrenceId OccurrenceId, TenantId? TenantId, PartFulfilment Now, Guid PartId);
}

public sealed class ReturnVisitOnParticipantRemovedHandler(TakenOffVisitReturn visits) : IOutboxEventHandler
{
    public string EventType => typeof(ParticipantRemovedAfterSeal).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.participant_removed_after_seal_unreadable");

        return visits.ReturnAsync(payload.OccurrenceId, payload.TenantId, payload.PartId, cancellationToken);
    }

    private sealed record Payload(ActOccurrenceId OccurrenceId, TenantId? TenantId, Guid PartId);
}
