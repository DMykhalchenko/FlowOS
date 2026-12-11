// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-321 (#7585 layer 4) — the TurboSMS balance and the monobank check against stub HTTP: every answer becomes an outcome, the key goes
// only in its header, and no log line carries it («No key or secret is rendered or logged»).
public sealed class ProviderConnectionProbeTests
{
    private const string SmsKey = "sms-key-7f3a";
    private const string MonoToken = "mono-token-9c1e";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Balance_ReadsTheAmount_WithTheKeyAsBearer()
    {
        string? auth = null;
        var reader = SmsReader(new StubHandler(r =>
        {
            auth = r.Headers.Authorization?.ToString();
            Assert.Equal("/user/balance.json", r.RequestUri!.AbsolutePath);
            return Respond(HttpStatusCode.OK, """{"response_code": 0, "response_status": "OK", "response_result": {"balance": 812.37}}""");
        }), out _);

        var result = await reader.ReadAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.Equal(new ConnectionCheckResult(ConnectionCheckOutcome.Ok, 812.37m), result);
        Assert.Equal($"Bearer {SmsKey}", auth);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}", ConnectionCheckOutcome.Refused)]
    [InlineData(HttpStatusCode.Forbidden, "{}", ConnectionCheckOutcome.Refused)]
    [InlineData(HttpStatusCode.InternalServerError, "{}", ConnectionCheckOutcome.Failing)]
    [InlineData(HttpStatusCode.OK, """{"response_code": 103, "response_status": "REQUIRED_TOKEN"}""", ConnectionCheckOutcome.Failing)]
    [InlineData(HttpStatusCode.OK, "not json", ConnectionCheckOutcome.Unreachable)]
    public async Task Balance_NamesEveryOtherAnswerAsAnOutcome_AndLogsNoKey(HttpStatusCode status, string body, ConnectionCheckOutcome expected)
    {
        var reader = SmsReader(new StubHandler(_ => Respond(status, body)), out var logger);

        var result = await reader.ReadAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.Equal(expected, result.Outcome);
        Assert.Null(result.SmsBalance);
        Assert.NotEmpty(logger.Lines);
        Assert.DoesNotContain(logger.Lines, l => l.Contains(SmsKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Balance_WithNoAnswer_IsUnreachable_AndLogsNoKey()
    {
        var reader = SmsReader(new StubHandler(_ => throw new HttpRequestException($"connect failed, header {SmsKey}")), out var logger);

        var result = await reader.ReadAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.Equal(ConnectionCheckOutcome.Unreachable, result.Outcome);
        Assert.DoesNotContain(logger.Lines, l => l.Contains(SmsKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Balance_IsHeldForTheTable_ButAskedAgainForACheck()
    {
        var calls = 0;
        var handler = new StubHandler(_ =>
        {
            calls++;
            return Respond(HttpStatusCode.OK, $$$"""{"response_code": 0, "response_result": {"balance": {{{100 + calls}}}}}""");
        });
        var hold = new SmsBalanceHold();
        var clock = new StepClock(Now);
        var reader = SmsReader(handler, out _, hold, clock);

        var first = await reader.ReadAsync(TimeSpan.FromMinutes(5), CancellationToken.None);
        clock.Now = Now.AddMinutes(4);
        var held = await reader.ReadAsync(TimeSpan.FromMinutes(5), CancellationToken.None);
        var live = await new SmsConnectionProbe(reader).ProbeAsync(CancellationToken.None);
        clock.Now = Now.AddMinutes(10);
        var stale = await reader.ReadAsync(TimeSpan.FromMinutes(5), CancellationToken.None);

        Assert.Equal(101m, first.SmsBalance);
        Assert.Equal(101m, held.SmsBalance);
        Assert.Equal(102m, live.SmsBalance);
        Assert.Equal(103m, stale.SmsBalance);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Balance_WithNoKey_IsNotConfigured_AndCallsNothing()
    {
        var calls = 0;
        var reader = SmsReader(new StubHandler(_ => { calls++; return Respond(HttpStatusCode.OK, "{}"); }), out _, key: null);

        var result = await reader.ReadAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.Equal(ConnectionCheckOutcome.NotConfigured, result.Outcome);
        Assert.Equal(0, calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, ConnectionCheckOutcome.Ok)]
    [InlineData(HttpStatusCode.Forbidden, ConnectionCheckOutcome.Refused)]
    [InlineData(HttpStatusCode.Unauthorized, ConnectionCheckOutcome.Refused)]
    [InlineData(HttpStatusCode.TooManyRequests, ConnectionCheckOutcome.Failing)]
    public async Task Monobank_AsksThePublicKey_WithThePlatformToken(HttpStatusCode status, ConnectionCheckOutcome expected)
    {
        string? token = null;
        string? path = null;
        var probe = MonobankProbe(new StubHandler(r =>
        {
            token = string.Join(',', r.Headers.GetValues("X-Token"));
            path = r.RequestUri!.AbsolutePath;
            return Respond(status, """{"key": "LS0t"}""");
        }), out var logger);

        var result = await probe.ProbeAsync(CancellationToken.None);

        Assert.Equal(expected, result.Outcome);
        Assert.Equal(MonoToken, token);
        Assert.Equal("/api/merchant/pubkey", path);
        Assert.DoesNotContain(logger.Lines, l => l.Contains(MonoToken, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Monobank_WithNoAnswer_IsUnreachable_AndLogsNoToken()
    {
        var probe = MonobankProbe(new StubHandler(_ => throw new HttpRequestException($"reset, X-Token {MonoToken}")), out var logger);

        var result = await probe.ProbeAsync(CancellationToken.None);

        Assert.Equal(ConnectionCheckOutcome.Unreachable, result.Outcome);
        Assert.DoesNotContain(logger.Lines, l => l.Contains(MonoToken, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Monobank_WithNoToken_IsNotConfigured_AndCallsNothing()
    {
        var calls = 0;
        var probe = MonobankProbe(new StubHandler(_ => { calls++; return Respond(HttpStatusCode.OK, "{}"); }), out _, token: "");

        var result = await probe.ProbeAsync(CancellationToken.None);

        Assert.Equal(ConnectionCheckOutcome.NotConfigured, result.Outcome);
        Assert.Equal(0, calls);
    }

    private static Task<HttpResponseMessage> Respond(HttpStatusCode status, string body)
        => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });

    private static TurboSmsBalanceReader SmsReader(
        HttpMessageHandler handler, out CapturingLogger<TurboSmsBalanceReader> logger, SmsBalanceHold? hold = null, TimeProvider? clock = null,
        string? key = SmsKey)
    {
        logger = new CapturingLogger<TurboSmsBalanceReader>();
        return new TurboSmsBalanceReader(
            new HttpClient(handler) { BaseAddress = new Uri(TurboSmsOptions.DefaultBaseUrl) },
            Options.Create(new TurboSmsOptions { ApiKey = key, Sender = "FlowOS" }),
            hold ?? new SmsBalanceHold(),
            clock ?? new StepClock(Now),
            logger);
    }

    private static MonobankConnectionProbe MonobankProbe(HttpMessageHandler handler, out CapturingLogger<MonobankConnectionProbe> logger, string token = MonoToken)
    {
        logger = new CapturingLogger<MonobankConnectionProbe>();
        return new MonobankConnectionProbe(
            new SingleClientFactory(new HttpClient(handler) { BaseAddress = new Uri("https://api.monobank.ua/") }),
            Options.Create(new PlatformBillingOptions { MonobankToken = token }),
            logger);
    }

    private sealed class StepClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal(MonobankConnectionProbe.HttpClientName, name);
            return client;
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception) + " " + exception);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }
}
