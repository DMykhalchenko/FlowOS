// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.ClientHttp;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Help;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14041 — the help over HTTP.
public sealed class HttpHelpLibraryClientTests
{
    private static (HttpHelpLibraryClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpHelpLibraryClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task TheLibrary_IsReadBackWhole()
    {
        var library = new HelpLibrary(
            [new("create-series", "Як створити серію", HelpRole.Teaching, "Розклад", "/calendar", 1, new(2026, 11, 9), ["book-a-class"], [new(1, "Крок", "Текст", "/me/feed?group=actual", [new(390, "dark", "create-series/1-390-dark.jpg", 780, 600, new(1, 2, 3, 4))])], "Вступ")],
            true);
        var (client, server) = Build(HttpStatusCode.OK, Sent(library));

        Assert.Equal(Sent(library), Sent(await client.ReadAsync(CancellationToken.None)));
        Assert.Equal((HttpMethod.Get, "/api/me/help"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task AnAnswer_IsToldOfItsArticle()
    {
        var (client, server) = Build(HttpStatusCode.NoContent, "");

        await client.VoteAsync("create-series", false, CancellationToken.None);

        Assert.Equal((HttpMethod.Post, "/api/me/help/create-series/vote"), (server.Seen.Single().Method, server.Seen.Single().Path));
        Assert.Equal("""{"helpful":false}""", server.Seen.Single().Body);
    }

    [Fact]
    public async Task ARefusal_ThrowsTheServersAnswer()
    {
        var (client, _) = Build(HttpStatusCode.Unauthorized, """{"error":"invalid_token"}""");

        Assert.Equal(HttpStatusCode.Unauthorized, (await Assert.ThrowsAsync<FirstPartyApiException>(() => client.ReadAsync(CancellationToken.None))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Assert.ThrowsAsync<FirstPartyApiException>(() => client.VoteAsync("a", true, CancellationToken.None))).Status);
    }
}
