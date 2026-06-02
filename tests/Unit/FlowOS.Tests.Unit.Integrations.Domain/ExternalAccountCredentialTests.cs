using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class ExternalAccountCredentialTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private static ExternalAccount MakeConnected() =>
        ExternalAccount.Connect(Tenant, ExternalProvider.Google, ExternalCapability.CalendarSync,
            "g-user-123", "enc-access-token", "enc-refresh-token", Now.AddHours(1), Guid.NewGuid(), Now);

    [Fact]
    public void Connect_StartsAtCredentialVersionOne()
    {
        var account = MakeConnected();
        Assert.Equal(1, account.CredentialVersion);
    }

    [Fact]
    public void Connect_RaisesExternalCredentialStoredEvent()
    {
        var account = MakeConnected();
        Assert.Single(account.DomainEvents);
        Assert.IsType<ExternalCredentialStored>(account.DomainEvents.First());
    }

    [Fact]
    public void RefreshToken_IncrementsCredentialVersion()
    {
        var account = MakeConnected();
        account.RefreshToken("new-enc-token", null, Now.AddHours(2), Now);
        Assert.Equal(2, account.CredentialVersion);
    }

    [Fact]
    public void RefreshToken_RaisesExternalCredentialRotatedEvent()
    {
        var account = MakeConnected();
        account.RefreshToken("new-enc-token", null, Now.AddHours(2), Now);
        var rotated = account.DomainEvents.OfType<ExternalCredentialRotated>().Single();
        Assert.Equal(2, rotated.NewVersion);
    }

    [Fact]
    public void RefreshToken_MultipleRotationsIncrementVersionSequentially()
    {
        var account = MakeConnected();
        account.RefreshToken("token-v2", null, null, Now);
        account.RefreshToken("token-v3", null, null, Now);
        Assert.Equal(3, account.CredentialVersion);
    }

    [Fact]
    public void Revoke_SetsRevokedAtAndClearsTokens()
    {
        var account = MakeConnected();
        account.Revoke(Now);
        Assert.Equal(Now, account.RevokedAt);
        Assert.False(account.IsConnected);
        Assert.Equal(string.Empty, account.AccessTokenRef);
        Assert.Null(account.RefreshTokenRef);
    }

    [Fact]
    public void Revoke_RaisesExternalCredentialRevokedEvent()
    {
        var account = MakeConnected();
        account.Revoke(Now);
        Assert.Contains(account.DomainEvents, e => e is ExternalCredentialRevoked);
    }

    [Fact]
    public void Revoke_IsIdempotent()
    {
        var account = MakeConnected();
        account.Revoke(Now);
        var revokedAt = account.RevokedAt;
        account.Revoke(Now.AddMinutes(1));
        Assert.Equal(revokedAt, account.RevokedAt);
        Assert.Single(account.DomainEvents.OfType<ExternalCredentialRevoked>());
    }

    [Fact]
    public void Connect_RevokedAtIsNull()
    {
        var account = MakeConnected();
        Assert.Null(account.RevokedAt);
    }
}
