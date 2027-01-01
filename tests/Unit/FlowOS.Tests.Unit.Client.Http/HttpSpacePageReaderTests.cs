// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13999 — the page of a space over HTTP.
public sealed class HttpSpacePageReaderTests
{
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Viewer = new(Guid.NewGuid());

    private static HttpSpacePageReader Reader(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new HttpClient(new ScriptedServer(answer)) { BaseAddress = new Uri("https://flowos.in.ua") });

    [Fact]
    public async Task ThePage_IsReadBackWhole_AndThePersonIsNotSent()
    {
        var teacher = new StudioPublicTeacher(Guid.NewGuid(), "Олена", null, "/media/a.webp", "olena");
        var page = new SpacePage(
            new("Синтез", "syntez", "вул. Прикладна, 1", "Київ", "+380 44 000 00 00", null, [new(Guid.NewGuid(), "Ранкова", Day, Day.AddHours(1), 10, 4, InstructorId: teacher.Id)], [teacher], [],
                LogoRef: "l.webp", GalleryImages: ["/media/g.webp"], Halls: [], RentingTeachers: [teacher]),
            null, [new("Про нас", "/pages/syntez/about")], HasLearning: true, SeekOn: true, CanPropose: true, new ClassCatalogueLink("/classes/kyiv/yoga", "Ще йога у Києві"), null, Favorite: false);
        var asked = "";

        var read = await Reader(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery}";
            return ScriptedServer.Json(HttpStatusCode.OK, Json(page));
        }).ReadAsync("синтез 1", Viewer, CancellationToken.None);

        Assert.Equal("GET /api/me/catalogue/spaces/%D1%81%D0%B8%D0%BD%D1%82%D0%B5%D0%B7%201", asked);
        Assert.Equal(Json(page), Json(read));
        Assert.Equal(2, read!.Home!.TeacherCount);
        Assert.DoesNotContain("teacherCount", Json(page), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAddressWithNoPage_IsNoPage_AndNoFavourite()
    {
        var reader = Reader(_ => ScriptedServer.Json(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}"));

        Assert.Null(await reader.ReadAsync("nobody", Viewer, CancellationToken.None));
        Assert.False(await reader.SetFavoriteAsync("nobody", Viewer, true, CancellationToken.None));
    }

    [Fact]
    public async Task TheFavourite_IsSentAsItShouldBe()
    {
        var asked = "";

        Assert.True(await Reader(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery} {request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()}";
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }).SetFavoriteAsync("syntez", Viewer, true, CancellationToken.None));

        Assert.Equal("PUT /api/me/catalogue/spaces/syntez/favorite {\"favorite\":true}", asked);
    }

    [Fact]
    public async Task ARefusal_IsTheApisOwn()
    {
        var refused = await Assert.ThrowsAsync<FirstPartyApiException>(() =>
            Reader(_ => ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}")).ReadAsync("syntez", Viewer, CancellationToken.None));

        Assert.Equal("rate_limited", refused.Error);
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);
}
