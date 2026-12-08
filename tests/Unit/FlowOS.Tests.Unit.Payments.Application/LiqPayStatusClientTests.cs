// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.LiqPay;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

public sealed class LiqPayStatusClientTests
{
    private sealed class Stub(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public string Sent { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(code) { Content = new StringContent(body) };
        }
    }

    private static LiqPayStatusClient Client(Stub stub, ILiqPaySignatureService signature)
    {
        var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
        credentials.ResolveAsync(default, default, default).ReturnsForAnyArgs(new ResolvedProviderCredential("private", false, "public"));
        return new LiqPayStatusClient(new HttpClient(stub), signature, credentials);
    }

    [Fact]
    public async Task AsksForTheStatusOfThatReference_AndReturnsTheAnswerAsItIs()
    {
        var signature = new LiqPaySignatureService();
        var stub = new Stub(HttpStatusCode.OK, "{\"status\":\"success\"}");

        var answer = await Client(stub, signature).GetChargeStatusAsync(default!, "order-1", CancellationToken.None);

        Assert.Equal("{\"status\":\"success\"}", answer);
        var data = Uri.UnescapeDataString(stub.Sent.Split('&').Single(f => f.StartsWith("data=", StringComparison.Ordinal))[5..]);
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(data));
        Assert.Contains("\"action\":\"status\"", payload, StringComparison.Ordinal);
        Assert.Contains("\"order_id\":\"order-1\"", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AServerErrorIsNoAnswer()
        => Assert.Null(await Client(new Stub(HttpStatusCode.BadGateway, "x"), new LiqPaySignatureService())
            .GetChargeStatusAsync(default!, "order-1", CancellationToken.None));
}
