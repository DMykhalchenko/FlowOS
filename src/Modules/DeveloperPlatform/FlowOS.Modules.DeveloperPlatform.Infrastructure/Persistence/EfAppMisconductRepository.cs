// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

internal sealed class EfAppMisconductRepository(DeveloperPlatformDbContext db) : IAppMisconductRepository
{
    public Task<AppMisconductReport?> FindReportAsync(AppMisconductReportId id, CancellationToken cancellationToken) =>
        db.AppMisconductReports.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AppMisconductReport>> GetReportsOfAppsAsync(
        IReadOnlyCollection<AppRegistrationId> appIds, CancellationToken cancellationToken) =>
        await db.AppMisconductReports.Where(r => appIds.Contains(r.AppId)).OrderByDescending(r => r.FiledAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AppMisconductResponse>> GetResponsesAsync(
        IReadOnlyCollection<AppMisconductReportId> reportIds, CancellationToken cancellationToken) =>
        await db.AppMisconductResponses.Where(r => reportIds.Contains(r.ReportId)).OrderBy(r => r.RespondedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<AppMisconductReport?> FindStudioReportAsync(Guid studioId, AppRegistrationId appId, CancellationToken cancellationToken) =>
        db.AppMisconductReports.FirstOrDefaultAsync(r => r.FiledByStudioId == studioId && r.AppId == appId, cancellationToken);

    public async Task<IReadOnlyList<AppMisconductReport>> GetReportsAsync(CancellationToken cancellationToken) =>
        await db.AppMisconductReports.OrderByDescending(r => r.FiledAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AppMisconductReviewOutcome>> GetOutcomesAsync(
        IReadOnlyCollection<AppRegistrationId> appIds, CancellationToken cancellationToken) =>
        await db.AppMisconductReviewOutcomes.Where(o => appIds.Contains(o.AppId)).OrderBy(o => o.DecidedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    // The report itself never changes; rewriting its row makes xmin refuse a second decision made from the same read.
    public void Add(AppMisconductReviewOutcome outcome)
    {
        foreach (var report in db.ChangeTracker.Entries<AppMisconductReport>().Where(e => outcome.ReportIds.Contains(e.Entity.Id)))
            report.Property(r => r.Description).IsModified = true;
        db.AppMisconductReviewOutcomes.Add(outcome);
    }

    public void Add(AppMisconductReport report) => db.AppMisconductReports.Add(report);

    public void Add(AppMisconductResponse response) => db.AppMisconductResponses.Add(response);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException conflict) when (conflict.Entries.Any(e => e.Entity is AppMisconductReport))
        {
            throw new InvalidOperationException("developer_platform.report_already_decided", conflict);
        }
    }
}
