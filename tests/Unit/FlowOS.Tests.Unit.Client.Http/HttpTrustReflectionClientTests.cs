// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Text.Json;
using FlowOS.ClientHttp;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Student;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13864 — «Як пройшло?» over HTTP.
public sealed class HttpTrustReflectionClientTests
{
    private static readonly Guid Class = Guid.NewGuid();
    private static readonly Guid Anyone = Guid.NewGuid();

    [Fact]
    public async Task TheQuestion_IsReadBack_InTheLanguageOfTheInterface_WithWholePhotoAddresses()
    {
        var teacher = new ReflectionEdgeView(Guid.NewGuid(), ActRole.Teacher, "Олена", "знання");
        var studio = new ReflectionEdgeView(Guid.NewGuid(), ActRole.Host, "Studio", "умови", "/media/logo");
        var sent = new TrustReflectionViewModel(Class, "Yoga", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(1), "Studio", "Олена", 8, [teacher, studio], ClosingPresence.Joinable);
        string? language = null;
        var server = new ScriptedServer(request =>
        {
            language = request.Headers.AcceptLanguage.ToString();
            return Answer(sent);
        });
        var before = CultureInfo.CurrentUICulture;
        TrustReflectionViewModel? read;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            read = await Build(server).GetAsync(Anyone, Class, CancellationToken.None);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }

        Assert.Equal([teacher, studio with { PhotoSrc = "https://flowos.in.ua/media/logo" }], read!.Edges);
        Assert.Equal(sent with { Edges = read.Edges }, read);
        Assert.Equal("uk", language);
        Assert.Equal($"/api/me/reflections/{Class}", server.Seen.Single().Path);
    }

    [Fact]
    public async Task NothingToAnswer_IsNothing_AndAnotherRefusalThrows()
    {
        Assert.Null(await Build(new ScriptedServer(_ => Refusal(HttpStatusCode.NotFound, "not_found"))).GetAsync(Anyone, Class, CancellationToken.None));

        var busy = Build(new ScriptedServer(_ => Refusal(HttpStatusCode.TooManyRequests, "rate_limited")));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Assert.ThrowsAsync<FirstPartyApiException>(() => busy.GetAsync(Anyone, Class, CancellationToken.None))).Status);
    }

    [Theory]
    [InlineData(ConfirmPresenceOutcome.Confirmed)]
    [InlineData(ConfirmPresenceOutcome.NotSelfCorrectable)]
    [InlineData(ConfirmPresenceOutcome.Unavailable)]
    public async Task ThePresence_SaysWhatCameOfIt(ConfirmPresenceOutcome outcome)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(HttpStatusCode.OK, $"{{\"outcome\":\"{outcome}\"}}"));

        Assert.Equal(outcome, await Build(server).ConfirmPresenceAsync(Class, Anyone, CancellationToken.None));
        Assert.Equal((HttpMethod.Post, $"/api/me/reflections/{Class}/presence"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task AChoice_NamesWhomAndWhich_AndNeverWhoAnswers()
    {
        var subject = Guid.NewGuid();
        var server = new ScriptedServer(_ => new HttpResponseMessage(HttpStatusCode.NoContent));

        await Build(server).IssueAsync(Class, Anyone, subject, ActRole.Host, TrustSentiment.Weakened, CancellationToken.None);

        var sent = server.Seen.Single();
        Assert.Equal($"/api/me/reflections/{Class}/signals", sent.Path);
        Assert.Equal($"{{\"subject\":\"{subject}\",\"edgeKind\":\"Host\",\"sentiment\":\"Weakened\"}}", sent.Body);
    }

    // The answer to the first attempt was lost on the way: the second one is told the choice is there, and the person is not held in the sheet by it.
    [Fact]
    public async Task AChoiceStoredAlready_IsDone_AndAnotherRefusalIsNot()
    {
        await Build(new ScriptedServer(_ => Refusal(HttpStatusCode.Conflict, "already_answered"))).IssueAsync(Class, Anyone, Guid.NewGuid(), ActRole.Teacher, TrustSentiment.Strengthened, CancellationToken.None);

        var closed = Build(new ScriptedServer(_ => Refusal(HttpStatusCode.Conflict, "reflection_refused")));
        await Assert.ThrowsAsync<FirstPartyApiException>(() => closed.IssueAsync(Class, Anyone, Guid.NewGuid(), ActRole.Teacher, TrustSentiment.Strengthened, CancellationToken.None));
    }

    [Fact]
    public async Task TheFinish_IsSent_AndItsRefusalThrows()
    {
        var server = new ScriptedServer(_ => new HttpResponseMessage(HttpStatusCode.NoContent), _ => Refusal(HttpStatusCode.TooManyRequests, "rate_limited"));
        var client = Build(server);

        await client.FinishAsync(Class, Anyone, CancellationToken.None);
        await Assert.ThrowsAsync<FirstPartyApiException>(() => client.FinishAsync(Class, Anyone, CancellationToken.None));

        Assert.All(server.Seen, s => Assert.Equal((HttpMethod.Post, $"/api/me/reflections/{Class}/finish"), (s.Method, s.Path)));
    }

    [Fact]
    public async Task WhatTheClassGave_IsReadBack()
    {
        var sent = new ClassCreditView(6, [new CreditedBadgeView("П'ять візитів", null)], [new CreditedStepView("Основи", 4, 8)]);
        var server = new ScriptedServer(_ => Answer(sent), _ => Answer(ClassCreditView.None));
        var client = Build(server);

        var read = await client.GetCreditAsync(Class, Anyone, CancellationToken.None);

        Assert.Equal(6, read.StreakWeeks);
        Assert.Equal(sent.Badges, read.Badges);
        Assert.Equal(sent.StepList, read.StepList);
        Assert.True((await client.GetCreditAsync(Class, Anyone, CancellationToken.None)).IsEmpty);
    }

    private static HttpResponseMessage Answer<T>(T body) => ScriptedServer.Json(HttpStatusCode.OK, JsonSerializer.Serialize(body, FirstPartyJson.Options));

    private static HttpResponseMessage Refusal(HttpStatusCode status, string error) => ScriptedServer.Json(status, $"{{\"error\":\"{error}\"}}");

    private static HttpTrustReflectionClient Build(ScriptedServer server) => new(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") });
}
