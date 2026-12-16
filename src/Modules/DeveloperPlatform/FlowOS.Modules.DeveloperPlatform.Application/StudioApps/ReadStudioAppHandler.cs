// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.StudioApps;

public sealed class ReadStudioAppHandler(
    ITenantAppInstallationRepository installations, IAppRegistrationRepository apps, IDeveloperAccountRepository developers,
    IWebhookDeliveryRepository deliveries, IAppMisconductRepository reports, ISpaceAuthority spaces)
{
    public const int FailedShown = 20;

    // Null: this space has no such live installation; another space's installation is the same answer.
    public async Task<StudioAppDetail?> HandleAsync(
        PlatformActorId actor, TenantId space, AppInstallationId installationId, CancellationToken cancellationToken)
    {
        await SpaceManagers.RequireAsync(spaces, actor, space, cancellationToken).ConfigureAwait(false);
        var installation = await installations.FindAsync(installationId, cancellationToken).ConfigureAwait(false);
        if (installation is not { IsLive: true } || installation.TenantId != space)
            return null;
        var app = await apps.FindAsync(installation.AppId, cancellationToken).ConfigureAwait(false);
        if (app is null)
            return null;
        var developer = await developers.FindAsync(app.DeveloperId, cancellationToken).ConfigureAwait(false);
        var failed = await deliveries.GetFailedAsync(space, installation.Id, FailedShown, cancellationToken).ConfigureAwait(false);
        var filed = await reports.FindStudioReportAsync(space.Value, app.Id, cancellationToken).ConfigureAwait(false);
        return new StudioAppDetail(
            installation.Id, app.Name, developer?.DisplayName ?? string.Empty, installation.InstalledAt,
            [.. installation.Scopes.Order()],
            [.. failed.Select(d => new StudioFailedDelivery(d.EventName, d.FinishedAt ?? d.CreatedAt))],
            filed?.FiledAt);
    }
}
