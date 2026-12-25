// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Xunit;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Domain;

public class AppMisconductTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Reviewer = new(Guid.NewGuid());
    private static readonly PlatformActorId StudioAdmin = new(Guid.NewGuid());

    private readonly DeveloperAccount _developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Dev", Now);
    private readonly AppRegistration _app;
    private readonly TenantAppInstallation _installation;

    public AppMisconductTests()
    {
        _app = AppRegistration.Register(_developer, "App", Now);
        _app.PublishSelfService(_developer, [AppScope.BookingRead], Now);
        _installation = Install();
    }

    private TenantAppInstallation Install() =>
        TenantAppInstallation.Install(new TenantId(Guid.NewGuid()), _app, _developer, true, 1, [AppScope.BookingRead], StudioAdmin, Now);

    private AppMisconductReport Complaint() => AppMisconductReport.FileByStudio(_app, _installation, StudioAdmin, "Spam", Now);

    private AppMisconductReport SecurityReport() =>
        AppMisconductReport.FileByReviewer(_app, Reviewer, AppMisconductCategory.Security, "Leak", Now);

    private AppMisconductReviewOutcome Decide(
        AppMisconductReport report, AppMisconductDecision decision, AppMisconductReport[]? all = null,
        AppMisconductResponse[]? responses = null, AppMisconductReviewOutcome[]? earlier = null, PlatformActorId? reviewer = null) =>
        AppMisconductReviewOutcome.Decide(
            _app, all ?? [report], responses ?? [], earlier ?? [], [report.Id], reviewer ?? Reviewer, decision, "Checked", Now);

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void Complaint_KeepsTheStudio_AndTouchesNothing()
    {
        var report = Complaint();

        Assert.Equal(_installation.TenantId.Value, report.FiledByStudioId);
        Assert.Empty(report.DomainEvents);
        Assert.Null(_app.HeldAt);
        Assert.Equal(AppMisconductReportStatus.Open, AppMisconductReviewOutcome.StatusOf(report, []));
    }

    [Fact]
    public void Complaint_IsRefusedForAnInstallationOfAnotherApp()
    {
        var other = AppRegistration.Register(_developer, "Other", Now);

        Assert.Equal("developer_platform.report_not_a_party",
            Refusal(() => AppMisconductReport.FileByStudio(other, _installation, StudioAdmin, "Spam", Now)));
    }

    [Fact]
    public void SecurityReport_HoldsTheApp_AndAsksForTheRevoke()
    {
        var report = SecurityReport();

        Assert.IsType<AppMisconductSecurityReported>(Assert.Single(report.DomainEvents));
        Assert.Equal(Now, _app.HeldAt);
        Assert.Equal("developer_platform.app_held", Refusal(() => Install()));
    }

    [Fact]
    public void Clearing_TheOnlySecurityReport_ReleasesTheApp()
    {
        var report = SecurityReport();

        var outcome = Decide(report, AppMisconductDecision.Cleared);

        Assert.Null(_app.HeldAt);
        Assert.Equal(AppMisconductReportStatus.Cleared, AppMisconductReviewOutcome.StatusOf(report, [outcome]));
    }

    [Fact]
    public void TheHoldStays_WhileAnotherSecurityReportIsOpen()
    {
        var first = SecurityReport();
        var second = SecurityReport();

        Decide(first, AppMisconductDecision.Cleared, all: [first, second]);

        Assert.NotNull(_app.HeldAt);
    }

    [Fact]
    public void Complaint_IsNotUpheld_BeforeTheDeveloperAnswers()
    {
        var report = Complaint();

        Assert.Equal("developer_platform.developer_response_missing",
            Refusal(() => Decide(report, AppMisconductDecision.Revoked)));

        var response = AppMisconductResponse.To(report, _app, _developer.ActorId, "Fixed", Now);
        var outcome = Decide(report, AppMisconductDecision.Revoked, responses: [response]);

        Assert.IsType<AppMisconductRevocationDecided>(Assert.Single(outcome.DomainEvents));
        Assert.NotNull(_app.HeldAt);
    }

    [Fact]
    public void DismissingAComplaint_DoesNotReleaseAnUpheldFinding()
    {
        var security = SecurityReport();
        var complaint = Complaint();
        var upheld = Decide(security, AppMisconductDecision.Revoked, all: [security, complaint]);

        Decide(complaint, AppMisconductDecision.Dismissed, all: [security, complaint], earlier: [upheld]);

        Assert.NotNull(_app.HeldAt);
    }

    [Fact]
    public void ManyComplaints_ChangeNothingByThemselves()
    {
        var reports = Enumerable.Range(0, 20).Select(_ => Complaint()).ToList();

        Assert.Null(_app.HeldAt);
        Assert.All(reports, r => Assert.Empty(r.DomainEvents));
        Assert.True(_installation.IsLive);
    }

    [Fact]
    public void TheDeveloper_DoesNotReviewTheirOwnApp()
    {
        var report = Complaint();

        Assert.Equal("developer_platform.reviewer_invalid",
            Refusal(() => Decide(report, AppMisconductDecision.Dismissed, reviewer: _developer.ActorId)));
    }

    [Fact]
    public void OnlyTheDeveloper_Responds()
    {
        var report = Complaint();

        Assert.Equal("developer_platform.app_not_owned",
            Refusal(() => AppMisconductResponse.To(report, _app, StudioAdmin, "No", Now)));
    }

    [Fact]
    public void TheReviewer_CannotFileAgainstTheirOwnApp() =>
        Assert.Equal("developer_platform.reviewer_invalid",
            Refusal(() => AppMisconductReport.FileByReviewer(_app, _app.ActorId, AppMisconductCategory.Security, "Leak", Now)));

    [Fact]
    public void AComplaintFromTheReviewer_SaysWhoAndWhy_AndHoldsNothing()
    {
        var report = AppMisconductReport.FileByReviewer(_app, Reviewer, AppMisconductCategory.Complaint, "Spam", Now);

        var filed = Assert.IsType<AppMisconductComplaintFiled>(Assert.Single(report.DomainEvents));
        Assert.Equal((Reviewer, "Spam"), (filed.OperatorId, filed.Reason));
        Assert.Null(_app.HeldAt);
    }

    [Theory]
    [InlineData(AppMisconductDecision.Dismissed)]
    [InlineData(AppMisconductDecision.Cleared)]
    public void ADecisionThatRevokesNothing_SaysWhoAndWhy(AppMisconductDecision decision)
    {
        var outcome = Decide(Complaint(), decision);

        var closed = Assert.IsType<AppMisconductClosedWithoutRevoke>(Assert.Single(outcome.DomainEvents));
        Assert.Equal((decision, Reviewer, "Checked"), (closed.Decision, closed.OperatorId, closed.Reason));
    }
}
