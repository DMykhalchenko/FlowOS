// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Application.Operator;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Infrastructure;

public class OperatorReportHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly OperatorContext Operator = new(new PlatformActorId(Guid.NewGuid()));

    private readonly TimeProvider _clock = new FixedClock(Now);
    private readonly DeveloperAccount _developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Студія Код", Now);
    private readonly AppRegistration _app;
    private readonly AppMisconductReport _report;
    private readonly List<AppMisconductReviewOutcome> _outcomes = [];
    private readonly IDeveloperAccountRepository _developers = Substitute.For<IDeveloperAccountRepository>();
    private readonly IAppRegistrationRepository _apps = Substitute.For<IAppRegistrationRepository>();
    private readonly IAppMisconductRepository _reports = Substitute.For<IAppMisconductRepository>();

    public OperatorReportHandlerTests()
    {
        _app = AppRegistration.Register(_developer, "Нагадувач", Now);
        _report = AppMisconductReport.FileByReviewer(_app, Operator.Actor, AppMisconductCategory.Security, "ключ", Now);
        _developers.FindAsync(_developer.Id, Arg.Any<CancellationToken>()).Returns(_developer);
        _apps.FindAsync(_app.Id, Arg.Any<CancellationToken>()).Returns(_app);
        _reports.FindReportAsync(_report.Id, Arg.Any<CancellationToken>()).Returns(_report);
        _reports.GetReportsAsync(Arg.Any<CancellationToken>()).Returns([_report]);
        _reports.GetReportsOfAppsAsync(Arg.Any<IReadOnlyCollection<AppRegistrationId>>(), Arg.Any<CancellationToken>()).Returns([_report]);
        _reports.GetResponsesAsync(Arg.Any<IReadOnlyCollection<AppMisconductReportId>>(), Arg.Any<CancellationToken>()).Returns([]);
        _reports.GetOutcomesAsync(Arg.Any<IReadOnlyCollection<AppRegistrationId>>(), Arg.Any<CancellationToken>()).Returns(_outcomes);
        _reports.When(r => r.Add(Arg.Any<AppMisconductReviewOutcome>())).Do(c => _outcomes.Add(c.Arg<AppMisconductReviewOutcome>()));
    }

    private Task Decide(AppMisconductDecision decision) =>
        new DecideAppReportHandler(_apps, _reports, _clock).HandleAsync(Operator, _report.Id, decision, "перевірено", default);

    private async Task<IReadOnlyList<ReportForOperator>> List() =>
        await new ListReportsForOperatorHandler(_developers, _apps, _reports).HandleAsync(default);

    [Fact]
    public async Task ADecidedReport_LeavesTheList_AndCannotBeDecidedAgain()
    {
        Assert.Equal("Студія Код", Assert.Single(await List()).DeveloperName);

        await Decide(AppMisconductDecision.Cleared);

        Assert.Empty(await List());
        Assert.Null(_app.HeldAt);
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => Decide(AppMisconductDecision.Revoked));
        Assert.Equal("developer_platform.report_already_decided", refusal.Message);
    }

    [Fact]
    public async Task Filing_AddsTheReport_AndSaves()
    {
        await new FileAppReportHandler(_apps, _reports, _clock).HandleAsync(Operator, _app.Id, AppMisconductCategory.Complaint, "листи", default);

        _reports.Received(1).Add(Arg.Is<AppMisconductReport>(r => r.Description == "листи" && r.FiledByStudioId == null));
        await _reports.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
