// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.StudioApps;

public sealed record StudioAppRow(
    AppInstallationId InstallationId, string AppName, string DeveloperName, DateTimeOffset InstalledAt, int FailedDeliveries);
