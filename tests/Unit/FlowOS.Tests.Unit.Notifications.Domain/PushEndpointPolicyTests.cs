// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class PushEndpointPolicyTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("0f1c2d3e-4a5b-4c6d-8e7f-90a1b2c3d4e5"));
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.255.255.254")]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.255")]
    [InlineData("0.0.0.0")]
    [InlineData("0.1.2.3")]
    [InlineData("224.0.0.1")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("198.18.0.1")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("ff02::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:10.0.0.5")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("2002:0a00:0001::1")]
    [InlineData("2001:db8::1")]
    [InlineData("2001::1")]
    public void IsPublicAddress_RefusesNonPublicRanges(string address)
        => Assert.False(PushEndpointPolicy.IsPublicAddress(IPAddress.Parse(address)));

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.1")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.1")]
    [InlineData("169.253.1.1")]
    [InlineData("142.250.74.74")]
    [InlineData("2a00:1450:4001:81b::200e")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("::ffff:8.8.8.8")]
    public void IsPublicAddress_AcceptsPublicAddresses(string address)
        => Assert.True(PushEndpointPolicy.IsPublicAddress(IPAddress.Parse(address)));

    [Theory]
    [InlineData("https://[::1]/hook")]
    [InlineData("https://[fe80::1]/hook")]
    [InlineData("https://[::ffff:10.0.0.5]/hook")]
    [InlineData("https://192.168.0.10/x")]
    [InlineData("https://172.16.0.1/x")]
    [InlineData("https://100.64.0.1/x")]
    [InlineData("https://0.0.0.0/x")]
    [InlineData("https://localhost./hook")]
    [InlineData("https://LOCALHOST/hook")]
    [InlineData("https://api.localhost/hook")]
    [InlineData("https://printer.local/hook")]
    [InlineData("https://db.internal/hook")]
    [InlineData("https://intranet/hook")]
    [InlineData("https://2130706433/hook")]
    [InlineData("https://0x7f.1/hook")]
    [InlineData("https://user:pass@push.example/ep")]
    [InlineData("HTTP://push.example/ep")]
    [InlineData("//push.example/ep")]
    [InlineData("")]
    public void IsAcceptableEndpoint_RefusesWhatIsNotAnHttpsUrlOfAPublicHost(string endpoint)
        => Assert.False(PushEndpointPolicy.IsAcceptableEndpoint(endpoint));

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc123")]
    [InlineData("https://web.push.apple.com/QGxT")]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=abc")]
    [InlineData("https://8.8.8.8/ep")]
    [InlineData("https://[2606:4700:4700::1111]/ep")]
    [InlineData("https://push.example:8443/ep")]
    public void IsAcceptableEndpoint_AcceptsAnHttpsUrlOfAPublicHost(string endpoint)
        => Assert.True(PushEndpointPolicy.IsAcceptableEndpoint(endpoint));

    [Theory]
    [InlineData("https://169.254.169.254/latest/meta-data/")]
    [InlineData("https://localhost/hook")]
    public void Register_RefusesWithTheRegisteredKey(string endpoint)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            PushSubscription.Register(Actor, endpoint, "p256dh-key", "auth-secret", null, Now));

        Assert.Equal("push_subscription.endpoint_invalid", ex.Message);
    }

    [Fact]
    public void Refresh_StillAcceptsKeyRotationOnTheStoredEndpoint()
    {
        var subscription = PushSubscription.Register(Actor, "https://push.example/ep-A", "k1", "a1", null, Now);

        subscription.Refresh("k2", "a2", "iPhone", Now.AddHours(1));

        Assert.Equal("k2", subscription.P256dh);
        Assert.Equal("https://push.example/ep-A", subscription.Endpoint);
    }
}
