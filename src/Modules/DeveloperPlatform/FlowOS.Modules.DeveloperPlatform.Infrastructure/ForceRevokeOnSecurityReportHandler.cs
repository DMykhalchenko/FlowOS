// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure;

public sealed class ForceRevokeOnSecurityReportHandler(ITenantAppInstallationRepository installations)
    : ForceRevokeAppInstallationsHandler(installations)
{
    public override string EventType => typeof(AppMisconductSecurityReported).FullName!;
}
