// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Web.Integrations;

// #13976 — a disconnected teacher sends nothing more, so the click marks kept for it go at once and cannot reach a dataset connected later.
public sealed class TeacherAdsConversionsDisconnectedHandler(IAdClickPermissionRepository permissions) : IOutboxEventHandler
{
    public string EventType => typeof(TeacherAdsConversionsDisconnected).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (JsonSerializer.Deserialize<Payload>(message.Payload)?.ActorId?.Value is not { } id)
            throw new InvalidOperationException("outbox.ads_conversions_disconnected_unreadable");

        await permissions.DeleteAllForAsync(new AdsRecipient.Teacher(new PlatformActorId(id)), cancellationToken).ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record Payload(GuidValue? ActorId);
}
