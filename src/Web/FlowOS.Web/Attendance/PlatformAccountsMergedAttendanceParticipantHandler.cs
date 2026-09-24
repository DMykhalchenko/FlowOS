// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Web.Attendance;

// #6092, DEC-137 §4/§6 — the Attendance module's own step of the orchestrated account merge (#5975),
// consuming PlatformAccountsMerged the same way every sibling module does (see
// FlowOS.Web.Telegram.PlatformAccountsMergedTelegramBindingHandler for the pattern this mirrors).
public sealed class PlatformAccountsMergedAttendanceParticipantHandler : IOutboxEventHandler
{
    private readonly ReassignAttendanceParticipantSubjectsOnMergeHandler _handler;

    public PlatformAccountsMergedAttendanceParticipantHandler(ReassignAttendanceParticipantSubjectsOnMergeHandler handler) =>
        _handler = handler;

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PlatformAccountsMergedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.platform_accounts_merged_unreadable");

        await _handler.HandleAsync(
            new ReassignAttendanceParticipantSubjectsOnMergeCommand(payload.SurvivorAccountId, payload.RetiredAccountId),
            cancellationToken).ConfigureAwait(false);
    }

    // SurvivorAccountId/RetiredAccountId/MergeId are plain Guid on the event (not value objects), so they
    // serialize as bare JSON strings — unlike OperatorId (a PlatformActorId), which this consumer has no
    // use for and deliberately does not declare.
    private sealed record PlatformAccountsMergedPayload(
        Guid SurvivorAccountId, Guid RetiredAccountId, Guid MergeId, DateTimeOffset OccurredAtUtc);
}
