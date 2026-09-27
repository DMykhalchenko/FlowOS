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
