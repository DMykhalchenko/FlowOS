// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

public sealed class DecideAppReportHandler(IAppRegistrationRepository apps, IAppMisconductRepository reports, TimeProvider clock)
{
    public async Task HandleAsync(
        OperatorContext @operator, AppMisconductReportId reportId, AppMisconductDecision decision, string note,
        CancellationToken cancellationToken)
    {
        var report = await reports.FindReportAsync(reportId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("developer_platform.report_not_found");
        var app = await apps.FindAsync(report.AppId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("developer_platform.report_not_found");
        var appReports = await reports.GetReportsOfAppsAsync([app.Id], cancellationToken).ConfigureAwait(false);
        var responses = await reports.GetResponsesAsync([.. appReports.Select(r => r.Id)], cancellationToken).ConfigureAwait(false);
        var earlier = await reports.GetOutcomesAsync([app.Id], cancellationToken).ConfigureAwait(false);

        // A second operator, or a stale screen: the screen decides open reports only.
        if (AppMisconductReviewOutcome.StatusOf(report, earlier) != AppMisconductReportStatus.Open)
            throw new InvalidOperationException("developer_platform.report_already_decided");

        reports.Add(AppMisconductReviewOutcome.Decide(
            app, appReports, responses, earlier, [report.Id], @operator.Actor, decision, note, clock.GetUtcNow()));
        await reports.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
