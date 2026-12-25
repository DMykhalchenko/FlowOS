// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

public sealed class ListReportsForOperatorHandler(
    IDeveloperAccountRepository developers, IAppRegistrationRepository apps, IAppMisconductRepository reports)
{
    // Open reports only: what was decided stays in Audit.
    public async Task<IReadOnlyList<ReportForOperator>> HandleAsync(CancellationToken cancellationToken)
    {
        var all = await reports.GetReportsAsync(cancellationToken).ConfigureAwait(false);
        var outcomes = await reports.GetOutcomesAsync([.. all.Select(r => r.AppId).Distinct()], cancellationToken).ConfigureAwait(false);
        var open = all.Where(r => AppMisconductReviewOutcome.StatusOf(r, outcomes) == AppMisconductReportStatus.Open).ToList();
        var responses = await reports.GetResponsesAsync([.. open.Select(r => r.Id)], cancellationToken).ConfigureAwait(false);

        var rows = new List<ReportForOperator>();
        foreach (var report in open)
        {
            var app = await apps.FindAsync(report.AppId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("developer_platform.report_not_found");
            var developer = await developers.RequireAsync(app.DeveloperId, cancellationToken).ConfigureAwait(false);
            var response = responses.LastOrDefault(r => r.ReportId == report.Id);
            rows.Add(new ReportForOperator(
                report.Id, app.Id, app.Name, developer.DisplayName, report.Category, report.Description, report.FiledByStudioId,
                report.FiledAt, response?.Text, response?.RespondedAt));
        }

        return rows;
    }
}
