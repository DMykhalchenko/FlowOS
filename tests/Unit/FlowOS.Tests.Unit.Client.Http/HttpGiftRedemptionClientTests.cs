// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14024 — activating a gift, over HTTP.
public sealed class HttpGiftRedemptionClientTests
{
    private const string Code = "Ab3_efgh-j0123456789AB";
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    private static (HttpGiftRedemptionClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpGiftRedemptionClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Theory]
    [InlineData(GiftView.Offer)]
    [InlineData(GiftView.Activated)]
    [InlineData(GiftView.Own)]
    public async Task TheGift_IsReadBackAsTheServerWroteIt_AndIsActivatedByItsOwnAddress(GiftView view)
    {
        var at = new DateTimeOffset(2027, 5, 26, 20, 59, 59, TimeSpan.Zero);
        var sent = new GiftSheet(view, new GiftDetails(
            Guid.NewGuid(), "Простір Дихання", "breath", false, "Олена", "Марія", "Більше руху", at, at.AddMonths(-5), "8 занять", 8, false, 30, 14,
            PlanScope.Group | PlanScope.Online, FromTeacher: true, EndsIfActivatedToday: new DateOnly(2027, 2, 11)));
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        Assert.Equal(sent, await client.ReadAsync(Code, Anyone, CancellationToken.None));
        Assert.Equal(sent, await client.ActivateAsync(Code, Anyone, CancellationToken.None));

        Assert.Equal(["/api/me/gift/" + Code, "/api/me/gift/" + Code + "/activation"], server.Seen.Select(s => s.Path));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "not_found", GiftView.Unknown)]
    [InlineData(HttpStatusCode.TooManyRequests, GiftLookupsSpent.Error, GiftView.TooMany)]
    public async Task ARefusalTheScreenHasAStateFor_IsThatState(HttpStatusCode status, string error, GiftView view)
    {
        var sheet = await Build(status, $"{{\"error\":\"{error}\"}}").Client.ReadAsync(Code, Anyone, CancellationToken.None);

        Assert.Equal(view, sheet.View);
        Assert.Null(sheet.Gift);
    }

    // The person's general limit is not «too many gift links»: it passes in a minute, and the screen offers to try again.
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limited")]
    [InlineData(HttpStatusCode.Conflict, "gift.not_open")]
    public async Task AnyOtherRefusal_Throws_WithoutNamingTheCode(HttpStatusCode status, string error)
    {
        var thrown = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(status, $"{{\"error\":\"{error}\"}}").Client.ActivateAsync(Code, Anyone, CancellationToken.None));

        Assert.Equal(error, thrown.Error);
        Assert.DoesNotContain(Code, thrown.ToString());
    }
}
