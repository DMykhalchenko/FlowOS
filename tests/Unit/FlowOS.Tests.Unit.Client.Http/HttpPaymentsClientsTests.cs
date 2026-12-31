// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13903 — «Мої оплати» over HTTP.
public sealed class HttpPaymentsClientsTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly Guid Space = Guid.NewGuid();
    private static readonly DateTimeOffset At = new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero);

    private readonly List<string> _asked = [];

    private HttpClient Serve(object? answer, HttpStatusCode status = HttpStatusCode.OK)
    {
        var server = new ScriptedServer(request =>
        {
            _asked.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            return answer is null ? new HttpResponseMessage(status) : ScriptedServer.Json(status, JsonSerializer.Serialize(answer, answer.GetType(), FirstPartyJson.Options));
        });
        return new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") };
    }

    [Fact]
    public async Task ThePayments_ComeBackWhole_AndTheEarlierOnesAreAskedForByTheCursor()
    {
        var row = new StudentPaymentRowDto(StudentPaymentRowKind.Payment, Guid.NewGuid(), At, "Йога", Space, "Лотос", false, null, "Monobank", null, 35_000, PersonPaymentStatus.Refunded, At, "payment.duplicate",
            Guid.NewGuid(), null, "4242", new("Марія", "8 занять", 8, false, "/s/lotus/buy/x"), new("8 занять", 8, false, new(2026, 12, 12)), "/payments/receipt/a/b");
        var debt = new StudentDebtRowDto(Guid.NewGuid(), Guid.NewGuid(), "Йога", "Лотос", 35_000, At);
        var http = Serve(new StudentPaymentHistoryPage([new(new(2026, 11, 1), [row])], new(2026, 10, 1), [debt]));
        var client = new HttpStudentPaymentHistoryClient(http);

        var page = await client.GetAsync(Anyone, null, CancellationToken.None);
        await client.GetAsync(Anyone, page.EarlierBefore, CancellationToken.None);

        Assert.Equal(row, Assert.Single(Assert.Single(page.Months).Rows));
        Assert.Equal(debt, Assert.Single(page.Debts));
        Assert.Equal(["GET /api/me/payments", "GET /api/me/payments?before=2026-10-01"], _asked);
    }

    [Fact]
    public async Task TheWaitingOrders_ComeBackWhole()
    {
        var order = new StudentShopOrderDto(Guid.NewGuid(), Space, "Килимок", "Лотос", 35_000, At, true, 50_000);
        var http = Serve(new[] { order });

        Assert.Equal([order], await new HttpStudentShopOrderClient(http).GetWaitingAsync(Anyone, CancellationToken.None));
        Assert.Equal(["GET /api/me/orders"], _asked);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, null)]
    [InlineData(HttpStatusCode.Conflict, DomainErrorCodes.Shop.OrderNotCancellable)]
    public async Task ACancelledOrder_AnswersNothing_AndARefusedOneItsReason(HttpStatusCode status, string? said)
    {
        var http = Serve(status == HttpStatusCode.Conflict ? new { error = "not_cancellable" } : null, status);
        var order = Guid.NewGuid();

        Assert.Equal(said, await new HttpStudentShopOrderClient(http).CancelAsync(Anyone, Space, order, CancellationToken.None));
        Assert.Equal([$"DELETE /api/me/orders/{order}?space={Space}"], _asked);
    }

    [Fact]
    public async Task ARefusalOfTheServer_IsNotAnEmptyList()
    {
        var http = Serve(new { error = "rate_limited" }, HttpStatusCode.TooManyRequests);

        await Assert.ThrowsAsync<FirstPartyApiException>(() => new HttpStudentPaymentHistoryClient(http).GetAsync(Anyone, null, CancellationToken.None));
        await Assert.ThrowsAsync<FirstPartyApiException>(() => new HttpStudentShopOrderClient(http).GetWaitingAsync(Anyone, CancellationToken.None));
        await Assert.ThrowsAsync<FirstPartyApiException>(() => new HttpStudentShopOrderClient(http).CancelAsync(Anyone, Space, Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task AnOrder_IsNotPaidThroughTheApi() =>
        await Assert.ThrowsAsync<NotSupportedException>(() => new HttpStudentShopOrderClient(Serve(null)).PayAsync(Anyone, Space, Guid.NewGuid(), "https://flowos.in.ua", CancellationToken.None));
}
