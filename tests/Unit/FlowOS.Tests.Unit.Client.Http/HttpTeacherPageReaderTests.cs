// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13988 — the page of a teacher over HTTP.
public sealed class HttpTeacherPageReaderTests
{
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private static HttpTeacherPageReader Reader(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new HttpClient(new ScriptedServer(answer)) { BaseAddress = new Uri("https://flowos.in.ua") });

    [Fact]
    public async Task ThePage_IsReadBackWhole_AndThePersonIsNotSent()
    {
        var viewer = Guid.NewGuid();
        var page = new TeacherPage(
            new(Guid.NewGuid(), Guid.NewGuid(), "Олена", "olena", [new DisciplineDto("Хатха", "Yoga", "Wood")], [], null),
            "a.webp",
            [new(Guid.NewGuid(), "syntez", "Синтез", "Ранкова", Day, Day.AddHours(1))],
            [new("Синтез", "syntez", "l.webp")],
            [], ["Для початківців"], "olena.yoga", 48, true, [new(Guid.NewGuid(), "Базовий", 4, false, 30, 80_000, true, PlanScope.Group, GiftValidMonths: 6)], true, null, null, false);
        var asked = "";

        var read = await Reader(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery}";
            return ScriptedServer.Json(HttpStatusCode.OK, Json(page));
        }).ReadAsync("олена koval", new PlatformActorId(viewer), CancellationToken.None);

        Assert.Equal("GET /api/me/catalogue/teachers/%D0%BE%D0%BB%D0%B5%D0%BD%D0%B0%20koval", asked);
        Assert.Equal(Json(page), Json(read));
        Assert.Equal("https://www.instagram.com/olena.yoga/", Assert.Single(read!.ContactLinks()).Url);
    }

    [Fact]
    public async Task AnAddressWithNoPublicProfile_IsNoPage() =>
        Assert.Null(await Reader(_ => ScriptedServer.Json(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}")).ReadAsync("nobody", null, CancellationToken.None));

    [Fact]
    public async Task ARefusal_IsTheApisOwn()
    {
        var refused = await Assert.ThrowsAsync<FirstPartyApiException>(() =>
            Reader(_ => ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}")).ReadAsync("olena", null, CancellationToken.None));

        Assert.Equal("rate_limited", refused.Error);
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);
}
