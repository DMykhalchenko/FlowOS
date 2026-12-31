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
}
