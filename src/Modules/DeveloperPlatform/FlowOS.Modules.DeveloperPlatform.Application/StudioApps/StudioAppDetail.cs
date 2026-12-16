// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.StudioApps;

// Reported: the space has already filed a report on this app, so the page shows the line instead of the link.
public sealed record StudioAppDetail(
    AppInstallationId InstallationId, string AppName, string DeveloperName, DateTimeOffset InstalledAt,
    IReadOnlyList<AppScope> Scopes, IReadOnlyList<StudioFailedDelivery> FailedDeliveries, DateTimeOffset? ReportedAt);
