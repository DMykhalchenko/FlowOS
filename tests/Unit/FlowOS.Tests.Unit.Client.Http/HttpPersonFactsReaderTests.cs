// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Shell;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13842 — the signed-in person over HTTP.
public sealed class HttpPersonFactsReaderTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    private static (HttpClient Http, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }, server);
    }

    [Fact]
    public async Task ThePerson_IsReadBack_WithThePhotoOnTheServersHost()
    {
        var sent = new PersonFacts("Марія Бондар", "М", "/media/abc", true, "Київ", "/p/maria", "maria@example.com", "/practitioner/profile", CreatesClasses: true, LeavesRequests: true);
        var (http, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        var read = await new HttpPersonFactsReader(http).ReadAsync(Anyone, CancellationToken.None);

        Assert.Equal(sent with { PhotoSrc = "https://flowos.in.ua/media/abc" }, read);
        Assert.Equal("/api/me/person", server.Seen.Single().Path);
    }

    [Fact]
    public async Task ARefusal_Throws()
    {
        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() =>
            new HttpPersonFactsReader(Build(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}").Http).ReadAsync(Anyone, CancellationToken.None));
        Assert.Equal(HttpStatusCode.TooManyRequests, error.Status);
    }
}
