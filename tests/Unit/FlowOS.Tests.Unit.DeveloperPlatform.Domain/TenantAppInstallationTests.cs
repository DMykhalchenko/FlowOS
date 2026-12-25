// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Xunit;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Domain;

public class TenantAppInstallationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = new(Guid.NewGuid());
    private static readonly PlatformActorId Admin = new(Guid.NewGuid());

    private static (DeveloperAccount, AppRegistration) Published()
    {
        var developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Dev", Now);
        var app = AppRegistration.Register(developer, "App", Now);
        app.PublishSelfService(developer, [AppScope.BookingRead, AppScope.ShopRead], Now);
        return (developer, app);
    }

    private static TenantAppInstallation Installed(DeveloperAccount developer, AppRegistration app) =>
        TenantAppInstallation.Install(Studio, app, developer, true, 1, [AppScope.BookingRead], Admin, Now);

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void Install_KeepsOnlyTheConsentedScopes()
    {
        var (developer, app) = Published();

        var installation = Installed(developer, app);

        Assert.Equal([AppScope.BookingRead], installation.Scopes);
        Assert.IsType<TenantAppInstalled>(Assert.Single(installation.DomainEvents));
    }

    [Fact]
    public void Install_RefusesAPrivateAppForAStudioTheDeveloperDoesNotManage()
    {
        var (developer, app) = Published();

        Assert.Equal("developer_platform.app_private", Refusal(() =>
            TenantAppInstallation.Install(Studio, app, developer, false, 1, [AppScope.BookingRead], Admin, Now)));
    }

    [Fact]
    public void Install_LetsAnyStudioTakeAPublicApp()
    {
        var (developer, app) = Published();
        app.Approve(app.SubmitForReview(developer, [AppScope.BookingRead], Now), new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid()), "ok", Now);
        app.Deprecate(1, Now);
        app.SetVisibility(AppVisibility.Public, Now);

        var installation = TenantAppInstallation.Install(Studio, app, developer, false, 2, [AppScope.BookingRead], Admin, Now);

        Assert.True(installation.IsLive);
    }

    [Fact]
    public void Install_RefusesAScopeTheVersionNeverDeclared()
    {
        var (developer, app) = Published();

        Assert.Equal("developer_platform.consent_invalid", Refusal(() =>
            TenantAppInstallation.Install(Studio, app, developer, true, 1, [AppScope.LeasingRead], Admin, Now)));
    }

    [Fact]
    public void Install_RefusesASuspendedDeveloper()
    {
        var (developer, app) = Published();
        developer.SuspendSelf(Now);

        Assert.Equal("developer_platform.account_suspended", Refusal(() => Installed(developer, app)));
    }

    [Fact]
    public void WiderScopes_ArriveOnlyWithANewVersionAndANewConsent()
    {
        var (developer, app) = Published();
        var installation = Installed(developer, app);
        var next = app.PublishSelfService(developer, [AppScope.BookingRead, AppScope.LeasingRead], Now);
        Assert.Equal("developer_platform.consent_invalid", Refusal(() =>
            installation.GrantScopeConsent(app, developer, true, 1, [AppScope.ShopRead], Admin, Now)));

        installation.GrantScopeConsent(app, developer, true, next, [AppScope.BookingRead, AppScope.LeasingRead], Admin, Now);

        Assert.Equal([AppScope.BookingRead, AppScope.LeasingRead], installation.Scopes);
        Assert.Equal(next, installation.VersionNumber);
    }

    [Fact]
    public void ARevokedInstallation_StaysRevoked()
    {
        var (developer, app) = Published();
        var installation = Installed(developer, app);

        installation.Uninstall(Admin, Now);
        installation.ForceRevoke(Now.AddHours(1));

        Assert.Equal(AppRevocationKind.Uninstalled, installation.RevocationKind);
        Assert.Equal(Now, installation.RevokedAt);
        Assert.Equal("developer_platform.installation_revoked", Refusal(() =>
            installation.GrantScopeConsent(app, developer, true, 2, [AppScope.BookingRead], Admin, Now)));
    }
}
