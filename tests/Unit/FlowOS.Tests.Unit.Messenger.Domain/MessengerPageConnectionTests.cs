using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.Events;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Domain;

public sealed class MessengerPageConnectionTests
{
    private static readonly TenantId TenantA = TenantId.New();
    private static readonly MetaPageId PageA = new("page-a");
    private static readonly DateTimeOffset Now = new(2026, 8, 6, 12, 0, 0, TimeSpan.Zero);

    private static MessengerPageConnection Connect(string token = "token-1") =>
        MessengerPageConnection.Connect(TenantA, PageA, MessengerSurface.Facebook, token, Now);

    [Fact]
    public void Connect_ProducesConnectedStateAndRaisesEvent()
    {
        var connection = Connect();

        Assert.Equal(MessengerPageConnectionStatus.Connected, connection.Status);
        Assert.Equal(Now, connection.ConnectedAtUtc);
        var evt = Assert.Single(connection.DomainEvents);
        Assert.IsType<MessengerPageConnected>(evt);
    }

    [Fact]
    public void MarkDegraded_FromConnected_TransitionsAndRecordsReason()
    {
        var connection = Connect();
        connection.ClearDomainEvents();
        var degradedAt = Now.AddHours(1);

        connection.MarkDegraded("meta_401", degradedAt);

        Assert.Equal(MessengerPageConnectionStatus.Degraded, connection.Status);
        Assert.Equal("meta_401", connection.DegradeReason);
        Assert.Equal(degradedAt, connection.DegradedSinceUtc);
        var evt = Assert.Single(connection.DomainEvents);
        Assert.IsType<MessengerPageDegraded>(evt);
    }

    [Fact]
    public void MarkDegraded_AlreadyDegraded_KeepsOriginalDegradedSinceTimestamp()
    {
        var connection = Connect();
        var firstDegradedAt = Now.AddHours(1);
        connection.MarkDegraded("meta_401", firstDegradedAt);

        connection.MarkDegraded("meta_429", Now.AddHours(2));

        Assert.Equal(firstDegradedAt, connection.DegradedSinceUtc);
        Assert.Equal("meta_429", connection.DegradeReason);
    }

    [Fact]
    public void MarkHealthy_FromDegraded_RestoresConnected()
    {
        var connection = Connect();
        connection.MarkDegraded("meta_401", Now.AddHours(1));

        connection.MarkHealthy(Now.AddHours(2));

        Assert.Equal(MessengerPageConnectionStatus.Connected, connection.Status);
        Assert.Null(connection.DegradedSinceUtc);
        Assert.Null(connection.DegradeReason);
    }

    [Fact]
    public void Disconnect_TransitionsAndRaisesEvent()
    {
        var connection = Connect();
        connection.ClearDomainEvents();

        connection.Disconnect(Now.AddDays(1));

        Assert.Equal(MessengerPageConnectionStatus.Disconnected, connection.Status);
        Assert.Empty(connection.PageAccessToken);
        var evt = Assert.Single(connection.DomainEvents);
        Assert.IsType<MessengerPageDisconnected>(evt);
    }

    [Fact]
    public void Disconnect_AlreadyDisconnected_IsIdempotent()
    {
        var connection = Connect();
        connection.Disconnect(Now.AddDays(1));
        connection.ClearDomainEvents();

        connection.Disconnect(Now.AddDays(2));

        Assert.Empty(connection.DomainEvents);
    }

    [Fact]
    public void MarkDegraded_AfterDisconnected_Throws()
    {
        var connection = Connect();
        connection.Disconnect(Now.AddDays(1));

        var ex = Assert.Throws<InvalidOperationException>(() => connection.MarkDegraded("late", Now.AddDays(2)));

        Assert.Equal("messenger.page_connection.already_disconnected", ex.Message);
    }

    [Fact]
    public void ConnectThenReconnect_CarriesThePageNameAndUsernameGiven()
    {
        var connection = MessengerPageConnection.Connect(
            TenantA, PageA, MessengerSurface.Instagram, "token-1", Now, "old_handle", "Old name");
        Assert.Equal("Old name", connection.PageName);

        connection.Reconnect("token-2", Now.AddDays(1), "new_handle", "New name");

        Assert.Equal("new_handle", connection.Username);
        Assert.Equal("New name", connection.PageName);
    }

    [Fact]
    public void Reconnect_AfterDisconnected_RestoresConnectedWithNewToken()
    {
        var connection = Connect("old-token");
        connection.Disconnect(Now.AddDays(1));
        connection.ClearDomainEvents();

        connection.Reconnect("new-token", Now.AddDays(2));

        Assert.Equal(MessengerPageConnectionStatus.Connected, connection.Status);
        Assert.Equal("new-token", connection.PageAccessToken);
        Assert.Null(connection.DisconnectedAtUtc);
        var evt = Assert.Single(connection.DomainEvents);
        Assert.IsType<MessengerPageConnected>(evt);
    }

    [Fact]
    public void CrossTenantIsolation_SamePageDifferentTenants_AreIndependent()
    {
        var connectionA = MessengerPageConnection.Connect(TenantA, PageA, MessengerSurface.Facebook, "token", Now);
        var otherTenant = TenantId.New();
        var connectionB = MessengerPageConnection.Connect(otherTenant, PageA, MessengerSurface.Facebook, "token", Now);

        Assert.NotEqual(connectionA.Id, connectionB.Id);
        Assert.NotEqual(connectionA.TenantId, connectionB.TenantId);
        Assert.Equal(connectionA.PageId, connectionB.PageId);
    }

    // Meta v2 L2 (#10243) — a connection made before Facebook Login for Business, or without its configuration, is a user-token grant.
    [Fact]
    public void Connect_WithoutAGrant_IsAUserTokenGrant()
    {
        Assert.Equal(MetaTokenGrant.User, Connect("token").TokenGrant);
    }

    [Fact]
    public void Reconnect_RecordsTheGrantOfTheNewToken_InBothDirections()
    {
        var connection = MessengerPageConnection.Connect(
            TenantA, PageA, MessengerSurface.Facebook, "token", Now, tokenGrant: MetaTokenGrant.BusinessSystemUser);
        Assert.Equal(MetaTokenGrant.BusinessSystemUser, connection.TokenGrant);

        connection.Reconnect("user-derived", Now.AddDays(1));
        Assert.Equal(MetaTokenGrant.User, connection.TokenGrant);

        connection.Reconnect("portfolio-derived", Now.AddDays(2), tokenGrant: MetaTokenGrant.BusinessSystemUser);
        Assert.Equal(MetaTokenGrant.BusinessSystemUser, connection.TokenGrant);
    }
}
