// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.AdsConversions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure.AdsConversions;

// Against a faked HTTP transport, never a live Meta call.
public sealed class MetaConversionsApiClientTests
{
    private const string Token = "EAAB-secret-token";
    private static readonly MetaDatasetId Dataset = MetaDatasetId.Parse("1234567890123456");

    private sealed class RecordedLog : ILogger<MetaConversionsApiClient>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));
    }

    private static (MetaConversionsApiClient Client, RecordedLog Log) Build(StubHttpMessageHandler handler)
    {
        var log = new RecordedLog();
        return (new MetaConversionsApiClient(new HttpClient(handler), Options.Create(new MetaConversionsOptions()), log), log);
    }

    private static string Error(int code) =>
        System.Text.Json.JsonSerializer.Serialize(new { error = new { message = $"text with {Token}", type = "OAuthException", code } });

    [Fact]
    public async Task ReadsTheDataset_WithTheTokenInTheHeader_AndNotInTheAddress()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"id":"1234567890123456"}""");

        var verdict = await Build(handler).Client.CheckTokenAsync(Dataset, Token, CancellationToken.None);

        Assert.Equal(MetaTokenCheck.Accepted, verdict);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("https://graph.facebook.com/v25.0/1234567890123456?fields=id", sent.RequestUri!.ToString());
        Assert.Equal($"Bearer {Token}", sent.Headers.Authorization!.ToString());
    }

    [Theory]
    [InlineData(400, 190, MetaTokenCheck.Refused)]
    [InlineData(401, 190, MetaTokenCheck.Refused)]
    [InlineData(400, 102, MetaTokenCheck.Refused)]
    [InlineData(400, 100, MetaTokenCheck.Inconclusive)]
    [InlineData(403, 200, MetaTokenCheck.Inconclusive)]
    [InlineData(400, 4, MetaTokenCheck.Unreachable)]
    [InlineData(400, 613, MetaTokenCheck.Unreachable)]
    [InlineData(500, 1, MetaTokenCheck.Unreachable)]
    [InlineData(503, 100, MetaTokenCheck.Unreachable)]
    [InlineData(429, 100, MetaTokenCheck.Unreachable)]
    public async Task AMetaError_IsReadByWhatItSaysAboutTheToken(int status, int code, MetaTokenCheck expected)
    {
        var (client, _) = Build(StubHttpMessageHandler.Returning((HttpStatusCode)status, Error(code)));

        Assert.Equal(expected, await client.CheckTokenAsync(Dataset, Token, CancellationToken.None));
    }

    [Theory]
    [InlineData("<html>blocked</html>")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{"error":"text"}""")]
    public async Task AnAnswerThatIsNotMetas_SaysNothingAboutTheToken(string body)
    {
        var (client, _) = Build(StubHttpMessageHandler.Returning(HttpStatusCode.Forbidden, body));

        Assert.Equal(MetaTokenCheck.Unreachable, await client.CheckTokenAsync(Dataset, Token, CancellationToken.None));
    }

    [Fact]
    public async Task ADroppedConnectionAndATimeout_AreUnreachable_ButThePersonLeavingIsNot()
    {
        Assert.Equal(MetaTokenCheck.Unreachable, await Build(new StubHttpMessageHandler(_ => throw new HttpRequestException("down"))).Client.CheckTokenAsync(Dataset, Token, CancellationToken.None));
        Assert.Equal(MetaTokenCheck.Unreachable, await Build(new StubHttpMessageHandler(_ => throw new TaskCanceledException("timeout"))).Client.CheckTokenAsync(Dataset, Token, CancellationToken.None));

        using var left = new CancellationTokenSource();
        await left.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Build(new StubHttpMessageHandler(_ => throw new TaskCanceledException("left"))).Client.CheckTokenAsync(Dataset, Token, left.Token));
    }

    [Fact]
    public async Task TheLog_CarriesTheCode_AndNeitherTheTokenNorMetasText()
    {
        var (client, log) = Build(StubHttpMessageHandler.Returning(HttpStatusCode.BadRequest, Error(190)));

        await client.CheckTokenAsync(Dataset, Token, CancellationToken.None);

        var line = Assert.Single(log.Lines);
        Assert.Contains("190", line, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, line, StringComparison.Ordinal);
        Assert.DoesNotContain("text with", line, StringComparison.Ordinal);
    }

    private static MetaConversionEvent Purchase() => new()
    {
        Name = MetaConversionEvent.Purchase,
        Id = Guid.Parse("11111111-2222-3333-4444-555555555555"),
        At = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero),
        PageAddress = "https://flowos.example/s/studio",
        ClickMark = "fb.1.1798761600000.click",
        UserAgent = "Mozilla/5.0",
        Value = 1250.50m,
    };

    // Rules 4 and 5 (DEC-456): the whole body, so a field added to it has to be added here too.
    [Fact]
    public async Task APurchase_IsSentWithExactlyTheAgreedFields()
    {
        string? body = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"events_received":1}""") };
        });

        Assert.Equal(MetaSendOutcome.Accepted, await Build(handler).Client.SendEventAsync(Dataset, Token, Purchase(), CancellationToken.None));

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://graph.facebook.com/v25.0/1234567890123456/events", sent.RequestUri!.ToString());
        Assert.Equal($"Bearer {Token}", sent.Headers.Authorization!.ToString());
        Assert.Equal(
            """{"data":[{"event_name":"Purchase","event_time":1798804800,"event_id":"11111111222233334444555555555555","action_source":"website","event_source_url":"https://flowos.example/s/studio","user_data":{"fbc":"fb.1.1798761600000.click","client_user_agent":"Mozilla/5.0"},"custom_data":{"currency":"UAH","value":1250.50}}]}""",
            body);
    }

    [Fact]
    public async Task ABookingWithoutAUserAgent_HasNeitherTheFieldNorASum()
    {
        string? body = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var booking = new MetaConversionEvent
        {
            Name = MetaConversionEvent.Schedule,
            Id = Guid.NewGuid(),
            At = DateTimeOffset.UnixEpoch,
            PageAddress = "https://flowos.example/p/olena",
            ClickMark = "fb.1.1.c",
            UserAgent = null,
            Value = null,
        };

        await Build(handler).Client.SendEventAsync(Dataset, Token, booking, CancellationToken.None);

        Assert.DoesNotContain("client_user_agent", body, StringComparison.Ordinal);
        Assert.DoesNotContain("custom_data", body, StringComparison.Ordinal);
        Assert.DoesNotContain("null", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(400, 190, MetaSendOutcome.Refused)]
    [InlineData(400, 100, MetaSendOutcome.Refused)]
    [InlineData(403, 200, MetaSendOutcome.Refused)]
    [InlineData(400, 4, MetaSendOutcome.Unreachable)]
    [InlineData(500, 1, MetaSendOutcome.Unreachable)]
    [InlineData(429, 100, MetaSendOutcome.Unreachable)]
    public async Task AnEventMetaDidNotTake_IsGivenUpOrTriedAgain(int status, int code, MetaSendOutcome expected)
    {
        var (client, log) = Build(StubHttpMessageHandler.Returning((HttpStatusCode)status, Error(code)));

        Assert.Equal(expected, await client.SendEventAsync(Dataset, Token, Purchase(), CancellationToken.None));

        var line = Assert.Single(log.Lines);
        Assert.DoesNotContain(Token, line, StringComparison.Ordinal);
        Assert.DoesNotContain("text with", line, StringComparison.Ordinal);
        Assert.DoesNotContain("click", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADroppedConnection_KeepsTheEventForLater()
    {
        Assert.Equal(MetaSendOutcome.Unreachable, await Build(new StubHttpMessageHandler(_ => throw new HttpRequestException("down"))).Client.SendEventAsync(Dataset, Token, Purchase(), CancellationToken.None));
        Assert.Equal(MetaSendOutcome.Unreachable, await Build(new StubHttpMessageHandler(_ => throw new TaskCanceledException("timeout"))).Client.SendEventAsync(Dataset, Token, Purchase(), CancellationToken.None));
    }
}
