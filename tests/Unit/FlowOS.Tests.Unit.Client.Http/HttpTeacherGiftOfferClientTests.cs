// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14051 — a teacher's plan as a gift, over HTTP.
public sealed class HttpTeacherGiftOfferClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly DateTimeOffset At = new(2027, 1, 13, 16, 0, 0, TimeSpan.Zero);
    private static readonly TeacherMembershipPlanDto Plan = new(Guid.NewGuid(), "Базовий", 4, false, 30, 80_000, true, PlanScope.Group, GiftValidMonths: 6);

    private static readonly TeacherGiftOrderDto Order = new(
        Guid.NewGuid(), Guid.NewGuid(), Plan.Id, 4, false, "Базовий", 80_000, 6, "Оля", "Вітаю", TeacherGiftOrderStatus.Confirmed, At, At.AddDays(7), Anyone.Value, 30, "GIFT-CODE", At.AddMonths(6));

    private static (HttpTeacherGiftOfferClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpTeacherGiftOfferClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheGiftAndTheOrder_AreReadBackAsTheServerWroteThem_ByTheirOwnAddresses()
    {
        var sent = new TeacherGiftOffer(Order.TeacherId, "Олена", Plan, Order);
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        Assert.Equal(sent, await client.GetAsync("олена", Plan.Id, Anyone, null, CancellationToken.None));
        Assert.Equal(sent, await client.GetAsync("olena", Plan.Id, Anyone, Order.Id, CancellationToken.None));

        Assert.Equal($"/api/me/catalogue/teachers/{Uri.EscapeDataString("олена")}/plans/{Plan.Id}/gift", server.Seen[0].Path);
        Assert.Equal($"/api/me/catalogue/teachers/olena/plans/{Plan.Id}/gift/{Order.Id}", server.Seen[1].Path);
    }

    // The words go in the body, never in the address.
    [Fact]
    public async Task AnOrder_IsPutUnderTheNameTheCallerGaveIt()
    {
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(Order, FirstPartyJson.Options));

        Assert.Equal(Order, await client.OrderAsync("olena", Plan.Id, Anyone, Order.Id, "Оля", "Вітаю", CancellationToken.None));

        Assert.Equal($"/api/me/catalogue/teachers/olena/plans/{Plan.Id}/gift/{Order.Id}", server.Seen[0].Path);
        Assert.Equal(new PlanGiftRequest("Оля", "Вітаю"), JsonSerializer.Deserialize<PlanGiftRequest>(server.Seen[0].Body!, FirstPartyJson.Options));
    }

    [Fact]
    public async Task NothingAtTheAddress_IsNull()
    {
        var (client, _) = Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}");

        Assert.Null(await client.GetAsync("nobody", Plan.Id, Anyone, null, CancellationToken.None));
        Assert.Null(await client.OrderAsync("nobody", Plan.Id, Anyone, Order.Id, "Оля", null, CancellationToken.None));
    }

    [Theory]
    [InlineData("membership.plan_not_giftable")]
    [InlineData("membership.plan_not_found")]
    [InlineData("membership.plan_not_offered")]
    [InlineData("membership.sale_to_self")]
    [InlineData("gift.recipient_name_invalid")]
    public async Task ARefusedOrder_SaysTheDomainsOwnCode(string code)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Build(HttpStatusCode.Conflict, $"{{\"error\":\"{code}\"}}").Client.OrderAsync("olena", Plan.Id, Anyone, Order.Id, "Оля", null, CancellationToken.None));

        Assert.Equal(code, error.Message);
    }

    // The code opens the gift for whoever holds it, and a record writes out every member.
    [Fact]
    public void TheCode_IsNotWrittenIntoALog() =>
        Assert.DoesNotContain("GIFT-CODE", new TeacherGiftOffer(Order.TeacherId, "Олена", Plan, Order).ToString(), StringComparison.Ordinal);
}
