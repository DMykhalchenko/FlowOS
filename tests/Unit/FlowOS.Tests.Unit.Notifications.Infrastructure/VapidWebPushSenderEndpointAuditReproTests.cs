// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Security.Cryptography;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Infrastructure.WebPush;
using Microsoft.Extensions.Options;
using WebPush;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

// Regression guard, fixed by #8653 — reproduction from the Notifications audit (#8612, docs/audit/notifications-audit.md), AUD-NOTI-003, sender path.
// [Trait("KnownDefect", ...)] was written to fail before the fix and is never skipped or deleted; the un-tagged tests are controls that pass today.
//
// The sender is the last line before the network: a stored endpoint is turned into an HTTP request with no check of where it points.
// The HttpClient is a recording fake, so nothing here touches the network — what is measured is whether a request was ISSUED.
//
// Not covered at unit level: a public-looking HOST NAME that resolves to a private address (DNS rebinding). That needs a resolver seam
// the sender does not have; the proposed fix (validate the connected IP in a SocketsHttpHandler.ConnectCallback) is sketched in the issue.
public sealed class VapidWebPushSenderEndpointAuditReproTests
{
    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created));
        }
    }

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

    private static (VapidWebPushSender Sender, RecordingHandler Handler) NewSender()
    {
        var keys = VapidHelper.GenerateVapidKeys();
        var options = Options.Create(new WebPushOptions
        {
            Subject = "mailto:ops@flowos.in.ua",
            PublicKey = keys.PublicKey,
            PrivateKey = keys.PrivateKey,
        });
        var handler = new RecordingHandler();
        return (new VapidWebPushSender(new WebPushClient(new HttpClient(handler)), options), handler);
    }

    private static readonly WebPushPayload Payload = new("Title", "Body", "/me/notifications", "tag-1");

    [Theory]
    [Trait("KnownDefect", "AUD-NOTI-003")]
    [InlineData("http://push.example/ep-A")]
    [InlineData("https://169.254.169.254/latest/meta-data/")]
    [InlineData("https://127.0.0.1:8080/hook")]
    [InlineData("https://10.0.0.5/internal")]
    [InlineData("https://[::1]/hook")]
    public async Task SendAsync_DoesNotIssueARequestToAnEndpointThatIsNotAPublicHttpsPushService(string endpoint)
    {
        var (sender, handler) = NewSender();

        await sender.SendAsync(TargetFor(endpoint), Payload, CancellationToken.None);

        Assert.Empty(handler.Requests);
    }

    // Control: the harness works — a plausible push-service endpoint does issue exactly one request, so an empty
    // list above means "refused", not "the fake never saw anything".
    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc123")]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc123")]
    public async Task Control_SendAsync_IssuesOneRequestToAPublicHttpsPushService(string endpoint)
    {
        var (sender, handler) = NewSender();

        var outcome = await sender.SendAsync(TargetFor(endpoint), Payload, CancellationToken.None);

        Assert.Equal(WebPushOutcome.Sent, outcome);
        Assert.Equal(new Uri(endpoint), Assert.Single(handler.Requests));
    }
}
