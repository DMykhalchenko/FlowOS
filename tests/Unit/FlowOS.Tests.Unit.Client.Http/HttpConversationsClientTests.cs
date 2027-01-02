// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.ClientHttp;
using FlowOS.Web.Conversations;
using FlowOS.Web.FirstParty;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13892 — the messages over HTTP.
public sealed class HttpConversationsClientTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task TheRows_KeepWhatTheServerSaid_AndAPhotoGetsAWholeAddress()
    {
        var row = new ConversationRow(Id, ConversationCounterpartKind.Space, Guid.NewGuid(), "Простір", ConversationRelation.None, null, null, DateTimeOffset.UnixEpoch, 2, false,
            new ConversationLastMessage(Guid.NewGuid(), "Олена", false, null, "привіт", false, DateTimeOffset.UnixEpoch), "faces/a.webp");

        var read = await Build(Ok(new[] { row, row with { CounterpartAvatarRef = null } })).ListAsync(Me, [], CancellationToken.None);

        Assert.Equal([row with { CounterpartAvatarRef = "https://flowos.in.ua/media/faces/a.webp" }, row with { CounterpartAvatarRef = null }], read.Value!);
    }

    [Fact]
    public async Task ADomainRefusal_IsGivenAsItsCode_AndAMissingConversationAsNotFound()
    {
        var refused = await Build(Refuse(HttpStatusCode.Conflict, "conversations.no_basis")).SendAsync(Me, null, Id, "привіт", null, CancellationToken.None);
        var missing = await Build(Refuse(HttpStatusCode.NotFound, "not_found")).SendAsync(Me, null, Id, "привіт", null, CancellationToken.None);

        Assert.Equal((ConversationsResultKind.Refused, "conversations.no_basis"), (refused.Kind, refused.Message));
        Assert.Equal(ConversationsResultKind.NotFound, missing.Kind);
    }

    [Fact]
    public async Task ABlock_IsPut_AndTakenOffByDelete()
    {
        var asked = new List<string>();
        var server = new ScriptedServer(request =>
        {
            asked.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        Assert.Equal(ConversationsResultKind.Success, (await Build(server).SetBlockedAsync(Me, null, Id, true, CancellationToken.None)).Kind);
        Assert.Equal(ConversationsResultKind.Success, (await Build(server).SetBlockedAsync(Me, null, Id, false, CancellationToken.None)).Kind);

        Assert.Equal([$"PUT /api/me/conversations/{Id}/block", $"DELETE /api/me/conversations/{Id}/block"], asked);
    }

    [Fact]
    public async Task AComplaint_CarriesTheReasonByName_AndAnswersTheSupportConversation()
    {
        var (message, thread) = (Guid.NewGuid(), Guid.NewGuid());
        string? asked = null, body = null;
        var server = new ScriptedServer(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery}";
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{{\"id\":\"{thread}\"}}", System.Text.Encoding.UTF8, "application/json") };
        });

        var sent = await Build(server).ReportAsync(Me, null, Id, message, FlowOS.Modules.Conversations.Domain.ValueObjects.MessageReportReason.Threat, "again", CancellationToken.None);

        Assert.Equal((ConversationsResultKind.Success, thread), (sent.Kind, sent.Value));
        Assert.Equal($"POST /api/me/conversations/{Id}/reports", asked);
        using var json = JsonDocument.Parse(body!);
        Assert.Equal((message, "Threat", "again"), (json.RootElement.GetProperty("messageId").GetGuid(), json.RootElement.GetProperty("reason").GetString(), json.RootElement.GetProperty("details").GetString()));
    }

    // The shell opens the web for this one; the screen must not take it for a refusal it can say in words.
    [Fact]
    public async Task AConversationOfTheWeb_IsAFailureWithItsOwnWord()
    {
        var failure = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(Refuse(HttpStatusCode.Conflict, ConversationOpensOnWeb.Error)).OpenAsync(Me, [], Id, null, CancellationToken.None));

        Assert.Equal(ConversationOpensOnWeb.Error, failure.Error);
    }

    [Fact]
    public async Task AServerThatFails_IsNotAnEmptyAnswer() =>
        await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(Refuse(HttpStatusCode.TooManyRequests, "rate_limited")).ListAsync(Me, [], CancellationToken.None));

    [Fact]
    public async Task ASentMessage_AnswersWithItsId_AndTheOlderPageIsAskedForByItsToken()
    {
        var sent = await Build(Ok(new { id = Id })).SendAsync(Me, null, Id, "привіт", null, CancellationToken.None);
        Assert.Equal(Id, sent.Value);

        string? asked = null;
        var server = new ScriptedServer(request =>
        {
            asked = request.RequestUri!.PathAndQuery;
            return ScriptedServer.Json(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}");
        });
        await Build(server).OpenAsync(Me, [], Id, "a+b/c=", CancellationToken.None);
        Assert.Equal($"/api/me/conversations/{Id}?before=a%2Bb%2Fc%3D", asked);
    }

    // #13941 — the person is the token's: the request names only whom they write to.
    [Fact]
    public async Task ANewConversation_IsAskedForAndStartedAtItsCounterpart()
    {
        List<string> asked = [];
        var server = new ScriptedServer(request =>
        {
            asked.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            return ScriptedServer.Json(HttpStatusCode.OK, request.Method == HttpMethod.Get
                ? $"{{\"existingConversationId\":\"{Id}\",\"counterpartName\":\"Марія\"}}"
                : $"{{\"id\":\"{Id}\"}}");
        });
        var client = Build(server);
        var other = Guid.NewGuid();

        Assert.Equal(new NewConversationView(Id, "Марія", null), (await client.PrepareNewAsync(Me, null, other, CancellationToken.None)).Value);
        Assert.Equal(Id, (await client.StartAsync(Me, null, other, "привіт", CancellationToken.None)).Value);
        Assert.Equal(new NewConversationView(Id, "Марія", null), (await client.PrepareNewWithSpaceAsync(Me, other, CancellationToken.None)).Value);
        Assert.Equal(Id, (await client.StartWithSpaceAsync(Me, other, "привіт", null, CancellationToken.None)).Value);

        Assert.Equal(
            [$"GET /api/me/people/{other}/conversation", $"POST /api/me/people/{other}/messages", $"GET /api/me/spaces/{other}/conversation", $"POST /api/me/spaces/{other}/messages"],
            asked);
    }

    // #13950 — the app has no /media of its own, so the picture is addressed at the server.
    [Theory]
    [InlineData("\"faces/a.webp\"", "https://flowos.in.ua/media/faces/a.webp")]
    [InlineData("null", null)]
    public async Task ThePictureOfANewConversation_IsReadFromTheServer(string sent, string? drawn)
    {
        var client = Build(new ScriptedServer(_ => ScriptedServer.Json(HttpStatusCode.OK, $"{{\"counterpartName\":\"Марія\",\"counterpartAvatarRef\":{sent}}}")));

        Assert.Equal(drawn, (await client.PrepareNewAsync(Me, null, Id, CancellationToken.None)).Value!.CounterpartAvatarRef);
        Assert.Equal(drawn, (await client.PrepareNewWithSpaceAsync(Me, Id, CancellationToken.None)).Value!.CounterpartAvatarRef);
    }

    [Fact]
    public async Task WhatTheWebDraws_HasNoRoute()
    {
        var client = Build(Ok(Array.Empty<string>()));

        await Assert.ThrowsAsync<NotSupportedException>(() => client.StartAsync(Me, Guid.NewGuid(), Id, "привіт", CancellationToken.None));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.PrepareNewAsync(Me, Guid.NewGuid(), Id, CancellationToken.None));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.StartWithSpaceAsync(Me, Id, "привіт", new ConversationContextRef(ConversationCardKinds.Teacher, Me), CancellationToken.None));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.SendAsync(Me, Guid.NewGuid(), Id, "привіт", null, CancellationToken.None));
    }

    [Fact]
    public async Task ATeamChat_IsARowOfTheList_AndItsAddressIsNotAskedAbout()
    {
        var server = Ok(new[] { new TeamChatRow(Id, "Простір", "logos/a.webp", null, null, false, null, false, null, 1) });
        var client = new HttpTeamChatClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") });

        Assert.Equal("https://flowos.in.ua/media/logos/a.webp", Assert.Single((await client.ListAsync(Me, [], CancellationToken.None)).Value!).LogoRef);
        Assert.False(await client.IsMemberOfChatAsync(Me, Id, CancellationToken.None));
        Assert.Single(server.Seen);
    }

    private static HttpConversationsClient Build(ScriptedServer server) => new(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") });

    private static ScriptedServer Ok(object answer) => new(_ => ScriptedServer.Json(HttpStatusCode.OK, JsonSerializer.Serialize(answer, FirstPartyJson.Options)));

    private static ScriptedServer Refuse(HttpStatusCode status, string error) => new(_ => ScriptedServer.Json(status, $"{{\"error\":\"{error}\"}}"));
}
