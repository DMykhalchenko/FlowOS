// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13932 — words the server chooses (a discipline, what a hall has) come in the language of the interface, so these reads name it.
public sealed class LanguageOfTheInterfaceTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public async Task TheRequests_AskForIt(string language) =>
        Assert.Equal(language, await AskedAsync(language, "[]", http => new HttpMySeekRequestsClient(http).GetAsync(Anyone, CancellationToken.None)));

    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public async Task ABookedClass_AsksForIt(string language) =>
        Assert.Equal(language, await AskedAsync(language, "null", http => new HttpBookedClassClient(http).GetAsync(Anyone, Guid.NewGuid(), CancellationToken.None)));

    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public async Task AnOpenClass_AsksForIt(string language) =>
        Assert.Equal(language, await AskedAsync(language, "null", http => new HttpOpenClassClient(http).GetAsync(Anyone, Guid.NewGuid(), CancellationToken.None)));

    // #13942 — a report opens the person's conversation with a word of the server.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public async Task AReport_AsksForIt(string language) =>
        Assert.Equal(language, await AskedAsync(language, """{"number":1}""", http => new HttpFeedbackClient(http).SendAsync(new(FlowOS.Modules.Platform.Domain.Feedback.FeedbackKind.Bug, "Words"), CancellationToken.None)));

    // #13964 — so does a request to correct the data.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public async Task ACorrectionOfTheData_AsksForIt(string language) =>
        Assert.Equal(language, await AskedAsync(language, $$"""{"conversation":"{{Guid.NewGuid()}}"}""", http => new HttpMyPrivacyClient(http).CorrectAsync(Anyone, "Words", CancellationToken.None)));

    private static async Task<string?> AskedAsync(string language, string answer, Func<HttpClient, Task> read)
    {
        string? asked = null;
        var server = new ScriptedServer(request =>
        {
            asked = request.Headers.AcceptLanguage.ToString();
            return ScriptedServer.Json(HttpStatusCode.OK, answer);
        });
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(language);
            await read(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") });
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }

        return asked;
    }
}
