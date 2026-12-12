using System.Net;
using System.Text;
using FlowOS.Modules.Payments.Infrastructure.Monobank;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// Answers one canned response and records what was asked. Enough to exercise the client's PARSING, which
// is the only thing these cases are about.
internal sealed class CannedHandler(HttpStatusCode status, string body) : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }
    public string? LastBody { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        LastRequest = request;
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}

// #5057 — the wire, not the logic. MonobankRefundProviderTests build MonobankCancelEntry by hand, so they
// pass whether or not the client can actually READ one off monobank's JSON: a record whose property names
// do not match the wire deserializes to nulls, and an entry of nulls is indistinguishable from "monobank
// has not listed this cancellation yet" — the answer that makes the reconciliation sweep wait forever.
//
// The sample bodies are the Acquiring doc's own (read 2026-09-04), field for field.
public sealed class MonobankApiClientParsingTests
{
    private const string StatusBodyWithCancelList = """
        {
          "invoiceId": "p2_9ZgpZVsl3",
          "status": "success",
          "amount": 4200,
          "ccy": 980,
          "reference": "84d0070ee4e44667b31371d8f8813947",
          "cancelList": [
            {
              "status": "processing",
              "amount": 4200,
              "ccy": 980,
              "createdDate": "2019-08-24T14:15:22Z",
              "modifiedDate": "2019-08-24T14:15:22Z",
              "approvalCode": "662476",
              "rrn": "060189181768",
              "extRef": "635ace02599849e981b2cd7a65f417fe"
            }
          ]
        }
        """;

    [Fact]
    public async Task InvoiceStatus_ReadsEachCancellationsStatusAndExtRef_OffTheWire()
    {
        var handler = new CannedHandler(HttpStatusCode.OK, StatusBodyWithCancelList);
        var client = new MonobankApiClient(new HttpClient(handler), NullLogger<MonobankApiClient>.Instance);

        var result = await client.GetInvoiceStatusAsync("p2_9ZgpZVsl3", "x-token", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("success", result.Status);
        var entry = Assert.Single(result.CancelList!);
        Assert.Equal("processing", entry.Status);
        Assert.Equal("635ace02599849e981b2cd7a65f417fe", entry.ExtRef);
    }

    // An invoice nobody has refunded carries no cancelList at all, and that must read as "no cancellations"
    // rather than throw — the webhook path and the invoice sweep call this same method on every row.
    [Fact]
    public async Task InvoiceStatus_WithNoCancelList_StillParses()
    {
        var handler = new CannedHandler(HttpStatusCode.OK, """{"invoiceId":"p2_9","status":"created"}""");
        var client = new MonobankApiClient(new HttpClient(handler), NullLogger<MonobankApiClient>.Instance);

        var result = await client.GetInvoiceStatusAsync("p2_9", "x-token", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("created", result.Status);
        Assert.Null(result.CancelList);
    }

    [Fact]
    public async Task Cancel_PostsTheInvoiceIdExtRefAndAmount_AndReadsTheStatusBack()
    {
        var handler = new CannedHandler(HttpStatusCode.OK,
            """{"status":"processing","createdDate":"2019-08-24T14:15:22Z","modifiedDate":"2019-08-24T14:15:22Z"}""");
        var client = new MonobankApiClient(new HttpClient(handler), NullLogger<MonobankApiClient>.Instance);

        var result = await client.CancelInvoiceAsync("p2_9ZgpZVsl3", "order-1:refund:abc", 4200, "x-token", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("processing", result.Status);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("/api/merchant/invoice/cancel", handler.LastRequest.RequestUri!.AbsolutePath);
        Assert.Equal("x-token", handler.LastRequest.Headers.GetValues("X-Token").Single());
        // camelCase on the wire — the API reads `invoiceId`/`extRef`, not the C# member names.
        Assert.Contains("\"invoiceId\":\"p2_9ZgpZVsl3\"", handler.LastBody);
        Assert.Contains("\"extRef\":\"order-1:refund:abc\"", handler.LastBody);
        Assert.Contains("\"amount\":4200", handler.LastBody);
    }

    // Every non-success answer is INCONCLUSIVE, never a refusal: 403/404/429 say nothing about whether the
    // money moved, and a cancel guessed into "rejected" is refunded a second time by hand.
    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Cancel_OnANonSuccessResponse_IsNull(HttpStatusCode status)
    {
        var client = new MonobankApiClient(new HttpClient(new CannedHandler(status, """{"status":"success"}""")), NullLogger<MonobankApiClient>.Instance);

        Assert.Null(await client.CancelInvoiceAsync("p2_9", "ref", 4200, "x-token", CancellationToken.None));
    }

    [Fact]
    public async Task Cancel_OnAnUnparseableBody_IsNull()
    {
        var client = new MonobankApiClient(new HttpClient(new CannedHandler(HttpStatusCode.OK, "not json")), NullLogger<MonobankApiClient>.Instance);

        Assert.Null(await client.CancelInvoiceAsync("p2_9", "ref", 4200, "x-token", CancellationToken.None));
    }

    [Fact]
    public async Task Cancel_On400WithErrCode1001_IsADefiniteRefusal()
    {
        var body = """{"errCode":"1001","errText":"insufficient funds"}""";
        var client = new MonobankApiClient(new HttpClient(new CannedHandler(HttpStatusCode.BadRequest, body)), NullLogger<MonobankApiClient>.Instance);

        var result = await client.CancelInvoiceAsync("p2_9", "ref", 4200, "x-token", CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("1001", result.ErrorCode);
    }

    [Theory]
    [InlineData("""{"errCode":"1002","errText":"other"}""")]
    [InlineData("not json")]
    public async Task Cancel_On400WithAnotherBody_StaysInconclusive(string body)
    {
        var client = new MonobankApiClient(new HttpClient(new CannedHandler(HttpStatusCode.BadRequest, body)), NullLogger<MonobankApiClient>.Instance);

        Assert.Null(await client.CancelInvoiceAsync("p2_9", "ref", 4200, "x-token", CancellationToken.None));
    }

    // #11064 — the receipt is served from our own origin, so only base64 of a PDF passes.
    [Fact]
    public async Task Receipt_DecodesThePdf_AndSendsTheMerchantToken()
    {
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7 receipt");
        var handler = new CannedHandler(HttpStatusCode.OK, $$"""{"file":"{{Convert.ToBase64String(pdf)}}"}""");
        var client = new MonobankApiClient(new HttpClient(handler), NullLogger<MonobankApiClient>.Instance);

        var result = await client.GetReceiptAsync("p2_9", "x-token", CancellationToken.None);

        Assert.Equal(pdf, result);
        Assert.Equal("x-token", Assert.Single(handler.LastRequest!.Headers.GetValues("X-Token")));
        Assert.EndsWith("/api/merchant/invoice/receipt?invoiceId=p2_9", handler.LastRequest.RequestUri!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "{\"file\":\"not base64!\"}")]
    [InlineData(HttpStatusCode.OK, "{\"file\":\"PGh0bWw+\"}")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    [InlineData(HttpStatusCode.NotFound, "{\"file\":\"JVBERg==\"}")]
    public async Task Receipt_IsNull_WhenMonobankHasNoPdfToGive(HttpStatusCode status, string body)
    {
        var client = new MonobankApiClient(new HttpClient(new CannedHandler(status, body)), NullLogger<MonobankApiClient>.Instance);

        Assert.Null(await client.GetReceiptAsync("p2_9", "x-token", CancellationToken.None));
    }
}
