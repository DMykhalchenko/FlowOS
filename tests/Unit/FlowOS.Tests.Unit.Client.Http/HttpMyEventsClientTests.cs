// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Components.Pages.Notifications;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Notifications;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13850 — «Події» over HTTP.
public sealed class HttpMyEventsClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    [Fact]
    public async Task TheEvents_AreReadBack_InTheLanguageOfTheInterface()
    {
        var id = Guid.NewGuid();
        var sent = new MyEvent(id, MyEventKind.Notification, new DateTimeOffset(2027, 1, 12, 10, 0, 0, TimeSpan.Zero), false, "offer", "₴", null, "Олена", "оплачено", true, null,
            [new EventDeliveryLine(EventDeliveryState.Retrying, "Ще надсилаємо", ["Немає зв'язку"])], true,
            Detail: new EventDetailModel("₴", "Оплата", "Подія", null, [new EventDetailFact("Що", "Йога")], "/me/event/1", "До заняття", id));
        string? language = null;
        var server = new ScriptedServer(request =>
        {
            language = request.Headers.AcceptLanguage.ToString();
            return ScriptedServer.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new[] { sent }, FirstPartyJson.Options));
        });
        var before = CultureInfo.CurrentUICulture;
        IReadOnlyList<MyEvent> read;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            read = await Build(server).GetAsync(Anyone, CancellationToken.None);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }

        Assert.Equal(JsonSerializer.Serialize(sent, FirstPartyJson.Options), JsonSerializer.Serialize(Assert.Single(read), FirstPartyJson.Options));
        Assert.Equal("uk", language);
        Assert.Equal("/api/me/events", server.Seen.Single().Path);
    }

    [Fact]
    public async Task TheCount_IsReadBack()
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(HttpStatusCode.OK, "{\"count\":7}"));

        Assert.Equal(7, await Build(server).CountNewAsync(Anyone, CancellationToken.None));
        Assert.Equal("/api/me/events/unread", server.Seen.Single().Path);
    }

    [Fact]
    public async Task EveryChange_HasItsOwnAddress()
    {
        var id = Guid.NewGuid();
        var server = new ScriptedServer(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var client = Build(server);

        await client.ReadAllAsync(Anyone, CancellationToken.None);
        await client.ReadAsync(Anyone, id, CancellationToken.None);
        await client.HideAsync(Anyone, id, CancellationToken.None);

        Assert.Equal([(HttpMethod.Post, "/api/me/events/read"), (HttpMethod.Post, $"/api/me/events/{id}/read"), (HttpMethod.Delete, $"/api/me/events/{id}")],
            server.Seen.Select(s => (s.Method, s.Path)));
    }

    [Fact]
    public async Task ARefusal_Throws()
    {
        var client = Build(new ScriptedServer(_ => ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}")));

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Assert.ThrowsAsync<FirstPartyApiException>(() => client.GetAsync(Anyone, CancellationToken.None))).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Assert.ThrowsAsync<FirstPartyApiException>(() => client.HideAsync(Anyone, Guid.NewGuid(), CancellationToken.None))).Status);
    }

    private static HttpMyEventsClient Build(ScriptedServer server) => new(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") });
}
