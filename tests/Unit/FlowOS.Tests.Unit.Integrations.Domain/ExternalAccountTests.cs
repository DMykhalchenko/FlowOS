using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class ExternalAccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void Connect_WithValidArgs_CreatesConnectedAccount()
    {
        var account = ExternalAccount.Connect(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "google-user-123", "token-ref", "refresh-ref", Now.AddHours(1), UserId, Now);

        Assert.True(account.IsConnected);
        Assert.Equal(Tenant, account.TenantId);
        Assert.Equal("google-user-123", account.ExternalAccountReference);
        Assert.Equal("token-ref", account.AccessTokenRef);
    }

    [Fact]
    public void Connect_WithMismatchedCapability_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ExternalAccount.Connect(Tenant, ExternalProvider.Google, ExternalCapability.AdsConversion,
                "ref", "token", null, null, UserId, Now));
        Assert.Equal(IntegrationErrors.ProviderCapabilityMismatch, ex.Message);
    }

    [Fact]
    public void Disconnect_ClearsTokensAndIsConnected()
    {
        var account = ExternalAccount.Connect(Tenant, ExternalProvider.Meta, ExternalCapability.Messaging,
            "meta-123", "token", "refresh", null, UserId, Now);
        account.Disconnect(Now.AddMinutes(5));

        Assert.False(account.IsConnected);
        Assert.Equal(string.Empty, account.AccessTokenRef);
        Assert.Null(account.RefreshTokenRef);
    }

    [Fact]
    public void Disconnect_WhenAlreadyDisconnected_IsIdempotent()
    {
        var account = ExternalAccount.Connect(Tenant, ExternalProvider.Google, ExternalCapability.SocialLogin,
            "g-123", "t", null, null, UserId, Now);
        account.Disconnect(Now);
        account.Disconnect(Now.AddSeconds(1));

        Assert.False(account.IsConnected);
    }

    [Fact]
    public void RefreshToken_UpdatesTokenRef()
    {
        var account = ExternalAccount.Connect(Tenant, ExternalProvider.Google, ExternalCapability.SocialLogin,
            "g-123", "old-token", "old-refresh", Now.AddHours(1), UserId, Now);
        account.RefreshToken("new-token", "new-refresh", Now.AddHours(2), Now.AddMinutes(30));

        Assert.Equal("new-token", account.AccessTokenRef);
        Assert.Equal("new-refresh", account.RefreshTokenRef);
    }

    [Fact]
    public void RefreshToken_WhenDisconnected_Throws()
    {
        var account = ExternalAccount.Connect(Tenant, ExternalProvider.Meta, ExternalCapability.Messaging,
            "m-123", "token", null, null, UserId, Now);
        account.Disconnect(Now);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            account.RefreshToken("new", null, null, Now.AddMinutes(1)));
        Assert.Equal(IntegrationErrors.AccountNotConnected, ex.Message);
    }
}
