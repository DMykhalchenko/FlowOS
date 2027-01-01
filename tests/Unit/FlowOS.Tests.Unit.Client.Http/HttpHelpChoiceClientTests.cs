// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Help;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14041 — what «Чим допомогти?» knows of the person, over HTTP.
public sealed class HttpHelpChoiceClientTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.From(Guid.NewGuid());

    private static (HttpHelpChoiceClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpHelpChoiceClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheClasses_AreReadBackWhole_AndOneThatIsNotThereStaysAbsent()
    {
        var choice = new HelpChoice(null, new HelpClass(Guid.NewGuid(), "Йога", new DateTimeOffset(2099, 10, 14, 15, 0, 0, TimeSpan.Zero)), HasClasses: true, Playful: true);
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(choice, FirstPartyJson.Options));

        Assert.Equal(choice, await client.GetAsync(Actor, CancellationToken.None));
        Assert.Equal((HttpMethod.Get, "/api/me/help/choice"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task ARefusal_ThrowsTheServersAnswer()
    {
        var (client, _) = Build(HttpStatusCode.Unauthorized, """{"error":"invalid_token"}""");

        await Assert.ThrowsAnyAsync<Exception>(() => client.GetAsync(Actor, CancellationToken.None));
    }
}
