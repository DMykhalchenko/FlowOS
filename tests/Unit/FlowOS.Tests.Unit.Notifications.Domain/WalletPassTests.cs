// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class WalletPassTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Issue_GivesEachPassItsOwnSerialAndToken()
    {
        var first = WalletPass.Issue(Guid.NewGuid(), Now);
        var second = WalletPass.Issue(Guid.NewGuid(), Now);

        Assert.NotEqual(first.Serial, second.Serial);
        Assert.NotEqual(first.AuthToken, second.AuthToken);
        Assert.Equal(WalletPass.AuthTokenMaxLength, first.AuthToken.Length);
        Assert.Equal(Now, first.ChangedAtUtc);
    }

    [Fact]
    public void Issue_WithoutABooking_IsRefused() => Assert.Throws<ArgumentException>(() => WalletPass.Issue(Guid.Empty, Now));

    [Fact]
    public void Accepts_OnlyItsOwnToken()
    {
        var pass = WalletPass.Issue(Guid.NewGuid(), Now);

        Assert.True(pass.Accepts(pass.AuthToken));
        Assert.False(pass.Accepts(WalletPass.Issue(Guid.NewGuid(), Now).AuthToken));
        Assert.False(pass.Accepts(""));
    }

    [Fact]
    public void RegisterDevice_Twice_KeepsOneDeviceWithTheNewToken()
    {
        var pass = WalletPass.Issue(Guid.NewGuid(), Now);

        pass.RegisterDevice("device-1", "token-1", Now);
        pass.RegisterDevice("device-1", "token-2", Now.AddMinutes(1));

        var device = Assert.Single(pass.Devices);
        Assert.Equal("token-2", device.PushToken);
        Assert.Equal(Now.AddMinutes(1), device.RegisteredAtUtc);
    }

    [Theory]
    [InlineData("", "token")]
    [InlineData("device", " ")]
    public void RegisterDevice_WithoutAnIdentifierOrToken_IsRefused(string device, string token)
    {
        var pass = WalletPass.Issue(Guid.NewGuid(), Now);

        var error = Assert.Throws<InvalidOperationException>(() => pass.RegisterDevice(device, token, Now));

        Assert.Equal("wallet_pass.device_invalid", error.Message);
    }

    [Fact]
    public void UnregisterDevice_RemovesOnlyThatDevice()
    {
        var pass = WalletPass.Issue(Guid.NewGuid(), Now);
        pass.RegisterDevice("device-1", "token-1", Now);
        pass.RegisterDevice("device-2", "token-2", Now);

        pass.UnregisterDevice("device-1");

        Assert.Equal("device-2", Assert.Single(pass.Devices).DeviceLibraryId);
    }

    [Fact]
    public void MarkChanged_NeverMovesBack()
    {
        var pass = WalletPass.Issue(Guid.NewGuid(), Now);

        pass.MarkChanged(Now.AddHours(1));
        pass.MarkChanged(Now.AddMinutes(1));

        Assert.Equal(Now.AddHours(1), pass.ChangedAtUtc);
    }
}
