// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;

namespace FlowOS.Web.Adapters;

/// <summary>
/// DEC-459 — «був» taken off after the close gives back the visit the mark had drawn. The event says which attendance; the class as it stands
/// now says whether to: a person marked again before this message arrived keeps the visit (the second draw found it there and took nothing),
/// so the order of the two does not matter.
/// </summary>
internal sealed class ReturnDrawnVisitOnPresenceCorrectedHandler : IOutboxEventHandler
{
    private readonly GetActOccurrenceQueryHandler _occurrences;
    private readonly GiveBackVisitHandler _return;

    public ReturnDrawnVisitOnPresenceCorrectedHandler(GetActOccurrenceQueryHandler occurrences, GiveBackVisitHandler @return)
    {
        _occurrences = occurrences;
        _return = @return;
    }

    public string EventType => typeof(OccurrencePresenceCorrected).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.occurrence_presence_corrected_unreadable");

        // A message written before the part was carried names no attendance.
        if (payload.AttendanceId == Guid.Empty)
            return;

        var occurrence = await _occurrences.HandleAsync(new GetActOccurrenceQuery(payload.TenantId, payload.OccurrenceId), cancellationToken).ConfigureAwait(false);
        if (occurrence is null || occurrence.Parts.Any(p => p.PartId == payload.AttendanceId && p.Fulfilment == PartFulfilment.Present))
            return;

        await _return.HandleAsync(new GiveBackVisitCommand(payload.TenantId, payload.AttendanceId), cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(ActOccurrenceId OccurrenceId, TenantId? TenantId, Guid AttendanceId);
}
