// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.ClientHttp;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Support;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13942 — «Відгук про FlowOS» over HTTP.
public sealed class HttpFeedbackClientTests
{
    private static readonly FeedbackDraft Draft = new(FeedbackKind.Complaint, "Words", "Payment", Guid.NewGuid(), HandOver: true);

    private static (HttpFeedbackClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpFeedbackClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task AReport_IsSentWhole_AndItsNumberReadBack()
    {
        var (client, server) = Build(HttpStatusCode.OK, """{"number":2041,"traceId":"7f3a91c2d4e5f60718293a4b5c6d7e8f"}""");

        Assert.Equal(new FeedbackReceipt(2041, "7f3a91c2d4e5f60718293a4b5c6d7e8f"), await client.SendAsync(Draft, CancellationToken.None));

        var seen = Assert.Single(server.Seen);
        Assert.Equal((HttpMethod.Post, "/api/me/feedback"), (seen.Method, seen.Path));
        Assert.Equal(Draft, JsonSerializer.Deserialize<FeedbackDraft>(seen.Body, FirstPartyJson.Options));
    }

    [Fact]
    public async Task ARefusal_IsAFailure()
    {
        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.BadRequest, """{"error":"invalid_request"}""").Client.SendAsync(Draft, CancellationToken.None));

        Assert.Equal("invalid_request", error.Error);
    }
}
