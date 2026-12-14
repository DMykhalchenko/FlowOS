// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure;

// Blueprint §1.1: suspending a developer force-revokes every installation of their apps.
public sealed class ForceRevokeOnDeveloperSuspendedHandler(ITenantAppInstallationRepository installations) : IOutboxEventHandler
{
    public string EventType => typeof(DeveloperAccountSuspended).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SuspendedPayload>(message.Payload);
        if (payload?.AccountId is null)
            throw new InvalidOperationException("outbox.developer_suspended_unreadable");

        var live = await installations
            .GetLiveOfDeveloperAsync(new DeveloperAccountId(payload.AccountId.Value), cancellationToken)
            .ConfigureAwait(false);
        // An installation made after this suspension belongs to a reinstated developer: a replay leaves it alone.
        foreach (var installation in live.Where(i => i.InstalledAt <= payload.OccurredAt))
            installation.ForceRevoke(payload.OccurredAt);

        await installations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record SuspendedPayload(GuidValue? AccountId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
