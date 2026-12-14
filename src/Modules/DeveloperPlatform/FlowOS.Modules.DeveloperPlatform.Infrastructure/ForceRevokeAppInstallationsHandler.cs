// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure;

// A security report, or a reviewer's decision to revoke, ends every live installation of the app (misconduct spec §4).
public abstract class ForceRevokeAppInstallationsHandler(ITenantAppInstallationRepository installations) : IOutboxEventHandler
{
    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<AppPayload>(message.Payload);
        if (payload?.AppId is null)
            throw new InvalidOperationException("outbox.app_misconduct_unreadable");

        var live = await installations
            .GetLiveOfAppAsync(new AppRegistrationId(payload.AppId.Value), cancellationToken)
            .ConfigureAwait(false);
        // An installation made later belongs to a released app: a replay leaves it alone.
        foreach (var installation in live.Where(i => i.InstalledAt <= payload.OccurredAt))
            installation.ForceRevoke(payload.OccurredAt);

        await installations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record AppPayload(GuidValue? AppId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
