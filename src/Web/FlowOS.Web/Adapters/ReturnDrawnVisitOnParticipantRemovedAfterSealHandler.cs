// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Memberships.Application.Commands;

namespace FlowOS.Web.Adapters;

// DEC-459 — a walk-in removed from a closed class gives back the visit drawn for them. Adding them again makes a new part, so nothing is re-read here.
internal sealed class ReturnDrawnVisitOnParticipantRemovedAfterSealHandler : IOutboxEventHandler
{
    private readonly GiveBackVisitHandler _return;

    public ReturnDrawnVisitOnParticipantRemovedAfterSealHandler(GiveBackVisitHandler @return) => _return = @return;

    public string EventType => typeof(ParticipantRemovedAfterSeal).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.participant_removed_after_seal_unreadable");

        // A message written before the part was carried names no attendance.
        if (payload.AttendanceId != Guid.Empty)
            await _return.HandleAsync(new GiveBackVisitCommand(payload.TenantId, payload.AttendanceId), cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(TenantId? TenantId, Guid AttendanceId);
}
