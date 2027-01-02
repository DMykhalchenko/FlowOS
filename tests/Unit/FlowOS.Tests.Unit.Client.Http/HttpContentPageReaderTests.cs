// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14059 — a page of a teacher or a space over HTTP.
public sealed class HttpContentPageReaderTests
{
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Viewer = new(Guid.NewGuid());

    private static (HttpContentPageReader Reader, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpContentPageReader(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Theory]
    [InlineData(true, "/api/me/catalogue/teachers/olena%201/pages/about")]
    [InlineData(false, "/api/me/catalogue/spaces/olena%201/pages/about")]
    public async Task ThePage_IsReadBackAsTheServerWroteIt(bool ofTeacher, string path)
    {
        var written = new WrittenPage(
            new PublicContentPageDto(
                "about", "Про мене",
                [new(Guid.NewGuid(), 1, "Gallery", null, null, null, null, null, null, null, null, null, null, null, [new GalleryItemDto("g.webp", "Зала", null)]),
                 new(Guid.NewGuid(), 2, "Cta", null, null, null, "Розклад", "/s/lotus/classes", FlowOS.Modules.ContentHub.Domain.ValueObjects.TenantFact.ScheduleUrl, null, null, null, null, null, null)],
                "Про мене", "Опис", null, "og.webp", Day)
            { TenantName = "Lotus", UpdatedAt = Day.AddDays(1) },
            "Олена");
        var (reader, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(written, FirstPartyJson.Options));

        Assert.Equivalent(written, await reader.ReadAsync(new ContentPageAddress(ofTeacher, "olena 1", "about"), Viewer, CancellationToken.None), strict: true);
        Assert.Equal(path, server.Seen[0].Path);
    }

    [Fact]
    public async Task NoPage_IsNull_AndAnyOtherFailureThrows()
    {
        var address = new ContentPageAddress(OfTeacher: false, "lotus", "about");

        Assert.Null(await Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}").Reader.ReadAsync(address, Viewer, CancellationToken.None));
        await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.InternalServerError, "{\"error\":\"unexpected\"}").Reader.ReadAsync(address, Viewer, CancellationToken.None));
    }
}
