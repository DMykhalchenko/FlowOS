// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure;

public sealed class ForceRevokeOnRevocationDecidedHandler(ITenantAppInstallationRepository installations)
    : ForceRevokeAppInstallationsHandler(installations)
{
    public override string EventType => typeof(AppMisconductRevocationDecided).FullName!;
}
