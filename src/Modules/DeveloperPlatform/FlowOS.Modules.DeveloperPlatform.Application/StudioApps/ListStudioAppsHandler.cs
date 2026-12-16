// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;

namespace FlowOS.Modules.DeveloperPlatform.Application.StudioApps;

public sealed class ListStudioAppsHandler(
    ITenantAppInstallationRepository installations, IAppRegistrationRepository apps, IDeveloperAccountRepository developers,
    IWebhookDeliveryRepository deliveries, ISpaceAuthority spaces)
{
    public async Task<IReadOnlyList<StudioAppRow>> HandleAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        await SpaceManagers.RequireAsync(spaces, actor, space, cancellationToken).ConfigureAwait(false);
        var live = await installations.GetLiveOfTenantAsync(space, cancellationToken).ConfigureAwait(false);
        var failed = await deliveries.CountFailedAsync(space, [.. live.Select(i => i.Id)], cancellationToken).ConfigureAwait(false);
        var rows = new List<StudioAppRow>();
        foreach (var installation in live)
        {
            var app = await apps.FindAsync(installation.AppId, cancellationToken).ConfigureAwait(false);
            if (app is null)
                continue;
            var developer = await developers.FindAsync(app.DeveloperId, cancellationToken).ConfigureAwait(false);
            rows.Add(new StudioAppRow(
                installation.Id, app.Name, developer?.DisplayName ?? string.Empty, installation.InstalledAt,
                failed.GetValueOrDefault(installation.Id)));
        }
        return rows;
    }
}
