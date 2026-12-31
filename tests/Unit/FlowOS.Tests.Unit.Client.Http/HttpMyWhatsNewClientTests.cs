// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.FirstParty;
using FlowOS.Web.WhatsNew;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13970 — «Що нового» over HTTP.
public sealed class HttpMyWhatsNewClientTests
{
    private static readonly PlatformActorId Me = new(Guid.NewGuid());

    private static (HttpMyWhatsNewClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpMyWhatsNewClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task TheChangelog_IsReadBackWhole()
    {
        var news = new MyWhatsNew([new("2026-W41", new(2026, 10, 5), new(2026, 10, 11), [new(ChangelogAudience.Studio, "Заміна ведучого", 9)])], ["2026-W40"], [ChangelogAudience.Client], new(2026, 10, 7));
        var (client, server) = Build(HttpStatusCode.OK, Sent(news));

        Assert.Equal(Sent(news), Sent(await client.GetAsync(Me, CancellationToken.None)));
        Assert.Equal((HttpMethod.Get, "/api/me/whats-new"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task AVisit_IsToldWithoutAnId()
    {
        var (client, server) = Build(HttpStatusCode.NoContent, "");

        await client.MarkViewedAsync(Me, CancellationToken.None);

        Assert.Equal((HttpMethod.Post, "/api/me/whats-new/viewed"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task ARefusal_ThrowsTheServersAnswer()
    {
        var (client, _) = Build(HttpStatusCode.Unauthorized, """{"error":"invalid_token"}""");

        Assert.Equal(HttpStatusCode.Unauthorized, (await Assert.ThrowsAsync<FirstPartyApiException>(() => client.GetAsync(Me, CancellationToken.None))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Assert.ThrowsAsync<FirstPartyApiException>(() => client.MarkViewedAsync(Me, CancellationToken.None))).Status);
    }
}
