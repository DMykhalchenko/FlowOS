// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Xunit;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Domain;

public class AccessTests
{
    private const string Redirect = "https://app.example.com/callback";
    private const string Verifier = "a-verifier-that-is-long-enough-for-the-test-0123456789";

    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    private readonly DeveloperAccount _developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Dev", Now);
    private readonly AppRegistration _app;
    private readonly TenantAppInstallation _installation;

    public AccessTests()
    {
        _app = AppRegistration.Register(_developer, "App", Now);
        _app.PublishSelfService(_developer, [AppScope.BookingRead], Now);
        _app.SetRedirectUri(_developer, Redirect, Now);
        _installation = TenantAppInstallation.Install(
            new TenantId(Guid.NewGuid()), _app, _developer, true, 1, [AppScope.BookingRead], new PlatformActorId(Guid.NewGuid()), Now);
    }

    private (AuthorizationCode Code, string Value) Code() =>
        AuthorizationCode.Issue(_installation, _app, Redirect, OpaqueSecret.ChallengeOf(Verifier), Now);

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void ASecret_IsKeptAsAHashOnly_AndAtMostTwoAreActive()
    {
        var (first, value) = _app.IssueSecret(_developer, Now);
        _app.IssueSecret(_developer, Now);

        Assert.StartsWith(OpaqueSecret.ClientSecretPrefix, value, StringComparison.Ordinal);
        Assert.DoesNotContain(_app.Secrets, s => s.Hash == value);
        Assert.True(_app.AcceptsSecret(value));
        Assert.Equal("developer_platform.client_secret_limit", Refusal(() => _app.IssueSecret(_developer, Now)));

        _app.RetireSecret(_developer, first, Now);

        Assert.False(_app.AcceptsSecret(value));
        _app.IssueSecret(_developer, Now);
    }

    [Theory]
    [InlineData("http://app.example.com/callback")]
    [InlineData("https://app.example.com/callback#part")]
    [InlineData("/callback")]
    public void TheRedirectAddress_IsAnAbsoluteHttpsOne(string url) =>
        Assert.Equal("developer_platform.redirect_uri_invalid", Refusal(() => _app.SetRedirectUri(_developer, url, Now)));

    [Fact]
    public void ACode_IsRedeemedOnce_WithTheVerifier()
    {
        var (code, value) = Code();

        Assert.Equal(OpaqueSecret.HashOf(value), code.Hash);
        code.Redeem(_app.Id, Redirect, Verifier, Now.AddSeconds(59));

        Assert.Equal("developer_platform.grant_invalid", Refusal(() => code.Redeem(_app.Id, Redirect, Verifier, Now.AddSeconds(59))));
    }

    [Theory]
    [InlineData(Redirect, "another-verifier", 1)]
    [InlineData("https://app.example.com/other", Verifier, 1)]
    [InlineData(Redirect, Verifier, 60)]
    public void ACode_IsRefused_OnAWrongVerifierAddressOrTime(string redirect, string verifier, int seconds)
    {
        var (code, _) = Code();

        Assert.Equal("developer_platform.grant_invalid", Refusal(() => code.Redeem(_app.Id, redirect, verifier, Now.AddSeconds(seconds))));
        Assert.Null(code.UsedAt);
    }

    [Fact]
    public void Tokens_LiveAnHourAndThirtyDays()
    {
        var family = Guid.NewGuid();

        var (access, accessValue) = ApiToken.Issue(_installation, ApiTokenKind.Access, family, Now);
        var (refresh, _) = ApiToken.Issue(_installation, ApiTokenKind.Refresh, family, Now);

        Assert.StartsWith(OpaqueSecret.AccessPrefix, accessValue, StringComparison.Ordinal);
        Assert.True(access.IsUsableAt(Now.AddMinutes(59)));
        Assert.False(access.IsUsableAt(Now.AddHours(1)));
        Assert.True(refresh.IsUsableAt(Now.AddDays(29)));
        Assert.False(refresh.IsUsableAt(Now.AddDays(30)));
    }

    [Fact]
    public void ARefreshToken_UsedTwice_IsReportedAsStolen()
    {
        var (refresh, _) = ApiToken.Issue(_installation, ApiTokenKind.Refresh, Guid.NewGuid(), Now);

        Assert.True(refresh.TryRotate(_app.Id, Now));
        Assert.Empty(refresh.DomainEvents);
        Assert.False(refresh.TryRotate(_app.Id, Now));

        Assert.IsType<ApiRefreshTokenReused>(Assert.Single(refresh.DomainEvents));
    }

    [Fact]
    public void ARevokedInstallation_GetsNoCodeAndNoToken()
    {
        _installation.ForceRevoke(Now);

        Assert.Equal("developer_platform.installation_revoked", Refusal(() => Code()));
        Assert.Equal("developer_platform.installation_revoked",
            Refusal(() => ApiToken.Issue(_installation, ApiTokenKind.Access, Guid.NewGuid(), Now)));
    }
}
