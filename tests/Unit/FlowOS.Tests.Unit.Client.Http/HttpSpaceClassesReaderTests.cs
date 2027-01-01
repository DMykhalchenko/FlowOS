// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14047 — the full schedule of a space over HTTP.
public sealed class HttpSpaceClassesReaderTests
{
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 0, 0, 0, TimeSpan.FromHours(2));
    private static readonly PlatformActorId Viewer = new(Guid.NewGuid());

    private static HttpSpaceClassesReader Reader(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new HttpClient(new ScriptedServer(answer)) { BaseAddress = new Uri("https://flowos.in.ua") });

    [Fact]
    public async Task TheClasses_AreReadBackWhole_ForTheWindowInUtc_AndThePersonIsNotSent()
    {
        var at = Day.ToUniversalTime().AddHours(9);
        var classes = new SpaceClasses(
            "Синтез",
            [new PublicClassSlot(Guid.NewGuid(), "Ранкова", at, at.AddHours(1), 10, 4, PublicClassStatus.Open, 40_000, InstructorName: "Олена", ImageUrl: "/media/a.webp", Discipline: "hatha", TrialOfferKind: "Percent", TrialOfferPercent: 20)],
            new TrialClassPolicyResult(true, TrialPricingMode.Discounted, 20_000),
            new SpaceClassesHead("вул. Прикладна, 1", "Київ", new District("podil", "Поділ", "на Подолі"), "l.webp", "/media/g.webp", "https://maps.example/x", IsBookingOpen: false, at, "https://flowos.in.ua/ical/x.ics", SeekOn: true,
                new ClassCatalogueLink("/classes/kyiv/yoga", "Ще йога у Києві")));
        var asked = "";

        var read = await Reader(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery}";
            return ScriptedServer.Json(HttpStatusCode.OK, Json(classes));
        }).ReadAsync("синтез 1", Day, Day.AddDays(7), withHead: true, Viewer, CancellationToken.None);

        Assert.Equal("GET /api/me/catalogue/spaces/%D1%81%D0%B8%D0%BD%D1%82%D0%B5%D0%B7%201/classes?from=2027-01-03T22%3A00%3A00.0000000Z&to=2027-01-10T22%3A00%3A00.0000000Z&head=true", asked);
        Assert.Equal(Json(classes), Json(read));
        Assert.Equal("/media/a.webp", read!.NearestImage);
        Assert.DoesNotContain("nearestImage", Json(classes), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALaterWindow_IsAskedWithoutTheHead()
    {
        var asked = "";
        var read = await Reader(request =>
        {
            asked = request.RequestUri!.Query;
            return ScriptedServer.Json(HttpStatusCode.OK, Json(new SpaceClasses("Синтез", [], TrialClassPolicyResult.Disabled)));
        }).ReadAsync("syntez", Day, Day.AddDays(7), withHead: false, Viewer, CancellationToken.None);

        Assert.EndsWith("&head=false", asked, StringComparison.Ordinal);
        Assert.Null(read!.Head);
    }

    [Fact]
    public async Task AnAddressWithNoSpace_IsNoSchedule() =>
        Assert.Null(await Reader(_ => ScriptedServer.Json(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}")).ReadAsync("nobody", Day, Day.AddDays(7), true, Viewer, CancellationToken.None));

    [Fact]
    public async Task ARefusal_IsTheApisOwn()
    {
        var refused = await Assert.ThrowsAsync<FirstPartyApiException>(() =>
            Reader(_ => ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}")).ReadAsync("syntez", Day, Day.AddDays(7), true, Viewer, CancellationToken.None));

        Assert.Equal("rate_limited", refused.Error);
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);
}
