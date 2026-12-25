// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

public sealed class FileAppReportHandler(IAppRegistrationRepository apps, IAppMisconductRepository reports, TimeProvider clock)
{
    public async Task HandleAsync(
        OperatorContext @operator, AppRegistrationId appId, AppMisconductCategory category, string description, CancellationToken cancellationToken)
    {
        var app = await apps.FindAsync(appId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("developer_platform.report_not_found");

        reports.Add(AppMisconductReport.FileByReviewer(app, @operator.Actor, category, description, clock.GetUtcNow()));
        await reports.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
