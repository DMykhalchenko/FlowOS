// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Web.Memberships;

// DEC-137 §4/§6 (#11580) — the Memberships module's own step of the orchestrated account merge: the teacher's plans and packages and the gifts a person bought or activated follow them to the surviving account.
// Mirrors FlowOS.Web.Gamification.PlatformAccountsMergedGamificationHandler.
public sealed class PlatformAccountsMergedMembershipsHandler : IOutboxEventHandler
{
    private readonly MoveMembershipsOnMergeHandler _handler;

    public PlatformAccountsMergedMembershipsHandler(MoveMembershipsOnMergeHandler handler) => _handler = handler;

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PlatformAccountsMergedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.platform_accounts_merged_unreadable");

        await _handler.HandleAsync(new MoveMembershipsOnMergeCommand(payload.SurvivorAccountId, payload.RetiredAccountId), cancellationToken).ConfigureAwait(false);
    }

    private sealed record PlatformAccountsMergedPayload(Guid SurvivorAccountId, Guid RetiredAccountId, Guid MergeId, DateTimeOffset OccurredAtUtc);
}
