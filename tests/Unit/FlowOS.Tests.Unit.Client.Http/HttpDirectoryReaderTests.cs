// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Platform;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13973 — «Знайти» over HTTP.
public sealed class HttpDirectoryReaderTests
{
    private static readonly Guid Olena = Guid.NewGuid();
    private static readonly Guid Space = Guid.NewGuid();
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private static async Task<(T Read, string Asked, string? Sent)> AskAsync<T>(T answer, Func<HttpDirectoryReader, Task<T>> ask)
    {
        string asked = "";
        string? sent = null;
        var server = new ScriptedServer(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery}";
            sent = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
            return ScriptedServer.Json(HttpStatusCode.OK, Json(answer));
        });
        return (await ask(new HttpDirectoryReader(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") })), asked, sent);
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task TheFilters_AreReadBackWhole_AndThePersonIsNotSent()
    {
        var options = new DirectoryOptions(true, true, ["Київ"], "Львів", "Kyiv",
            [new("comfort", "Зручності", "Comfort", [new CatalogueEntry("amenity.shower", CatalogueKind.Amenity, "Душ", "Shower", "comfort", ["душова"], Pinned: 1)])],
            [new("movement", "Рух", "Movement", ["Хатха"])]);

        var (read, asked, _) = await AskAsync(options, r => r.ReadOptionsAsync(new PlatformActorId(Olena), CancellationToken.None));

        Assert.Equal("GET /api/me/catalogue", asked);
        Assert.Equal(Json(options), Json(read));
    }

    [Fact]
    public async Task TheTeachers_AreAskedWithTheFilters_AndReadBackWhole()
    {
        var teachers = new DirectoryTeachers([new(Guid.NewGuid(), "Олена", "olena", [new("Хатха", "Wood")], Olena, "Київ", 2015, "m.webp", 0.2, 0.9)], new Dictionary<Guid, string> { [Olena] = "a.webp" }, true);

        var (read, asked, sent) = await AskAsync(teachers, r => r.ReadTeachersAsync(new(["Хатха", "Цигун"], "Київ", "оле", 24), CancellationToken.None));

        Assert.Equal("POST /api/me/catalogue/teachers", asked);
        Assert.Equal(Json(new DirectoryTeachersRequest(["Хатха", "Цигун"], "Київ", "оле", 24)), sent);
        Assert.Equal(Json(teachers), Json(read));
        Assert.Equal("a.webp", read.Faces[Olena]);
    }

    [Fact]
    public async Task TheSpaces_AreAskedWithTheFilters_AndReadBackWhole()
    {
        var spaces = new DirectorySpaces([new StudioDirectoryListItemDto("Синтез", "syntez", "Київ", "l.webp", Space, "/media/c.webp", 0.1, 0.3)], false);

        var (read, asked, sent) = await AskAsync(spaces, r => r.ReadSpacesAsync(new(["amenity.shower"], [], null, 48), CancellationToken.None));

        Assert.Equal("POST /api/me/catalogue/spaces", asked);
        Assert.Equal(Json(new DirectorySpacesRequest(["amenity.shower"], [], null, 48)), sent);
        Assert.Equal(spaces.Rows, read.Rows);
    }

    [Theory]
    [InlineData(null, "GET /api/me/catalogue/totals")]
    [InlineData("Київ & Ко", "GET /api/me/catalogue/totals?locality=%D0%9A%D0%B8%D1%97%D0%B2%20%26%20%D0%9A%D0%BE")]
    public async Task TheTotals_AnswerForTheCity(string? city, string path)
    {
        var (read, asked, _) = await AskAsync(new DirectoryTotals(171, 77), r => r.ReadTotalsAsync(city, CancellationToken.None));

        Assert.Equal((path, 171, 77), (asked, read.Teachers, read.Spaces));
    }

    [Fact]
    public async Task TheSchedule_IsKeyedByWhatWasAsked()
    {
        var next = new CatalogClass(Guid.NewGuid(), "syntez", "Синтез", "Ранкова", Day, Day.AddHours(1), "Олена", 8, 3, 40000, false, true);
        var schedule = new CatalogSchedule(new Dictionary<Guid, CatalogSubjectSchedule> { [Olena] = new([next], false, true, null) { ThisWeek = 2 } },
            new Dictionary<Guid, CatalogSubjectSchedule> { [Space] = new([], false, false, new CatalogRental(2, 20, 30000, 4, [])) });

        var (read, asked, sent) = await AskAsync(schedule, r => r.ReadScheduleAsync(new([Olena], [Space]), CancellationToken.None));

        Assert.Equal("POST /api/me/catalogue/schedule", asked);
        Assert.Equal(Json(new DirectoryScheduleRequest([Olena], [Space])), sent);
        Assert.Equal(next, Assert.Single(read.ByActor[Olena].Nearest));
        Assert.Equal(2, read.ByActor[Olena].ThisWeek);
        Assert.Equal(4, read.ByTenant[Space].Rental!.FreeHoursToday);
    }

    [Fact]
    public async Task ARefusal_IsTheApisOwn()
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}"));
        var reader = new HttpDirectoryReader(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") });

        var refused = await Assert.ThrowsAsync<FirstPartyApiException>(() => reader.ReadTotalsAsync(null, CancellationToken.None));

        Assert.Equal("rate_limited", refused.Error);
    }
}
