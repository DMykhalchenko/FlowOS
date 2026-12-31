// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Web.Integrations;

// #13976 — a disconnected space sends nothing more, so the click marks kept for it go at once and cannot reach a dataset connected later.
public sealed class SpaceAdsConversionsDisconnectedHandler(IAdClickPermissionRepository permissions) : IOutboxEventHandler
{
    public string EventType => typeof(SpaceAdsConversionsDisconnected).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (JsonSerializer.Deserialize<Payload>(message.Payload)?.TenantId?.Value is not { } id)
            throw new InvalidOperationException("outbox.ads_conversions_disconnected_unreadable");

        await permissions.DeleteAllForAsync(new AdsRecipient.Space(new TenantId(id)), cancellationToken).ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record Payload(GuidValue? TenantId);
}
