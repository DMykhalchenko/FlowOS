using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Domain;

// Meta v2 L1 (#10243) — a teacher's own Instagram, confirmed through Instagram Login; person-owned, no tenant.
public sealed class PractitionerInstagramConnectionTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Connect_KeepsTheConfirmedAccount_AndRaisesConnected()
    {
        var connection = PractitionerInstagramConnection.Connect(Actor, "17841400000000001", "olena.koval", "Media_Creator", Now);

        Assert.Equal(Actor, connection.ActorId);
        Assert.Equal("17841400000000001", connection.InstagramUserId);
        Assert.Equal("olena.koval", connection.Username);
        Assert.Equal("Media_Creator", connection.AccountType);
        Assert.True(connection.IsConnected);
        Assert.Equal(Now, connection.ConnectedAtUtc);
        Assert.IsType<PractitionerInstagramConnected>(Assert.Single(connection.DomainEvents));
    }

    [Fact]
    public void Connect_StoresTheHandleWithoutTheAtSign()
    {
        Assert.Equal("olena.koval", PractitionerInstagramConnection.Connect(Actor, "1", " @olena.koval ", null, Now).Username);
    }

    [Theory]
    [InlineData("", "olena", "messenger.instagram.user_id_invalid")]
    [InlineData("1", "", "messenger.instagram.username_invalid")]
    [InlineData("1", "@", "messenger.instagram.username_invalid")]
    public void Connect_RefusesAnEmptyIdOrHandle(string userId, string username, string key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerInstagramConnection.Connect(Actor, userId, username, null, Now));
        Assert.Equal(key, ex.Message);
    }

    [Fact]
    public void Connect_RefusesAHandleWiderThanItsColumn()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerInstagramConnection.Connect(
            Actor, "1", new string('a', PractitionerInstagramConnection.UsernameMaxLength + 1), null, Now));
        Assert.Equal("messenger.instagram.username_invalid", ex.Message);
    }

    [Fact]
    public void Disconnect_ThenReconnect_RestoresAConnectedRowWithTheNewAccount()
    {
        var connection = PractitionerInstagramConnection.Connect(Actor, "1", "old", null, Now);
        connection.ClearDomainEvents();

        connection.Disconnect(Now.AddDays(1));
        Assert.False(connection.IsConnected);
        Assert.Equal(Now.AddDays(1), connection.DisconnectedAtUtc);
        Assert.Empty(connection.InstagramUserId);
        Assert.Empty(connection.Username);
        Assert.Null(connection.AccountType);
        Assert.IsType<PractitionerInstagramDisconnected>(Assert.Single(connection.DomainEvents));

        connection.Reconnect("2", "new", "Business", Now.AddDays(2));
        Assert.True(connection.IsConnected);
        Assert.Equal("2", connection.InstagramUserId);
        Assert.Equal("new", connection.Username);
        Assert.Null(connection.DisconnectedAtUtc);
    }

    [Fact]
    public void Disconnect_IsIdempotent()
    {
        var connection = PractitionerInstagramConnection.Connect(Actor, "1", "a", null, Now);
        connection.Disconnect(Now.AddDays(1));
        connection.ClearDomainEvents();

        connection.Disconnect(Now.AddDays(2));

        Assert.Empty(connection.DomainEvents);
        Assert.Equal(Now.AddDays(1), connection.DisconnectedAtUtc);
    }
}
