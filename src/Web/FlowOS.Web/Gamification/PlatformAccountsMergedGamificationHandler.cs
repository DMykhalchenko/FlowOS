// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Web.Gamification;

// DEC-137 §4/§6, DEC-154 item 2 — the Gamification module's own step of the orchestrated account merge, which it
// needs since a PlatformActor subject and a Practitioner reward owner are person references. Mirrors
// FlowOS.Web.LearningPaths.PlatformAccountsMergedLearningPathsHandler.
public sealed class PlatformAccountsMergedGamificationHandler : IOutboxEventHandler
{
    private readonly MoveGamificationOnMergeHandler _handler;

    public PlatformAccountsMergedGamificationHandler(MoveGamificationOnMergeHandler handler) =>
        _handler = handler;

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PlatformAccountsMergedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.platform_accounts_merged_unreadable");

        await _handler.HandleAsync(
            new MoveGamificationOnMergeCommand(payload.SurvivorAccountId, payload.RetiredAccountId),
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record PlatformAccountsMergedPayload(
        Guid SurvivorAccountId, Guid RetiredAccountId, Guid MergeId, DateTimeOffset OccurredAtUtc);
}
