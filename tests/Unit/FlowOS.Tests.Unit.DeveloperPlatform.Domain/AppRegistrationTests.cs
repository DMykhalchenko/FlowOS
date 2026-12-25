// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Domain;

public sealed class AppRegistrationTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private static DeveloperAccount Developer() => DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Acme", Now);

    private static AppRegistration App(DeveloperAccount developer) => AppRegistration.Register(developer, "Sync", Now);

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private static readonly FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId Operator = new(Guid.NewGuid());

    [Fact]
    public void Register_StartsPrivate_WithNoVersion()
    {
        var developer = Developer();

        var app = App(developer);

        Assert.Equal(AppVisibility.Private, app.Visibility);
        Assert.Equal(developer.ActorId, app.ActorId);
        Assert.Empty(app.Versions);
    }

    [Fact]
    public void ASuspendedDeveloper_CannotRegisterOrPublish()
    {
        var developer = Developer();
        var app = App(developer);
        developer.SuspendSelf(Now);

        Assert.Equal("developer_platform.account_suspended", Refusal(() => App(developer)));
        Assert.Equal(
            "developer_platform.account_suspended",
            Refusal(() => app.PublishSelfService(developer, [AppScope.BookingRead], Now)));
    }

    [Fact]
    public void AnotherDeveloper_CannotAddAVersion() =>
        Assert.Equal(
            "developer_platform.app_not_owned",
            Refusal(() => App(Developer()).PublishSelfService(Developer(), [AppScope.BookingRead], Now)));

    [Fact]
    public void WiderScopes_AreANewVersion_AndTheOldOneKeepsItsOwn()
    {
        var developer = Developer();
        var app = App(developer);
        app.PublishSelfService(developer, [AppScope.BookingRead], Now);

        app.PublishSelfService(developer, [AppScope.ClientReadBasic, AppScope.BookingRead, AppScope.BookingRead], Now);

        Assert.Equal([AppScope.BookingRead], app.Versions[0].Scopes);
        Assert.Equal([AppScope.BookingRead, AppScope.ClientReadBasic], app.Versions[1].Scopes);
        Assert.Equal(2, app.Versions[1].Number);
    }

    [Fact]
    public void NoScopes_OrAnUndefinedOne_IsRefused()
    {
        var developer = Developer();
        var app = App(developer);

        Assert.Equal("developer_platform.scopes_invalid", Refusal(() => app.PublishSelfService(developer, [], Now)));
        Assert.Equal("developer_platform.scopes_invalid", Refusal(() => app.PublishSelfService(developer, [(AppScope)99], Now)));
    }

    [Fact]
    public void TheScopeList_IsClosed_AndHoldsNoPaymentScope() =>
        Assert.Equal(
            ["SchedulingRead", "BookingRead", "MembershipRead", "AttendanceRead", "ClientReadBasic", "ClientReadFull", "ShopRead", "LeasingRead"],
            Enum.GetNames<AppScope>());

    [Fact]
    public void Review_PublishesOnApproval_AndRefusesASecondDecision()
    {
        var developer = Developer();
        var app = App(developer);
        var number = app.SubmitForReview(developer, [AppScope.BookingRead], Now);
        Assert.Equal(
            "developer_platform.version_pending",
            Refusal(() => app.SubmitForReview(developer, [AppScope.BookingRead], Now)));

        app.Approve(number, Operator, "ok", Now);

        Assert.Equal(AppVersionStatus.Published, app.Versions[0].Status);
        Assert.Single(app.DomainEvents.OfType<AppVersionPublished>());
        Assert.Equal("developer_platform.version_not_pending", Refusal(() => app.Reject(number, Operator, "late", Now)));
    }

    [Fact]
    public void ARejectedVersion_KeepsTheReason_AndCannotBeDeprecated()
    {
        var developer = Developer();
        var app = App(developer);
        var number = app.SubmitForReview(developer, [AppScope.BookingRead], Now);

        app.Reject(number, Operator, " too broad ", Now);

        Assert.Equal("too broad", app.Versions[0].RejectionReason);
        Assert.Equal("developer_platform.version_not_published", Refusal(() => app.Deprecate(number, Now)));
    }

    [Fact]
    public void TheFullClientRead_NeedsReview()
    {
        var developer = Developer();
        var app = App(developer);

        Assert.Equal(
            "developer_platform.review_required",
            Refusal(() => app.PublishSelfService(developer, [AppScope.ClientReadFull], Now)));
        app.Approve(app.SubmitForReview(developer, [AppScope.ClientReadFull], Now), new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid()), "ok", Now);

        Assert.Equal(AppVersionStatus.Published, app.Versions[0].Status);
    }

    [Fact]
    public void GoingPublic_NeedsEveryPublishedVersionReviewed()
    {
        var developer = Developer();
        var app = App(developer);
        Assert.Equal("developer_platform.review_required", Refusal(() => app.SetVisibility(AppVisibility.Public, Now)));
        var alone = app.PublishSelfService(developer, [AppScope.BookingRead], Now);
        app.Approve(app.SubmitForReview(developer, [AppScope.BookingRead], Now), new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid()), "ok", Now);
        Assert.Equal("developer_platform.review_required", Refusal(() => app.SetVisibility(AppVisibility.Public, Now)));

        app.Deprecate(alone, Now);
        app.SetVisibility(AppVisibility.Public, Now);

        Assert.Equal(
            "developer_platform.review_required",
            Refusal(() => app.PublishSelfService(developer, [AppScope.BookingRead], Now)));
    }

    [Fact]
    public void Deprecate_AndVisibility_RaiseOnceEach()
    {
        var developer = Developer();
        var app = App(developer);
        var number = app.SubmitForReview(developer, [AppScope.BookingRead], Now);
        app.Approve(number, Operator, "ok", Now);
        app.SetVisibility(AppVisibility.Public, Now);

        app.Deprecate(number, Now);
        app.Deprecate(number, Now);
        app.SetVisibility(AppVisibility.Public, Now);

        Assert.Single(app.DomainEvents.OfType<AppVersionDeprecated>());
        Assert.Single(app.DomainEvents.OfType<AppVisibilityChanged>());
    }
}
