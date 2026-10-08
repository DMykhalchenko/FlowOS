// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.Extensions.Logging;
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

    [Fact]
    public async Task SendAsync_LogsTheAcceptedOutcomeWithItsMessageId_AndNeverTheRecipientOrCode()
    {
        var logger = new CapturingLogger();
        var sender = Sender(StubHandler.Returning(HttpStatusCode.OK,
            """{"response_code": 0, "response_status": "OK", "response_result": [{"phone": "380671234567", "response_code": 0, "message_id": "mid-42", "response_status": "OK"}]}"""),
            logger);

        var sent = await sender.SendAsync(new SmsMessage("+380671234567", "code 918273"), CancellationToken.None);

        Assert.True(sent);
        var entry = Assert.Single(logger.Entries, e => e.Level == LogLevel.Information);
        Assert.Contains("mid-42", entry.Message);
        Assert.DoesNotContain("380671234567", entry.Message);
        Assert.DoesNotContain("918273", entry.Message);
    }

    [Fact]
    public async Task SendAsync_LogsNoAcceptedLine_WhenTheProviderRefuses()
    {
        var logger = new CapturingLogger();
        var sender = Sender(StubHandler.Returning(HttpStatusCode.OK,
            """{"response_code": 202, "response_status": "REQUIRED_MESSAGE_RECIPIENT"}"""), logger);

        await sender.SendAsync(new SmsMessage("+380671234567", "code"), CancellationToken.None);

        Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Information);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning);
    }

    private static TurboSmsSender Sender(HttpMessageHandler handler, ILogger<TurboSmsSender>? logger = null)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri(TurboSmsOptions.DefaultBaseUrl) };
        var options = Options.Create(new TurboSmsOptions { ApiKey = "key", Sender = "FlowOS" });
        return new TurboSmsSender(httpClient, options, logger ?? NullLogger<TurboSmsSender>.Instance);
    }

    private sealed class CapturingLogger : ILogger<TurboSmsSender>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public static StubHandler Returning(HttpStatusCode status, string body) =>
            new(_ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => respond(request);
    }
}
