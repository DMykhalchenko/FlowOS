// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class ZoomConnectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private static ZoomConnection Connected(ZoomPlan plan = ZoomPlan.Licensed)
    {
        var connection = ZoomConnection.Create(PlatformActorId.New(), Now);
        connection.Connect("zoom-user", plan, "enc-access", "enc-refresh", Now.AddHours(1), Now);
        return connection;
    }

    [Fact]
    public void Create_StartsDisconnected_AndBelongsToAPersonNotATenant()
    {
        var actor = PlatformActorId.New();

        var connection = ZoomConnection.Create(actor, Now);

        Assert.Equal(ZoomConnectionStatus.Disconnected, connection.Status);
        Assert.Equal(actor, connection.ActorId);
        Assert.IsAssignableFrom<IPlatformOwned>(connection);
        Assert.Null(connection.AccessTokenRef);
    }

    [Fact]
    public void Connect_StoresPlanAndCredentialAndRaisesEventWithoutTokens()
    {
        var connection = Connected(ZoomPlan.Basic);

        Assert.True(connection.IsConnected);
        Assert.Equal(ZoomPlan.Basic, connection.Plan);
        Assert.Equal("enc-access", connection.AccessTokenRef);
        var raised = Assert.IsType<ZoomConnected>(Assert.Single(connection.DomainEvents));
        Assert.Equal(ZoomPlan.Basic, raised.Plan);
        Assert.DoesNotContain(typeof(ZoomConnected).GetProperties(), p => p.Name.Contains("Token", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", "a", "r")]
    [InlineData("u", "", "r")]
    [InlineData("u", "a", " ")]
    public void Connect_RefusesMissingPieces(string user, string access, string refresh)
    {
        var connection = ZoomConnection.Create(PlatformActorId.New(), Now);

        Assert.Throws<InvalidOperationException>(() => connection.Connect(user, ZoomPlan.Licensed, access, refresh, Now.AddHours(1), Now));
    }

    [Fact]
    public void Disconnect_DeletesTheTokens_AndIsIdempotent()
    {
        var connection = Connected();
        connection.ClearDomainEvents();

        connection.Disconnect(Now.AddMinutes(1));
        connection.Disconnect(Now.AddMinutes(2));

        Assert.Equal(ZoomConnectionStatus.Disconnected, connection.Status);
        Assert.Null(connection.AccessTokenRef);
        Assert.Null(connection.RefreshTokenRef);
        Assert.Null(connection.AccessTokenExpiresAt);
        Assert.IsType<ZoomDisconnected>(Assert.Single(connection.DomainEvents));
    }

    [Fact]
    public void Revoke_DeletesTheTokens_AndOnlyFromConnected()
    {
        var connection = Connected();

        connection.Revoke(Now.AddMinutes(1));
        connection.Revoke(Now.AddMinutes(2));

        Assert.Equal(ZoomConnectionStatus.Revoked, connection.Status);
        Assert.Null(connection.RefreshTokenRef);
        Assert.Single(connection.DomainEvents, e => e is ZoomConnectionRevoked);
    }

    [Fact]
    public void Connect_AfterRevocation_ConnectsAgain()
    {
        var connection = Connected();
        connection.Revoke(Now.AddMinutes(1));

        connection.Connect("zoom-user-2", ZoomPlan.Basic, "a2", "r2", Now.AddHours(2), Now.AddMinutes(5));

        Assert.True(connection.IsConnected);
        Assert.Equal("zoom-user-2", connection.ZoomUserId);
        Assert.Equal(ZoomPlan.Basic, connection.Plan);
    }

    [Fact]
    public void RotateCredential_ReplacesBothTokens_AndRefusesWhenNotConnected()
    {
        var connection = Connected();

        connection.RotateCredential("a2", "r2", Now.AddHours(3), Now.AddHours(1));

        Assert.Equal("a2", connection.AccessTokenRef);
        Assert.Equal("r2", connection.RefreshTokenRef);

        connection.Disconnect(Now.AddHours(2));
        Assert.Throws<InvalidOperationException>(() => connection.RotateCredential("a3", "r3", Now.AddHours(4), Now.AddHours(3)));
    }

    [Fact]
    public void UpdatePlan_ChangesThePlan_OnlyWhileConnected()
    {
        var connection = Connected(ZoomPlan.Basic);

        connection.UpdatePlan(ZoomPlan.Licensed, Now.AddDays(1));
        Assert.Equal(ZoomPlan.Licensed, connection.Plan);

        connection.Disconnect(Now.AddDays(2));
        Assert.Throws<InvalidOperationException>(() => connection.UpdatePlan(ZoomPlan.Basic, Now.AddDays(3)));
    }
}
