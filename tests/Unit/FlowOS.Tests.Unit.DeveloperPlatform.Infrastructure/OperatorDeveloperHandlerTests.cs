// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Operator;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Infrastructure;

public class OperatorDeveloperHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeProvider Clock = new FixedClock(Now);
    private static readonly OperatorContext Operator = new(new PlatformActorId(Guid.NewGuid()));

    private readonly DeveloperAccount _developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Студія Код", Now);
    private readonly IDeveloperAccountRepository _developers = Substitute.For<IDeveloperAccountRepository>();
    private readonly IAppRegistrationRepository _apps = Substitute.For<IAppRegistrationRepository>();

    public OperatorDeveloperHandlerTests()
    {
        _developers.FindAsync(_developer.Id, Arg.Any<CancellationToken>()).Returns(_developer);
        _developers.ListAsync(Arg.Any<CancellationToken>()).Returns([_developer]);
    }

    [Fact]
    public async Task TheList_ShowsTheDeveloper_WithTheirAppsAndState()
    {
        var app = AppRegistration.Register(_developer, "Розклад на сайті", Now);
        _apps.GetOfDeveloperAsync(_developer.Id, Arg.Any<CancellationToken>()).Returns([app]);
        _developer.SuspendForAbuse(DeveloperSuspensionKind.Complaint, "скарги", Operator.Actor, Now);

        var row = Assert.Single(await new ListDevelopersForOperatorHandler(_developers, _apps).HandleAsync(default));

        Assert.Equal(("Студія Код", false, DeveloperSuspensionKind.Complaint, "скарги"),
            (row.DisplayName, row.IsVerified, row.SuspensionKind!.Value, row.SuspensionReason));
        Assert.Equal("Розклад на сайті", Assert.Single(row.Apps).Name);
    }

    [Fact]
    public async Task Verify_Suspend_AndReinstate_ChangeTheAccount_AndSave()
    {
        await new VerifyDeveloperHandler(_developers, Clock).HandleAsync(Operator, _developer.Id, "перевірили", default);
        await new SuspendDeveloperHandler(_developers, Clock)
            .HandleAsync(Operator, _developer.Id, DeveloperSuspensionKind.Security, "ключ відкритий", default);
        Assert.True(_developer.IsVerified);
        Assert.Equal(DeveloperSuspensionKind.Security, _developer.SuspensionKind);

        await new ReinstateDeveloperHandler(_developers, Clock).HandleAsync(Operator, _developer.Id, "ключ замінено", default);

        Assert.False(_developer.IsSuspended);
        await _developers.Received(3).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnknownDeveloper_IsRefused_AndNothingIsSaved()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new VerifyDeveloperHandler(_developers, Clock).HandleAsync(Operator, DeveloperAccountId.New(), "перевірили", default));

        Assert.Equal("developer_platform.account_not_found", error.Message);
        await _developers.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheQueue_NamesOnlyTheScopesTheLastPublishedVersionDidNotHave()
    {
        var app = AppRegistration.Register(_developer, "Журнал залу", Now);
        app.PublishSelfService(_developer, [AppScope.SchedulingRead], Now);
        app.SubmitForReview(_developer, [AppScope.SchedulingRead, AppScope.ClientReadFull], Now);
        _apps.GetAwaitingReviewAsync(Arg.Any<CancellationToken>()).Returns([app]);
        _developers.FindAsync(_developer.Id, Arg.Any<CancellationToken>()).Returns(_developer);

        var row = Assert.Single(await new ListVersionsForOperatorHandler(_developers, _apps).HandleAsync(default));

        Assert.Equal((2, "Студія Код"), (row.Number, row.DeveloperName));
        Assert.Equal([AppScope.ClientReadFull], row.NewScopes);
    }

    [Fact]
    public async Task ADecision_ChangesTheVersion_AndAnUnknownAppIsRefused()
    {
        var app = AppRegistration.Register(_developer, "Журнал залу", Now);
        var number = app.SubmitForReview(_developer, [AppScope.ClientReadFull], Now);
        _apps.FindAsync(app.Id, Arg.Any<CancellationToken>()).Returns(app);

        await new ApproveAppVersionHandler(_apps, Clock).HandleAsync(Operator, app.Id, number, "потрібен друк", default);
        Assert.Equal(AppVersionStatus.Published, Assert.Single(app.Versions).Status);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RejectAppVersionHandler(_apps, Clock).HandleAsync(Operator, AppRegistrationId.New(), number, "ні", default));
        Assert.Equal("developer_platform.version_not_found", error.Message);
        await _apps.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
