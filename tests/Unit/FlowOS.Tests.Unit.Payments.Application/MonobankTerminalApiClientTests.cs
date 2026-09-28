// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Infrastructure.Monobank;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #6408 — the T2P status read (t2p docs, read 2026-09-27): what it sends, how it reads monobank's answer, that every
// failure is inconclusive rather than a verdict, and the one-read-per-5-seconds limit monobank asks for.
public sealed class MonobankTerminalApiClientTests
{
    private const string SuccessBody = """
        {"bank":"АТ Універсал Банк","terminal":"MT507582","paymentType":"purchase","amount":3500,"ccy":"UAH",
         "status":"success","dataTime":"2026-04-21 23:01:54","internalPaymentId":"f2224275-ba0a-4f58-b6f7-bd00df63b01c",
         "externalPaymentId":"18247112-4eac-4465-aa3c-c4a1b2c3d4e5","transactionId":"21255300123",
         "maskedPan":"44441111******24","cardMask":"visa","approvalCode":"220486","rrn":"000012345678","responseCode":"1","countryCard":"804"}
        """;

    private static (MonobankTerminalApiClient Client, StubHandler Handler) ClientAnswering(
        HttpStatusCode code, string body = "", MonobankTerminalStatusThrottle? throttle = null)
    {
        var handler = new StubHandler(code, body);
        return (new MonobankTerminalApiClient(new HttpClient(handler), throttle ?? new MonobankTerminalStatusThrottle()), handler);
    }

    [Fact]
    public async Task Success_IsReadIntoTheFieldsSettlementNeeds_AndTheRequestNamesTheIdAndToken()
    {
        var (client, handler) = ClientAnswering(HttpStatusCode.OK, SuccessBody);

        var answer = await client.GetPaymentStatusAsync("18247112-4eac-4465-aa3c-c4a1b2c3d4e5", "uXtoken", CancellationToken.None);

        Assert.NotNull(answer);
        Assert.Equal(MonobankTerminalStatusKind.Found, answer!.Kind);
        Assert.Equal("success", answer.Status);
        Assert.Equal(3500, answer.AmountKopecks);
        Assert.Equal("UAH", answer.Currency);
        Assert.Equal("21255300123", answer.TransactionId);
        Assert.Equal("f2224275-ba0a-4f58-b6f7-bd00df63b01c", answer.InternalPaymentId);
        Assert.Equal("1", answer.ResponseCode);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.monobank.ua/api/merchant/t2p/terminal/payment/external/status?externalPaymentId=18247112-4eac-4465-aa3c-c4a1b2c3d4e5",
            request.RequestUri!.ToString());
        Assert.Equal("uXtoken", request.Headers.GetValues("X-Token").Single());
    }

    [Fact]
    public async Task NotFound_IsAnAnswer_NotAFailure()
    {
        var (client, _) = ClientAnswering(HttpStatusCode.NotFound);

        var answer = await client.GetPaymentStatusAsync("id-404", "uXtoken", CancellationToken.None);

        Assert.Equal(MonobankTerminalStatusKind.NotFound, answer!.Kind);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "{\"amount\":100}")]
    public async Task EveryOtherFailure_IsInconclusive(HttpStatusCode code, string body)
    {
        var (client, _) = ClientAnswering(code, body);

        Assert.Null(await client.GetPaymentStatusAsync($"id-{(int)code}-{body.Length}", "uXtoken", CancellationToken.None));
    }

    // The doc types responseCode as a string; a number must not turn a real answer into an inconclusive one.
    [Fact]
    public async Task ANumericResponseCode_IsStillRead()
    {
        var (client, _) = ClientAnswering(HttpStatusCode.OK, "{\"status\":\"rejected\",\"responseCode\":801,\"errorMessage\":\"801-55:Невірний пін-код\"}");

        var answer = await client.GetPaymentStatusAsync("id-num", "uXtoken", CancellationToken.None);

        Assert.Equal("rejected", answer!.Status);
        Assert.Equal("801", answer.ResponseCode);
    }

    // monobank: no more than one read per 5 s for one id. A suppressed read is inconclusive and never reaches the wire.
    [Fact]
    public async Task ASecondReadOfTheSameIdWithinFiveSeconds_IsSuppressed_AnotherIdIsNot()
    {
        var clock = new SettableClock(DateTimeOffset.Parse("2026-09-27T10:00:00Z"));
        var (client, handler) = ClientAnswering(HttpStatusCode.OK, SuccessBody, new MonobankTerminalStatusThrottle(clock));

        Assert.NotNull(await client.GetPaymentStatusAsync("id-a", "uXtoken", CancellationToken.None));
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Null(await client.GetPaymentStatusAsync("id-a", "uXtoken", CancellationToken.None));
        Assert.NotNull(await client.GetPaymentStatusAsync("id-b", "uXtoken", CancellationToken.None));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.NotNull(await client.GetPaymentStatusAsync("id-a", "uXtoken", CancellationToken.None));

        Assert.Equal(3, handler.Requests.Count);
    }

    // ── ListTerminalsAsync (#6427/DEC-151 point 8) ──────────────────────────

    private const string ListBody = """
        {"list":[{"code":"56f27a30b94c4e8db5c3912e7d6af8b1","name":"Cats n Cash inc.","terminal":"MT500001"}]}
        """;

    [Fact]
    public async Task List_Success_ReturnsTheTerminal_AndTheRequestNamesTheToken()
    {
        var (client, handler) = ClientAnswering(HttpStatusCode.OK, ListBody);

        var result = await client.ListTerminalsAsync("uXtoken", CancellationToken.None);

        Assert.Equal(MonobankTerminalListOutcome.Success, result.Outcome);
        var terminal = Assert.Single(result.Terminals);
        Assert.Equal("MT500001", terminal.TerminalId);
        Assert.Equal("Cats n Cash inc.", terminal.Name);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.monobank.ua/api/merchant/t2p/terminal/list", request.RequestUri!.ToString());
        Assert.Equal("uXtoken", request.Headers.GetValues("X-Token").Single());
    }

    [Fact]
    public async Task List_MultipleTerminals_ReturnsAllOfThem()
    {
        const string body = """
            {"list":[{"code":"a","name":"Cats n Cash inc.","terminal":"MT500001"},{"code":"b","name":"Pobutovyi mahazyn","terminal":"MT000001"}]}
            """;
        var (client, _) = ClientAnswering(HttpStatusCode.OK, body);

        var result = await client.ListTerminalsAsync("uXtoken", CancellationToken.None);

        Assert.Equal(MonobankTerminalListOutcome.Success, result.Outcome);
        Assert.Equal(["MT500001", "MT000001"], result.Terminals.Select(t => t.TerminalId));
    }

    // «якщо терміналів у клієнта немає, список може бути пустим, відсутнім або null» — all three shapes are
    // a legitimate zero-terminal answer, not a parse failure.
    [Theory]
    [InlineData("{\"list\":[]}")]
    [InlineData("{}")]
    [InlineData("{\"list\":null}")]
    public async Task List_NoTerminals_IsAnEmptySuccess_NotAFailure(string body)
    {
        var (client, _) = ClientAnswering(HttpStatusCode.OK, body);

        var result = await client.ListTerminalsAsync("uXtoken", CancellationToken.None);

        Assert.Equal(MonobankTerminalListOutcome.Success, result.Outcome);
        Assert.Empty(result.Terminals);
    }

    // 403 FORBIDDEN is monobank's own "this token is invalid" — the one outcome that must be reported as a
    // hard refusal, not folded into the inconclusive bucket everything else below falls into.
    [Fact]
    public async Task List_Forbidden_IsReportedAsTokenRejected()
    {
        var (client, _) = ClientAnswering(HttpStatusCode.Forbidden, "{\"errCode\":\"FORBIDDEN\",\"errText\":\"forbidden\"}");

        var result = await client.ListTerminalsAsync("bad-token", CancellationToken.None);

        Assert.Equal(MonobankTerminalListOutcome.TokenRejected, result.Outcome);
        Assert.Empty(result.Terminals);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.TooManyRequests, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "{\"list\":\"not an array\"}")]
    public async Task List_EveryOtherFailure_IsUnavailable(HttpStatusCode code, string body)
    {
        var (client, _) = ClientAnswering(code, body);

        var result = await client.ListTerminalsAsync("uXtoken", CancellationToken.None);

        Assert.Equal(MonobankTerminalListOutcome.Unavailable, result.Outcome);
        Assert.Empty(result.Terminals);
    }

    private sealed class StubHandler(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
        }
    }

    private sealed class SettableClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public void Advance(TimeSpan by) => _now += by;
        public override DateTimeOffset GetUtcNow() => _now;
    }
}
