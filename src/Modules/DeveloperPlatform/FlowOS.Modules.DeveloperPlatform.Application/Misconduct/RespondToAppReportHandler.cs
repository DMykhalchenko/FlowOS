// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.Misconduct;

public sealed class RespondToAppReportHandler(IAppRegistrationRepository apps, IAppMisconductRepository reports, TimeProvider clock)
{
    // A suspended developer still answers: the answer is their side of the review (misconduct spec §4).
    public async Task HandleAsync(PlatformActorId actorId, AppMisconductReportId reportId, string text, CancellationToken cancellationToken)
    {
        var report = await reports.FindReportAsync(reportId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("developer_platform.report_not_found");
        var app = await apps.FindAsync(report.AppId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("developer_platform.report_not_found");

        reports.Add(AppMisconductResponse.To(report, app, actorId, text, clock.GetUtcNow()));
        await reports.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
