// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class DevicePushTokenTests
{
    private static readonly PlatformActorId Person = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Register_KeepsThePersonTheSessionTheProviderAndTheToken()
    {
        var session = Guid.NewGuid();

        var token = DevicePushToken.Register(Person, session, DevicePushTokenProvider.Fcm, "fcm-1", Now);

        Assert.Equal(Person, token.ActorId);
        Assert.Equal(session, token.DeviceSessionId);
        Assert.Equal(DevicePushTokenProvider.Fcm, token.Provider);
        Assert.Equal("fcm-1", token.Token);
        Assert.Equal(Now, token.CreatedAtUtc);
        Assert.Equal(Now, token.UpdatedAtUtc);
        Assert.NotEqual(Guid.Empty, token.Id.Value);
    }

    [Fact]
    public void Replace_RewritesTheOneRow_AndKeepsWhenItWasFirstMade()
    {
        var token = DevicePushToken.Register(Person, Guid.NewGuid(), DevicePushTokenProvider.Fcm, "fcm-1", Now);
        var id = token.Id;

        token.Replace(DevicePushTokenProvider.Apns, "apns-2", Now.AddDays(3));

        Assert.Equal(id, token.Id);
        Assert.Equal(DevicePushTokenProvider.Apns, token.Provider);
        Assert.Equal("apns-2", token.Token);
        Assert.Equal(Now, token.CreatedAtUtc);
        Assert.Equal(Now.AddDays(3), token.UpdatedAtUtc);
    }

    [Fact]
    public void Register_WithoutAPerson_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DevicePushToken.Register(default, Guid.NewGuid(), DevicePushTokenProvider.Fcm, "t", Now));
    }

    [Fact]
    public void Register_WithoutASession_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DevicePushToken.Register(Person, Guid.Empty, DevicePushTokenProvider.Fcm, "t", Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankToken_IsRefused_OnRegisterAndOnReplace(string blank)
    {
        Assert.Throws<ArgumentException>(() =>
            DevicePushToken.Register(Person, Guid.NewGuid(), DevicePushTokenProvider.Fcm, blank, Now));
        var token = DevicePushToken.Register(Person, Guid.NewGuid(), DevicePushTokenProvider.Fcm, "ok", Now);
        Assert.Throws<ArgumentException>(() => token.Replace(DevicePushTokenProvider.Fcm, blank, Now));

        Assert.Equal("ok", token.Token);
    }

    [Fact]
    public void ATokenOverTheWidth_IsRefused_AndOneAtTheWidthIsKept()
    {
        var atWidth = new string('a', DevicePushToken.TokenMaxLength);

        var kept = DevicePushToken.Register(Person, Guid.NewGuid(), DevicePushTokenProvider.Fcm, atWidth, Now);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DevicePushToken.Register(Person, Guid.NewGuid(), DevicePushTokenProvider.Fcm, atWidth + "a", Now));

        Assert.Equal(atWidth, kept.Token);
    }

    [Fact]
    public void AProviderThatIsNotOneOfTheTwo_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DevicePushToken.Register(Person, Guid.NewGuid(), (DevicePushTokenProvider)99, "t", Now));
    }

    [Fact]
    public void TheProviders_AreNumberedAsTheyWereFirstWritten()
    {
        Assert.Equal(0, (int)DevicePushTokenProvider.Fcm);
        Assert.Equal(1, (int)DevicePushTokenProvider.Apns);
    }
}
