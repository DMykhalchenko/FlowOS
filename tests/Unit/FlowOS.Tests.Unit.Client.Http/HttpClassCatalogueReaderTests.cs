// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.ClientHttp;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.FirstParty;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13990 — «Заняття» over HTTP.
public sealed class HttpClassCatalogueReaderTests
{
    private static readonly DateTimeOffset Day = new(2090, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly ClassCatalogueTarget Podil = new("kyiv", "yoga", "podil");

    private static readonly ClassCataloguePageContent Content = new(
        Podil, [new ClassCatalogueRow(Guid.NewGuid(), Day, Day.AddHours(1), "Ранкова", "yoga", "Олена", "syntez", "Синтез", "вул. Сагайдачного, 12", 35_000, false, "Hatha", 3, 15_000, Guid.NewGuid(), "olena")], 1, 1, 35_000);

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    private static async Task<(T? Read, string Asked)> AskAsync<T>(HttpStatusCode status, string answer, Func<HttpClassCatalogueReader, Task<T?>> ask) where T : class
    {
        var asked = "";
        var server = new ScriptedServer(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery}";
            return ScriptedServer.Json(status, answer);
        });
        return (await ask(new HttpClassCatalogueReader(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") })), asked);
    }

    [Fact]
    public async Task APage_IsAskedByItsPlace_AndReadBackWhole()
    {
        var resolution = new ClassCatalogueResolution(Podil, ClassCataloguePageState.Indexable, 10, 3);
        var page = new ClassCataloguePageData(resolution, Content, [resolution, resolution with { Target = Podil.WithoutDistrict }], new Dictionary<string, int> { ["/classes/kyiv/yoga"] = 4 },
            new Dictionary<string, string> { ["podil"] = "yoga-na-podoli" }, true);

        var (read, asked) = await AskAsync(HttpStatusCode.OK, Json(page), r => r.ReadPageAsync(Podil, CancellationToken.None));

        Assert.Equal("GET /api/me/classes?city=kyiv&group=yoga&district=podil", asked);
        Assert.Equal(Json(page), Json(read));
        Assert.Equal((Podil, "/classes/kyiv/yoga/podil", 4), (read!.Resolution.Target, read.Resolution.CanonicalPath, read.Spaces["/classes/kyiv/yoga"]));
    }

    [Fact]
    public async Task TheCalendarOfTheRoot_IsAskedWithNoPlace()
    {
        var (read, asked) = await AskAsync(HttpStatusCode.OK, Json(Content), r => r.ReadCalendarAsync(new(null, null), CancellationToken.None));

        Assert.Equal("GET /api/me/classes/calendar", asked);
        Assert.Equal(Json(Content), Json(read));
    }

    [Theory]
    [InlineData(ClassCataloguePeekKind.Teacher, "GET /api/me/classes/peek?teacher=olena%26co")]
    [InlineData(ClassCataloguePeekKind.Space, "GET /api/me/classes/peek?space=olena%26co")]
    public async Task APreview_IsAskedByTheOneWhoseItIs(ClassCataloguePeekKind kind, string path)
    {
        var peek = new ClassCataloguePeek(new ClassCataloguePeekTeacher("Олена", "Київ", 9, ["Hatha"], true, [new("kyiv", "podil")], "o.webp"), null, Content.Rows);

        var (read, asked) = await AskAsync(HttpStatusCode.OK, Json(peek), r => r.ReadPeekAsync(new(kind, "olena&co"), CancellationToken.None));

        Assert.Equal(path, asked);
        Assert.Equal(Json(peek), Json(read));
    }

    [Fact]
    public async Task APageThatIsNotThere_IsNothing_AndAFailureIsAFailure()
    {
        const string refusal = "{\"error\":\"not_found\"}";
        Assert.Null((await AskAsync(HttpStatusCode.NotFound, refusal, r => r.ReadPageAsync(Podil, CancellationToken.None))).Read);
        Assert.Null((await AskAsync(HttpStatusCode.NotFound, refusal, r => r.ReadPeekAsync(new(ClassCataloguePeekKind.Space, "gone"), CancellationToken.None))).Read);
        await Assert.ThrowsAnyAsync<Exception>(() => AskAsync(HttpStatusCode.InternalServerError, "{}", r => r.ReadPageAsync(Podil, CancellationToken.None)));
    }
}
