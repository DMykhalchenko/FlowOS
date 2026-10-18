// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Web.LearningPaths;

// #6305, DEC-137 §4/§6 — the LearningPaths module's own step of the orchestrated account merge, which it
// needs since DEC-146 (item 5 is DEC-154's) gave it person references (teacher plans, actor enrolments). Mirrors
// FlowOS.Web.Booking.PlatformAccountsMergedBookingSubjectHandler.
public sealed class PlatformAccountsMergedLearningPathsHandler : IOutboxEventHandler
{
    private readonly MoveLearningPathsOnMergeHandler _handler;

    public PlatformAccountsMergedLearningPathsHandler(MoveLearningPathsOnMergeHandler handler) =>
        _handler = handler;

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PlatformAccountsMergedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.platform_accounts_merged_unreadable");

        await _handler.HandleAsync(
            new MoveLearningPathsOnMergeCommand(payload.SurvivorAccountId, payload.RetiredAccountId),
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record PlatformAccountsMergedPayload(
        Guid SurvivorAccountId, Guid RetiredAccountId, Guid MergeId, DateTimeOffset OccurredAtUtc);
}
