// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using FlowOS.ClientHttp;
using FlowOS.Web.Feed;
using FlowOS.Web.FirstParty;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13900 — «Меню» over HTTP.
public sealed class HttpMenuClientTests
{
    private static readonly ClaimsPrincipal Anyone = new();

    private static (HttpMenuClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpMenuClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task ThePlaces_AreReadBackWhole_WithTheLogoOnTheServersHost()
    {
        var start = new DateTimeOffset(2027, 1, 4, 16, 0, 0, TimeSpan.Zero);
        var all = new MenuAll([new("Розклад", "/a")], [new("Огляд", "/b")], [new("money", "Гроші", "Оплати", "card", [new("Оплати", "/c", 2), new("Замовлення", "/d")])]);
        var facts = new MenuFacts(new(new("Йога", start, start.AddHours(1)), null), null, [new("План", "Марія", 3, 8, Guid.NewGuid())], 1, true, false, 4);
        var menu = new PersonMenu(new("Лотос", "logo", all, 2, true), all, true, facts, new("Київ", "maria@example.com", "/p"), true, new(3, 5), new(1, 4), null);
        var (client, server) = Build(HttpStatusCode.OK, Sent(menu));

        var read = await client.ReadAsync(Anyone, CancellationToken.None);

        Assert.Equal(Sent(menu with { Space = menu.Space! with { LogoRef = "https://flowos.in.ua/media/logo" } }), Sent(read));
        Assert.Equal(2, read.Space!.All.Tiles[0].Waiting);
        Assert.False(read.LearnProfile!.IsComplete);
        Assert.Equal("/api/me/menu", server.Seen.Single().Path);
    }

    [Fact]
    public async Task TheWordsOfASearch_StayOutOfTheAddress()
    {
        var (client, server) = Build(HttpStatusCode.OK, Sent(new[] { new MenuSearchHit("payments", "Оплати", 1, [new("Йога", DateTimeOffset.UnixEpoch, true, "/me/event/1")], "all") }));

        var hit = Assert.Single(await client.SearchAsync(Anyone, "йога", CancellationToken.None));

        Assert.Equal(("payments", "Оплати", 1, "all", "Йога", "/me/event/1"), (hit.GroupId, hit.Name, hit.Count, hit.ViewId, hit.Top[0].Title, hit.Top[0].Href));
        Assert.Equal("/api/me/menu/search", server.Seen.Single().Path);
    }

    [Fact]
    public async Task ARefusal_Throws()
    {
        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}").Client.ReadAsync(Anyone, CancellationToken.None));

        Assert.Equal(HttpStatusCode.TooManyRequests, error.Status);
    }
}
