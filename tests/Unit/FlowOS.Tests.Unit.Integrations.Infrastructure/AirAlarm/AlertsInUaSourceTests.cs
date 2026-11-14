// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure.AirAlarm;

public sealed class AlertsInUaSourceTests
{
    // Made up per run, not a literal: a fixed string shaped like a token is exactly what the secret scan is there to refuse.
    private static readonly string Token = "placeholder-" + Guid.NewGuid().ToString("N")[..12];
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private static (AlertsInUaSource Source, StubHttpMessageHandler Http, CapturingLogger Log) Build(
        Func<HttpRequestMessage, HttpResponseMessage> respond, string? token = null)
    {
        var http = new StubHttpMessageHandler(respond);
        var log = new CapturingLogger();
        var options = Options.Create(new AirAlarmOptions { AlertsInUa = new AlertsInUaOptions { BaseAddress = "https://alerts.example.test", Token = token ?? Token } });
        return (new AlertsInUaSource(new Factory(http), options, new FixedClock(Now), log), http, log);
    }

    private static HttpResponseMessage Ok(string body, DateTimeOffset? lastModified = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        response.Content.Headers.LastModified = lastModified;
        return response;
    }

    [Fact]
    public async Task ARead_SendsTheTokenAsABearerHeader_AndNeverInTheUrl()
    {
        var (source, http, _) = Build(_ => Ok("NRN"));

        await source.ReadAsync(default);

        var request = Assert.Single(http.Requests);
        Assert.Equal(("Bearer", Token), (request.Headers.Authorization!.Scheme, request.Headers.Authorization.Parameter));
        Assert.Equal("/v2/iot/active_air_raid_alerts.json", request.RequestUri!.AbsolutePath);
        Assert.DoesNotContain(Token, request.RequestUri.ToString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, request.RequestUri.Query);
    }

    [Fact]
    public async Task AnAnswer_BecomesASnapshotOfTheProviderAtTheProvidersOwnTime()
    {
        var modified = Now.AddMinutes(-3);
        var (source, _, _) = Build(_ => Ok("NRY", modified));

        var result = await source.ReadAsync(default);

        Assert.Equal(AlarmReadOutcome.Snapshot, result.Outcome);
        Assert.Equal("alerts.in.ua", result.Snapshot!.Provider);
        Assert.Equal(modified, result.Snapshot.ObservedAtUtc);
        Assert.Equal(AlarmLevel.Red, result.Snapshot.Levels["1"]);
        Assert.Equal(AlarmLevel.Yellow, result.Snapshot.Levels["2"]);
    }

    [Fact]
    public async Task WithoutALastModified_TheTimeIsWhenFlowOSRead()
    {
        var (source, _, _) = Build(_ => Ok("NRN"));

        var result = await source.ReadAsync(default);

        Assert.Equal(Now, result.Snapshot!.ObservedAtUtc);
    }

    [Fact]
    public async Task TheSecondRead_AsksIfModifiedSince_AndANotModifiedIsUnchanged_NotFailed()
    {
        var modified = new DateTimeOffset(2026, 11, 14, 11, 59, 0, TimeSpan.Zero);
        var calls = 0;
        var (source, http, _) = Build(r => ++calls == 1 ? Ok("NRN", modified) : new HttpResponseMessage(HttpStatusCode.NotModified));

        var first = await source.ReadAsync(default);
        var second = await source.ReadAsync(default);

        Assert.Null(http.Requests[0].Headers.IfModifiedSince);
        Assert.Equal(modified, http.Requests[1].Headers.IfModifiedSince);
        Assert.Equal(AlarmReadOutcome.Snapshot, first.Outcome);
        Assert.Equal(AlarmReadOutcome.Unchanged, second.Outcome);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task AProviderThatRefusesOrFails_IsAFailedRead_NeverAnEmptySnapshot(HttpStatusCode status)
    {
        var (source, _, _) = Build(_ => new HttpResponseMessage(status) { Content = new StringContent("{\"message\":\"no\"}") });

        var result = await source.ReadAsync(default);

        Assert.Equal(AlarmReadOutcome.Failed, result.Outcome);
        Assert.Null(result.Snapshot);
    }

    [Fact]
    public async Task ABodyThatIsNotARegionString_IsAFailedRead()
    {
        var (source, _, _) = Build(_ => Ok("<html>maintenance</html>"));

        Assert.Equal(AlarmReadOutcome.Failed, (await source.ReadAsync(default)).Outcome);
    }

    [Fact]
    public async Task AnUnreachableProvider_IsAFailedRead()
    {
        var (source, _, _) = Build(_ => throw new HttpRequestException("connection refused"));

        Assert.Equal(AlarmReadOutcome.Failed, (await source.ReadAsync(default)).Outcome);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task WithNoToken_NothingIsAsked_AndTheMissingTokenIsReportedOnce(string token)
    {
        var (source, http, log) = Build(_ => Ok("NRN"), token);

        var first = await source.ReadAsync(default);
        await source.ReadAsync(default);
        await source.ReadAsync(default);

        Assert.Equal(AlarmReadOutcome.Failed, first.Outcome);
        Assert.Empty(http.Requests);
        Assert.Single(log.Messages, m => m.Contains("token is not configured", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheTokenIsNeverWrittenToALog_OnAnyOutcome()
    {
        var calls = 0;
        var (source, _, log) = Build(r => (++calls % 4) switch
        {
            0 => throw new HttpRequestException($"failed with Authorization: Bearer {Token}"),
            1 => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            2 => Ok("not a region string"),
            _ => Ok("NRN"),
        });

        for (var i = 0; i < 8; i++)
            await source.ReadAsync(default);

        Assert.NotEmpty(log.Messages);
        Assert.DoesNotContain(log.Messages, m => m.Contains(Token, StringComparison.Ordinal));
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CapturingLogger : ILogger<AlertsInUaSource>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
            if (exception is not null)
                Messages.Add(exception.ToString());
        }
    }
}
