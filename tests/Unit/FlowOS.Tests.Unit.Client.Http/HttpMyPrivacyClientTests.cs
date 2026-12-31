// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13964 — «Приватність» over HTTP.
public sealed class HttpMyPrivacyClientTests
{
    private static readonly PlatformActorId Me = new(Guid.NewGuid());
    private static readonly DateTimeOffset Day = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly MyPrivacy Section = new(new(MyPrivacyRequestState.Completed, Day), Day.AddDays(7), true, new(MyPrivacyRequestState.Rejected, Day));

    private static (HttpMyPrivacyClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpMyPrivacyClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task TheSection_IsReadBackWhole()
    {
        var (client, server) = Build(HttpStatusCode.OK, Sent(Section));

        Assert.Equal(Section, await client.GetAsync(Me, CancellationToken.None));
        Assert.Equal((HttpMethod.Get, "/api/me/privacy"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task ACopy_IsAskedForWithNothingButTheToken_AndTheSectionComesBack()
    {
        var (client, server) = Build(HttpStatusCode.OK, Sent(Section));

        Assert.Equal(Section, await client.RequestCopyAsync(Me, CancellationToken.None));
        Assert.Equal((HttpMethod.Post, "/api/me/privacy/copy"), (server.Seen.Single().Method, server.Seen.Single().Path));
        Assert.True(string.IsNullOrEmpty(server.Seen.Single().Body));
    }

    [Fact]
    public async Task ACorrection_SendsItsText_AndNamesTheConversation()
    {
        var conversation = Guid.NewGuid();
        var (client, server) = Build(HttpStatusCode.OK, Sent(new MyPrivacyCorrection(conversation)));

        Assert.Equal(conversation, (await client.CorrectAsync(Me, "Absent on 3 December", CancellationToken.None)).Conversation);
        Assert.Equal((HttpMethod.Post, "/api/me/privacy/correction", """{"text":"Absent on 3 December"}"""), (server.Seen.Single().Method, server.Seen.Single().Path, server.Seen.Single().Body));
    }

    [Fact]
    public async Task ARefusalOfTheDomain_ThrowsItsCode_AndAnyOtherTheServersAnswer()
    {
        const string pending = "privacy.request_already_pending";
        var refused = $$"""{"error":"{{pending}}"}""";
        Assert.Equal(pending, (await Assert.ThrowsAsync<InvalidOperationException>(() => Build(HttpStatusCode.Conflict, refused).Client.RequestCopyAsync(Me, CancellationToken.None))).Message);
        Assert.Equal(pending, (await Assert.ThrowsAsync<InvalidOperationException>(() => Build(HttpStatusCode.Conflict, refused).Client.CorrectAsync(Me, "Words", CancellationToken.None))).Message);

        var other = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.BadRequest, """{"error":"invalid_request"}""").Client.CorrectAsync(Me, "Words", CancellationToken.None));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (other.Status, other.Error));
    }
}
