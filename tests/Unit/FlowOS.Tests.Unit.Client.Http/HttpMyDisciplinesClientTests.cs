// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Student;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13938 — «Дисципліни» over HTTP.
public sealed class HttpMyDisciplinesClientTests
{
    private static readonly PlatformActorId Me = new(Guid.NewGuid());

    private static (HttpMyDisciplinesClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body = "")
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpMyDisciplinesClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task ThePage_IsReadBackWhole()
    {
        var page = new MyDisciplinesDto(["Yoga"],
            [new("movement", CatalogueKind.Discipline, "Рух і тіло", "Movement", [new("asana", "Асани", "Asana")])],
            [new("Yoga", CatalogueKind.Discipline, "Йога", "Yoga", "movement", ["хатха"], "Water", Family: "asana")]);
        var (client, server) = Build(HttpStatusCode.OK, Sent(page));

        Assert.Equal(Sent(page), Sent(await client.ReadAsync(Me, CancellationToken.None)));
        Assert.Equal((HttpMethod.Get, "/api/me/disciplines"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task ASave_SendsTheWholeChoice()
    {
        var (client, server) = Build(HttpStatusCode.NoContent);

        await client.SaveAsync(Me, ["Yoga", "Guitar"], CancellationToken.None);

        var seen = server.Seen.Single();
        Assert.Equal((HttpMethod.Put, "/api/me/disciplines", "{\"chosen\":[\"Yoga\",\"Guitar\"]}"), (seen.Method, seen.Path, seen.Body));
    }

    [Fact]
    public async Task ARefusalOfTheDomain_ThrowsItsCode_AndAnyOtherTheServersAnswer()
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Build(HttpStatusCode.Conflict, "{\"error\":\"student.too_many_disciplines\"}").Client.SaveAsync(Me, [], CancellationToken.None));
        Assert.Equal("student.too_many_disciplines", refused.Message);

        var other = await Assert.ThrowsAsync<FirstPartyApiException>(
            () => Build(HttpStatusCode.BadRequest, "{\"error\":\"invalid_request\"}").Client.SaveAsync(Me, ["x"], CancellationToken.None));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (other.Status, other.Error));
    }
}
