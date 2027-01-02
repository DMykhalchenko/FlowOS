// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14003 — buying a plan of a space, over HTTP.
public sealed class HttpPlanOfferClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly DateTimeOffset At = new(2027, 1, 13, 16, 0, 0, TimeSpan.Zero);

    private static (HttpPlanOfferClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpPlanOfferClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheOffer_IsReadBackAsTheServerWroteIt_AndIsBoughtByItsOwnAddress()
    {
        var plan = new MembershipPlanDto(Guid.NewGuid(), "Абонемент 8", 8, false, 30, 240_000, true, FirstVisitStartWithinDays: 14, GiftValidMonths: 6, TermsText: "Пауза до 14 днів.");
        var purchase = new MembershipPurchaseDto(Guid.NewGuid(), "Requested", "Абонемент 8", 8, false, 30, 240_000, null, RequestedAt: At);
        var sent = new PlanOfferDto("Простір", plan, true, null, true, true, true, "Олена", "••• 12 45", At, new PlanAttemptDto(purchase, true, null));
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        Assert.Equivalent(sent, await client.GetAsync(Anyone, "простір", plan.Id, CancellationToken.None), strict: true);
        Assert.Equivalent(sent, await client.BuyAtTheSpaceAsync(Anyone, "lotus", plan.Id, CancellationToken.None), strict: true);

        Assert.Equal($"/api/me/studios/{Uri.EscapeDataString("простір")}/plans/{plan.Id}", server.Seen[0].Path);
        Assert.Equal($"/api/me/studios/lotus/plans/{plan.Id}/purchase", server.Seen[1].Path);
    }

    [Fact]
    public async Task NoSuchPlan_IsNull_AndAnyOtherRefusalThrows()
    {
        Assert.Null(await Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}").Client.GetAsync(Anyone, "lotus", Guid.NewGuid(), CancellationToken.None));

        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() =>
            Build(HttpStatusCode.Conflict, "{\"error\":\"try_later\"}").Client.BuyAtTheSpaceAsync(Anyone, "lotus", Guid.NewGuid(), CancellationToken.None));
        Assert.Equal("try_later", error.Error);
    }

    [Fact]
    public async Task ACard_IsPaidByItsOwnAddress()
    {
        var plan = Guid.NewGuid();
        var (client, server) = Build(HttpStatusCode.OK, "{\"payUrl\":\"https://pay.example/1\"}");

        Assert.Equal(new PlanCheckoutDto("https://pay.example/1"), await client.PayByCardAsync(Anyone, "lotus", plan, CancellationToken.None));
        Assert.Equal($"/api/me/studios/lotus/plans/{plan}/card", server.Seen[0].Path);
    }

    // #14033 — the words go in the body, never in the address.
    [Fact]
    public async Task AGift_IsBoughtAndReadByItsOwnAddress()
    {
        var (plan, purchase) = (Guid.NewGuid(), new MembershipPurchaseDto(Guid.NewGuid(), "Completed", "Абонемент 8", 8, false, 30, 240_000, null, RequestedAt: At, Gift: new MembershipPurchaseGiftDto("Оля", "Вітаю", 6)));
        var sent = new PlanGiftDto(purchase, false, "GIFT-CODE", At);
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        Assert.Equivalent(sent, await client.BuyAsGiftAsync(Anyone, "lotus", plan, "Оля", "Вітаю", CancellationToken.None), strict: true);
        Assert.Equivalent(sent, await client.GetGiftAsync(Anyone, "lotus", plan, purchase.Id, CancellationToken.None), strict: true);

        Assert.Equal($"/api/me/studios/lotus/plans/{plan}/gift", server.Seen[0].Path);
        Assert.Equal(new PlanGiftRequest("Оля", "Вітаю"), JsonSerializer.Deserialize<PlanGiftRequest>(server.Seen[0].Body!, FirstPartyJson.Options));
        Assert.Equal($"/api/me/studios/lotus/plans/{plan}/gift/{purchase.Id}", server.Seen[1].Path);
    }

    [Theory]
    [InlineData("membership.plan_not_giftable")]
    [InlineData("gift.recipient_name_invalid")]
    [InlineData("payment.provider_not_connected")]
    public async Task ARefusedGift_SaysTheDomainsOwnCode(string code)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Build(HttpStatusCode.Conflict, $"{{\"error\":\"{code}\"}}").Client.BuyAsGiftAsync(Anyone, "lotus", Guid.NewGuid(), "Оля", null, CancellationToken.None));

        Assert.Equal(code, error.Message);
    }
}
