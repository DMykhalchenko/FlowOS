// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// #5586 — message/send.json's OWN success codes are 800/801 (SUCCESS_MESSAGE_ACCEPTED/SENT), not the
/// generic cross-API 0. A check that only accepted 0 misread 9 of 10 real prod sends as refusals.
public sealed class TurboSmsSenderTests
{
    [Theory]
    [InlineData(0, "OK")]
    [InlineData(800, "SUCCESS_MESSAGE_ACCEPTED")]
    [InlineData(801, "SUCCESS_MESSAGE_SENT")]
    public async Task SendAsync_TreatsEveryDocumentedSuccessCodeAsSent(int responseCode, string responseStatus)
    {
        var sender = Sender(StubHandler.Returning(HttpStatusCode.OK,
            $$"""{"response_code": {{responseCode}}, "response_status": "{{responseStatus}}"}"""));

        var sent = await sender.SendAsync(new SmsMessage("+380671234567", "code"), CancellationToken.None);

        Assert.True(sent);
    }

    [Theory]
    [InlineData(202, "REQUIRED_MESSAGE_RECIPIENT")]
    [InlineData(802, "SUCCESS_MESSAGE_PARTIAL_ACCEPTED")]
    [InlineData(803, "SUCCESS_MESSAGE_PARTIAL_SENT")]
    public async Task SendAsync_TreatsAnythingElseAsNotSent(int responseCode, string responseStatus)
    {
        var sender = Sender(StubHandler.Returning(HttpStatusCode.OK,
            $$"""{"response_code": {{responseCode}}, "response_status": "{{responseStatus}}"}"""));

        var sent = await sender.SendAsync(new SmsMessage("+380671234567", "code"), CancellationToken.None);

        Assert.False(sent);
    }

    private static TurboSmsSender Sender(HttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri(TurboSmsOptions.DefaultBaseUrl) };
        var options = Options.Create(new TurboSmsOptions { ApiKey = "key", Sender = "FlowOS" });
        return new TurboSmsSender(httpClient, options, NullLogger<TurboSmsSender>.Instance);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public static StubHandler Returning(HttpStatusCode status, string body) =>
            new(_ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => respond(request);
    }
}
