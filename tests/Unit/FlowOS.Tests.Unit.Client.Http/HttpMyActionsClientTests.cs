// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Notifications;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13856 — «Потребує дії» over HTTP.
public sealed class HttpMyActionsClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    [Fact]
    public async Task TheActions_AreReadBack_InTheLanguageOfTheInterface()
    {
        var sent = new MyAction(MyActionKind.PaymentLimit, "limit", "80%", null, "16 з 20", "онлайн-оплат", "Тариф", Opens: true, Caption: "підпис", Note: "примітка", Figure: "300 ₴",
            WordsFirst: true, ActionType: "PaymentAwaiting", ClassId: Guid.NewGuid(), Href: "/settings");
        string? language = null;
        var server = new ScriptedServer(request =>
        {
            language = request.Headers.AcceptLanguage.ToString();
            return ScriptedServer.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new[] { sent }, FirstPartyJson.Options));
        });
        var before = CultureInfo.CurrentUICulture;
        IReadOnlyList<MyAction> read;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            read = await Build(server).GetAsync(Anyone, CancellationToken.None);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }

        Assert.Equal(sent, Assert.Single(read));
        Assert.Equal("uk", language);
        Assert.Equal("/api/me/actions", server.Seen.Single().Path);
    }

    [Fact]
    public async Task ARefusal_Throws()
    {
        var client = Build(new ScriptedServer(_ => ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}")));

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Assert.ThrowsAsync<FirstPartyApiException>(() => client.GetAsync(Anyone, CancellationToken.None))).Status);
    }

    private static HttpMyActionsClient Build(ScriptedServer server) => new(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") });
}
