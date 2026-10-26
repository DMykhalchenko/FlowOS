// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using WebPush;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Infrastructure.WebPush;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

// #8653 — the connection-time half of the push endpoint check: the address is validated where it is used, so a public NAME that resolves to a
// private address (DNS rebinding) never gets a socket.
public sealed class PushConnectionGuardTests
{
    private sealed class Connections
    {
        public List<(IPAddress Address, int Port)> Made { get; } = [];

        public ValueTask<Stream> ConnectAsync(IPAddress address, int port, CancellationToken ct)
        {
            Made.Add((address, port));
            return ValueTask.FromResult<Stream>(new MemoryStream());
        }
    }

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("169.254.169.254")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:10.0.0.5")]
    public async Task ConnectAsync_RefusesAPublicNameThatResolvesToANonPublicAddress(string resolved)
    {
        var connections = new Connections();
        var guard = new PushConnectionGuard((_, _) => Task.FromResult(new[] { IPAddress.Parse(resolved) }), connections.ConnectAsync);

        await Assert.ThrowsAsync<PushEndpointRefusedException>(async () => await guard.ConnectAsync("push.example", 443, CancellationToken.None));

        Assert.Empty(connections.Made);
    }

    [Fact]
    public async Task ConnectAsync_RefusesAHostWhenAnyAnswerIsNonPublic()
    {
        var connections = new Connections();
        var guard = new PushConnectionGuard(
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("10.0.0.5") }), connections.ConnectAsync);

        await Assert.ThrowsAsync<PushEndpointRefusedException>(async () => await guard.ConnectAsync("push.example", 443, CancellationToken.None));

        Assert.Empty(connections.Made);
    }

    [Fact]
    public async Task ConnectAsync_RefusesAnIpLiteralWithoutResolvingIt()
    {
        var resolved = false;
        var connections = new Connections();
        var guard = new PushConnectionGuard((_, _) => { resolved = true; return Task.FromResult(Array.Empty<IPAddress>()); }, connections.ConnectAsync);

        await Assert.ThrowsAsync<PushEndpointRefusedException>(async () => await guard.ConnectAsync("169.254.169.254", 443, CancellationToken.None));

        Assert.False(resolved);
        Assert.Empty(connections.Made);
    }

    [Fact]
    public async Task ConnectAsync_RefusesAHostThatResolvesToNothing()
    {
        var connections = new Connections();
        var guard = new PushConnectionGuard((_, _) => Task.FromResult(Array.Empty<IPAddress>()), connections.ConnectAsync);

        await Assert.ThrowsAsync<PushEndpointRefusedException>(async () => await guard.ConnectAsync("push.example", 443, CancellationToken.None));

        Assert.Empty(connections.Made);
    }

    [Fact]
    public async Task ConnectAsync_ConnectsToTheValidatedAddress_Control()
    {
        var connections = new Connections();
        var guard = new PushConnectionGuard((_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }), connections.ConnectAsync);

        await guard.ConnectAsync("push.example", 8443, CancellationToken.None);

        Assert.Equal((IPAddress.Parse("8.8.8.8"), 8443), Assert.Single(connections.Made));
    }

    [Fact]
    public async Task SendAsync_MapsAConnectionRefusalToGone()
    {
        var handler = new ThrowingHandler(new HttpRequestException("connect failed", new PushEndpointRefusedException("push.example")));
        var sender = CreateSender(handler);

        var outcome = await sender.SendAsync(TargetFor("https://push.example/ep-A"), Payload, CancellationToken.None);

        Assert.Equal(WebPushOutcome.Gone, outcome);
    }

    [Fact]
    public async Task SendAsync_StillRetriesAnOrdinaryNetworkFailure_Control()
    {
        var handler = new ThrowingHandler(new HttpRequestException("timeout"));
        var sender = CreateSender(handler);

        await Assert.ThrowsAsync<HttpRequestException>(async () =>
            await sender.SendAsync(TargetFor("https://push.example/ep-A"), Payload, CancellationToken.None));
    }

    [Fact]
    public void AddWebPushChannel_BuildsTheClientOnAGuardedHandlerWithoutRedirectsOrProxy()
    {
        using var handler = WebPushChannelServiceCollectionExtensions.CreateHandler(new PushConnectionGuard());

        Assert.NotNull(handler.ConnectCallback);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
    }

    private static readonly WebPushPayload Payload = new("Title", "Body", "/me/notifications", "tag-1");

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static WebPushTarget TargetFor(string endpoint)
    {
        using var device = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var q = device.ExportParameters(false).Q;
        var point = new byte[65];
        point[0] = 0x04;
        q.X!.CopyTo(point, 1);
        q.Y!.CopyTo(point, 33);
        return new WebPushTarget(endpoint, Base64Url(point), Base64Url(RandomNumberGenerator.GetBytes(16)));
    }

    private static VapidWebPushSender CreateSender(HttpMessageHandler handler)
    {
        var keys = VapidHelper.GenerateVapidKeys();
        var options = Options.Create(new WebPushOptions { Subject = "mailto:ops@flowos.in.ua", PublicKey = keys.PublicKey, PrivateKey = keys.PrivateKey });
        return new VapidWebPushSender(new WebPushClient(new HttpClient(handler)), options);
    }

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw exception;
    }
}
