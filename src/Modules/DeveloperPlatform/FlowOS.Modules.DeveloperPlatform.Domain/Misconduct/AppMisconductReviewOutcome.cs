// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

// A person's decision on one or more reports, appended and never changed. Nothing else decides: no count of reports and no job (spec §3, invariant 3).
// That the reviewer is a platform operator is checked where the request comes in; here it is never the developer.
public sealed class AppMisconductReviewOutcome : IPlatformOwned, IHasDomainEvents
{
    public const int NoteMaxLength = 2000;

    private readonly List<object> _domainEvents = [];
    private List<Guid> _reportIds = [];

    public AppMisconductOutcomeId Id { get; private set; }
    public AppRegistrationId AppId { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public AppMisconductDecision Decision { get; private set; }
    public string Note { get; private set; } = string.Empty;
    public DateTimeOffset DecidedAt { get; private set; }

    public IReadOnlyList<AppMisconductReportId> ReportIds => _reportIds.ConvertAll(id => new AppMisconductReportId(id));
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private AppMisconductReviewOutcome() { }

    // appReports, responses and earlier are everything on file for this app: the hold is released only when no security report stays open or upheld.
    public static AppMisconductReviewOutcome Decide(
        AppRegistration app, IReadOnlyCollection<AppMisconductReport> appReports, IReadOnlyCollection<AppMisconductResponse> responses,
        IReadOnlyCollection<AppMisconductReviewOutcome> earlier, IReadOnlyCollection<AppMisconductReportId> decided,
        PlatformActorId reviewerId, AppMisconductDecision decision, string note, DateTimeOffset now)
    {
        if (reviewerId.Value == Guid.Empty || reviewerId == app.ActorId)
            throw new InvalidOperationException("developer_platform.reviewer_invalid");
        if (!Enum.IsDefined(decision))
            throw new InvalidOperationException("developer_platform.decision_invalid");
        var reports = appReports.Where(r => r.AppId == app.Id && decided.Contains(r.Id)).ToList();
        if (reports.Count == 0 || reports.Count != decided.Distinct().Count())
            throw new InvalidOperationException("developer_platform.report_not_found");
        var text = note?.Trim() ?? string.Empty;
        if (text.Length is 0 or > NoteMaxLength)
            throw new InvalidOperationException("developer_platform.decision_note_invalid");
        // A complaint takes nothing from the app before its developer has answered it.
        if (decision == AppMisconductDecision.Revoked
            && reports.Any(r => r.Category == AppMisconductCategory.Complaint && responses.All(a => a.ReportId != r.Id)))
            throw new InvalidOperationException("developer_platform.developer_response_missing");

        var outcome = new AppMisconductReviewOutcome
        {
            Id = AppMisconductOutcomeId.New(),
            AppId = app.Id,
            ActorId = reviewerId,
            Decision = decision,
            Note = text,
            DecidedAt = now,
            _reportIds = [.. reports.Select(r => r.Id.Value)],
        };

        if (decision == AppMisconductDecision.Revoked)
        {
            app.Hold(now);
            outcome._domainEvents.Add(new AppMisconductRevocationDecided(outcome.Id, app.Id, reviewerId, text, now));
        }
        else
        {
            outcome._domainEvents.Add(new AppMisconductClosedWithoutRevoke(outcome.Id, app.Id, decision, reviewerId, text, now));
            AppMisconductReviewOutcome[] all = [.. earlier, outcome];
            var held = appReports.Where(r => r.AppId == app.Id).Any(r => StatusOf(r, all) switch
            {
                AppMisconductReportStatus.Revoked => true,
                AppMisconductReportStatus.Open => r.Category == AppMisconductCategory.Security,
                _ => false,
            });
            if (held)
                app.Hold(now);
            else
                app.ReleaseHold(now);
        }

        return outcome;
    }

    public static AppMisconductReportStatus StatusOf(AppMisconductReport report, IEnumerable<AppMisconductReviewOutcome> outcomes)
    {
        var latest = outcomes.Where(o => o._reportIds.Contains(report.Id.Value)).MaxBy(o => o.DecidedAt);
        return latest?.Decision switch
        {
            null => AppMisconductReportStatus.Open,
            AppMisconductDecision.Dismissed => AppMisconductReportStatus.Dismissed,
            AppMisconductDecision.Cleared => AppMisconductReportStatus.Cleared,
            _ => AppMisconductReportStatus.Revoked,
        };
    }
}
