// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

public sealed class ApproveAppVersionHandler(IAppRegistrationRepository apps, TimeProvider clock)
{
    public async Task HandleAsync(OperatorContext @operator, AppRegistrationId appId, int number, string reason, CancellationToken cancellationToken)
    {
        var app = await apps.FindAsync(appId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("developer_platform.version_not_found");
        app.Approve(number, @operator.Actor, reason, clock.GetUtcNow());
        await apps.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
