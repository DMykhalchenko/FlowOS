// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Web.Notifications;

// #6095 — the Notifications module's own step of the same account merge (DEC-137 §4/§6):
// consuming PlatformAccountsMerged the same way every sibling module does (see
// FlowOS.Web.Telegram.PlatformAccountsMergedTelegramBindingHandler for the pattern this mirrors).
public sealed class PlatformAccountsMergedNotificationPreferenceHandler : IOutboxEventHandler
{
    private readonly DropNotificationPreferencesOnMergeHandler _handler;

    public PlatformAccountsMergedNotificationPreferenceHandler(DropNotificationPreferencesOnMergeHandler handler) =>
        _handler = handler;

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PlatformAccountsMergedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.platform_accounts_merged_unreadable");

        await _handler.HandleAsync(
            new DropNotificationPreferencesOnMergeCommand(payload.SurvivorAccountId, payload.RetiredAccountId),
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record PlatformAccountsMergedPayload(
        Guid SurvivorAccountId, Guid RetiredAccountId, Guid MergeId, DateTimeOffset OccurredAtUtc);
}
