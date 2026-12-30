// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Booking;
using FlowOS.Web.Feed;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13836 — a class still to book and the class offered to come back to, over HTTP.
public sealed class HttpOpenClassClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly DateTimeOffset Start = new(2027, 1, 13, 16, 0, 0, TimeSpan.Zero);

    private static (HttpClient Http, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }, server);
    }

    [Fact]
    public async Task TheClass_IsReadBackAsTheServerWroteIt()
    {
        var sent = new OpenClassDto(
            Guid.NewGuid(), "Vinyasa flow", Start, Start.AddHours(1), OpenClassAction.QueueOnWeb, SpaceName: "Простір", Conditions: ["Душ"], Disciplines: ["Йога"], Capacity: 10, Booked: 10,
            PriceKopecks: 30000, Payment: OpenClassPayment.OnlineOrAtThePlace, FirstPriceKopecks: 15000, Coupon: new CouponOffer(10, 27000), FreeCancelUntilUtc: Start.AddHours(-12));
        var (http, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        var read = await new HttpOpenClassClient(http).GetAsync(Anyone, sent.SlotId, CancellationToken.None);

        Assert.Equivalent(sent, read, strict: true);
        Assert.Equal($"/api/me/classes/{sent.SlotId}", server.Seen.Single().Path);
    }

    [Fact]
    public async Task NoSuchClass_IsNull_AndAnyOtherRefusalThrows()
    {
        Assert.Null(await new HttpOpenClassClient(Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}").Http).GetAsync(Anyone, Guid.NewGuid(), CancellationToken.None));

        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() =>
            new HttpOpenClassClient(Build(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}").Http).GetAsync(Anyone, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(HttpStatusCode.TooManyRequests, error.Status);
    }

    [Fact]
    public async Task TheOffer_IsRead_AndNothingToOfferIsNull()
    {
        var sent = new NextClass(Guid.NewGuid(), "Vinyasa flow", Start, "yoga", "Марія Бондар", Guid.NewGuid(), Start.AddDays(-7));
        var (http, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        Assert.Equal(sent, await new HttpNextClassClient(http).GetAsync(Anyone, CancellationToken.None));
        Assert.Equal("/api/me/next-class", server.Seen.Single().Path);
        Assert.Null(await new HttpNextClassClient(Build(HttpStatusCode.NoContent, string.Empty).Http).GetAsync(Anyone, CancellationToken.None));
    }

    [Fact]
    public async Task Hiding_NamesTheAttendedClass_AndARefusalThrows()
    {
        var after = Guid.NewGuid();
        var (http, server) = Build(HttpStatusCode.NoContent, string.Empty);

        await new HttpNextClassClient(http).HideAsync(Anyone, after, CancellationToken.None);

        Assert.Equal($"/api/me/next-class/{after}", server.Seen.Single().Path);
        await Assert.ThrowsAsync<FirstPartyApiException>(() =>
            new HttpNextClassClient(Build(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}").Http).HideAsync(Anyone, after, CancellationToken.None));
    }
}
