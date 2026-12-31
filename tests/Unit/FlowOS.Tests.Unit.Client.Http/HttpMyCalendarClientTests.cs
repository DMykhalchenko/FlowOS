// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.FirstParty;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13874 — the calendar over HTTP.
public sealed class HttpMyCalendarClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly DateTimeOffset From = new(2026, 12, 28, 0, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public async Task TheWindow_IsAskedForAsOneInstant_AndAPhotoGetsAWholeAddress()
    {
        string? query = null;
        string? language = null;
        var server = new ScriptedServer(request =>
        {
            query = Uri.UnescapeDataString(request.RequestUri!.Query);
            language = request.Headers.AcceptLanguage.ToString();
            return ScriptedServer.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new MyCalendar(true, [Class("faces/a.webp"), Class(null)]), FirstPartyJson.Options));
        });
        var before = CultureInfo.CurrentUICulture;
        MyCalendar read;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            read = await Build(server).GetAsync(Anyone, From, From.AddDays(7), CancellationToken.None);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }

        Assert.True(read.Creates);
        Assert.Equal(["https://flowos.in.ua/media/faces/a.webp", null], read.Classes.Select(c => c.InstructorPhotoUrl));
        Assert.Equal("?from=2026-12-27T22:00:00.0000000+00:00&to=2027-01-03T22:00:00.0000000+00:00", query);
        Assert.Equal("uk", language);
    }

    [Fact]
    public async Task TheFollowedClasses_HaveTheirOwnRoute()
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new[] { Class("faces/a.webp") }, FirstPartyJson.Options)));

        var read = await Build(server).GetFollowedAsync(Anyone, From, From.AddDays(7), CancellationToken.None);

        Assert.Equal("https://flowos.in.ua/media/faces/a.webp", Assert.Single(read).InstructorPhotoUrl);
        Assert.Equal("/api/me/calendar/followed", server.Seen.Single().Path.Split('?')[0]);
    }

    [Fact]
    public async Task ARefusal_Throws()
    {
        var client = Build(new ScriptedServer(_ => ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}")));

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Assert.ThrowsAsync<FirstPartyApiException>(() => client.GetAsync(Anyone, From, From.AddDays(7), CancellationToken.None))).Status);
    }

    private static CalendarClass Class(string? photo) =>
        new() { Id = Guid.NewGuid(), Title = "Йога", Kind = FeedItemKind.Schedule, FeedTime = From, StartUtc = From, EndUtc = From.AddHours(1), StudioName = "Простір", InstructorPhotoUrl = photo };

    private static HttpMyCalendarClient Build(ScriptedServer server) => new(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") });
}
