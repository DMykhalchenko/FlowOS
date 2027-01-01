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
            Build(HttpStatusCode.Conflict, "{\"error\":\"membership.plan_not_available\"}").Client.BuyAtTheSpaceAsync(Anyone, "lotus", Guid.NewGuid(), CancellationToken.None));
        Assert.Equal("membership.plan_not_available", error.Error);
    }
}
