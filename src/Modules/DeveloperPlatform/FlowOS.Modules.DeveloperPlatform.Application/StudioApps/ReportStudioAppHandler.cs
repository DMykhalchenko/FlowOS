// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.StudioApps;

public sealed class ReportStudioAppHandler(
    ITenantAppInstallationRepository installations, IAppRegistrationRepository apps, IAppMisconductRepository reports,
    ISpaceAuthority spaces, TimeProvider clock)
{
    // One report of a space per app: a second one is the first one again, and files nothing.
    public async Task HandleAsync(
        PlatformActorId actor, TenantId space, AppInstallationId installationId, string description, CancellationToken cancellationToken)
    {
        await SpaceManagers.RequireAsync(spaces, actor, space, cancellationToken).ConfigureAwait(false);
        var installation = await installations.FindAsync(installationId, cancellationToken).ConfigureAwait(false);
        if (installation is not { IsLive: true } || installation.TenantId != space)
            throw new InvalidOperationException("developer_platform.studio_app_not_found");
        var app = await apps.FindAsync(installation.AppId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("developer_platform.studio_app_not_found");
        var report = AppMisconductReport.FileByStudio(app, installation, actor, description, clock.GetUtcNow());
        if (await reports.FindStudioReportAsync(space.Value, app.Id, cancellationToken).ConfigureAwait(false) is not null)
            return;
        reports.Add(report);
        await reports.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
