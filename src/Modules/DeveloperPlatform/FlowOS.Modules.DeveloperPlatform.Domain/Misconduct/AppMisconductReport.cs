// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

// A filed report is never changed (app-misconduct-report-spec.md §3): its status is read from the review outcomes. It is about an app and its developer, so it has no tenant;
// the filing studio is kept as a reference. A studio files a complaint about an app it installed; a security report is a platform reviewer's act (§4).
public sealed class AppMisconductReport : IPlatformOwned, IHasDomainEvents
{
    public const int DescriptionMaxLength = 2000;

    private readonly List<object> _domainEvents = [];

    public AppMisconductReportId Id { get; private set; }
    public AppRegistrationId AppId { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public Guid? FiledByStudioId { get; private set; }
    public AppMisconductCategory Category { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public DateTimeOffset FiledAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private AppMisconductReport() { }

    public static AppMisconductReport FileByStudio(
        AppRegistration app, TenantAppInstallation installation, PlatformActorId actorId, string description, DateTimeOffset now)
    {
        if (installation.AppId != app.Id)
            throw new InvalidOperationException("developer_platform.report_not_a_party");

        return New(app, actorId, installation.TenantId.Value, AppMisconductCategory.Complaint, description, now);
    }

    // A security report holds the app and revokes its installations at once, before the review.
    public static AppMisconductReport FileByReviewer(
        AppRegistration app, PlatformActorId reviewerId, AppMisconductCategory category, string description, DateTimeOffset now)
    {
        if (!Enum.IsDefined(category))
            throw new InvalidOperationException("developer_platform.report_category_invalid");

        if (reviewerId.Value == Guid.Empty || reviewerId == app.ActorId)
            throw new InvalidOperationException("developer_platform.reviewer_invalid");

        var report = New(app, reviewerId, studioId: null, category, description, now);
        if (category == AppMisconductCategory.Security)
        {
            app.Hold(now);
            report._domainEvents.Add(new AppMisconductSecurityReported(report.Id, app.Id, reviewerId, report.Description, now));
        }
        else
        {
            report._domainEvents.Add(new AppMisconductComplaintFiled(report.Id, app.Id, reviewerId, report.Description, now));
        }

        return report;
    }

    private static AppMisconductReport New(
        AppRegistration app, PlatformActorId actorId, Guid? studioId, AppMisconductCategory category, string description, DateTimeOffset now)
    {
        var text = description?.Trim() ?? string.Empty;
        if (text.Length is 0 or > DescriptionMaxLength)
            throw new InvalidOperationException("developer_platform.report_description_invalid");

        return new AppMisconductReport
        {
            Id = AppMisconductReportId.New(),
            AppId = app.Id,
            ActorId = actorId,
            FiledByStudioId = studioId,
            Category = category,
            Description = text,
            FiledAt = now,
        };
    }
}
