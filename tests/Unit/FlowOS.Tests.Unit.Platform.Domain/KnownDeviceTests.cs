using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #12717 / DEC-337 item 5 — a device is known by the hash of a random id, and forgotten 90 days after it was last seen.
public sealed class KnownDeviceTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private static KnownDevice Registered(string label = "Chrome · Windows")
        => KnownDevice.Register(PlatformActorId.New(), "device-id-1", label, SignInWay.Phone, At);

    [Fact]
    public void Register_StoresTheHashOfTheId_NeverTheIdItself()
    {
        var device = Registered();

        Assert.Equal(KnownDevice.HashOf("device-id-1"), device.DeviceHash);
        Assert.NotEqual("device-id-1", device.DeviceHash);
        Assert.Equal(KnownDevice.DeviceHashLength, device.DeviceHash.Length);
        Assert.Equal(At, device.FirstSeenAt);
        Assert.Equal(At, device.LastSeenAt);
    }

    [Fact]
    public void HashOf_IsStable_AndDiffersPerId()
    {
        Assert.Equal(KnownDevice.HashOf("a"), KnownDevice.HashOf("a"));
        Assert.NotEqual(KnownDevice.HashOf("a"), KnownDevice.HashOf("b"));
    }

    [Fact]
    public void Register_WithABlankId_IsRefused()
        => Assert.Throws<ArgumentException>(() => KnownDevice.Register(PlatformActorId.New(), " ", "x", SignInWay.Phone, At));

    [Fact]
    public void Touch_MovesLastSeenOn_AndKeepsTheLatestLabelAndWay_ButNotFirstSeen()
    {
        var device = Registered();

        device.Touch("Firefox · Linux", SignInWay.Passkey, At.AddDays(3));

        Assert.Equal(At, device.FirstSeenAt);
        Assert.Equal(At.AddDays(3), device.LastSeenAt);
        Assert.Equal("Firefox · Linux", device.Label);
        Assert.Equal(SignInWay.Passkey, device.Way);
    }

    [Fact]
    public void Touch_WithAnEarlierMoment_DoesNotMoveLastSeenBack()
    {
        var device = Registered();

        device.Touch("Chrome · Windows", SignInWay.Phone, At.AddDays(-1));

        Assert.Equal(At, device.LastSeenAt);
    }

    [Fact]
    public void ALabelLongerThanTheLimit_IsCut()
        => Assert.Equal(KnownDevice.MaxLabelLength, Registered(new string('x', 500)).Label.Length);

    [Fact]
    public void IsExpired_IsFalseTheDayBefore_AndTrueExactlyNinetyDaysAfterLastSeen()
    {
        var device = Registered();

        Assert.False(device.IsExpired(At + KnownDevice.Retention - TimeSpan.FromSeconds(1)));
        Assert.True(device.IsExpired(At + KnownDevice.Retention));
    }

    [Fact]
    public void ARepeatSignIn_RestartsTheNinetyDays()
    {
        var device = Registered();
        device.Touch("Chrome · Windows", SignInWay.Phone, At.AddDays(60));

        Assert.False(device.IsExpired(At.AddDays(100)));
        Assert.True(device.IsExpired(At.AddDays(150)));
    }
}
