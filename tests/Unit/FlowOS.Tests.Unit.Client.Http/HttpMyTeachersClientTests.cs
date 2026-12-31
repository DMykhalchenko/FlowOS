// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.People;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13923 — «Викладачі» over HTTP.
public sealed class HttpMyTeachersClientTests
{
    private const string Host = "https://flowos.in.ua";
    private static readonly PlatformActorId Me = new(Guid.NewGuid());
    private static readonly PlatformActorId Olena = new(Guid.NewGuid());
    private static readonly Guid Space = Guid.NewGuid();
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private static (HttpMyTeachersClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body = "")
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpMyTeachersClient(new HttpClient(server) { BaseAddress = new Uri(Host) }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task ThePage_IsReadBackWhole_WithEveryPictureAtTheServersAddress()
    {
        var teacher = new MyTeacherRowDto(Olena, "Олена", "/media/a.webp", "+380", null, true, false, ["Хатха"], Day, "Ранкова", Guid.NewGuid(), "Поділ", true, "Синтез", "olena");
        var page = new MyTeachersPageDto(
            new MyTeachersDto([teacher, teacher with { AvatarUrl = null }], [new(Space, "Синтез", "syntez", "Поділ", "l.webp"), new(Guid.NewGuid(), "Без знака")], new(true, false)),
            [new(Olena, "Олена", "olena", ["Хатха"], "/media/a.webp")], new Dictionary<Guid, DateTimeOffset> { [Space] = Day }, SettingsOnly: true);
        var (client, server) = Build(HttpStatusCode.OK, Sent(page));

        var read = await client.ReadAsync(Me, CancellationToken.None);

        Assert.Equal((HttpMethod.Get, "/api/me/teachers"), (server.Seen.Single().Method, server.Seen.Single().Path));
        Assert.Equal([$"{Host}/media/a.webp", null], read.Mine.Teachers.Select(t => t.AvatarUrl));
        Assert.Equal([$"{Host}/media/l.webp", null], read.Mine.Spaces.Select(s => s.LogoRef));
        Assert.Equal($"{Host}/media/a.webp", Assert.Single(read.Followed).PhotoUrl);
        Assert.Equal(Day, read.SpaceNext[Space]);
        Assert.True(read.SettingsOnly);

        // Nothing but the pictures differs from what the server sent.
        var plain = read with
        {
            Mine = read.Mine with
            {
                Teachers = [.. read.Mine.Teachers.Select((t, i) => t with { AvatarUrl = page.Mine.Teachers[i].AvatarUrl })],
                Spaces = [.. read.Mine.Spaces.Select((s, i) => s with { LogoRef = page.Mine.Spaces[i].LogoRef })],
            },
            Followed = page.Followed,
        };
        Assert.Equal(Sent(page), Sent(plain));
    }

    [Theory]
    [InlineData(false, "/api/me/teachers/nearby")]
    [InlineData(true, "/api/me/teachers/nearby?everywhere=true")]
    public async Task Nearby_AsksForTheCityOrForEverywhere(bool everywhere, string path)
    {
        string? asked = null;
        var body = Sent(new TeachersNearbyDto("Київ", [new(Olena.Value, "Олена", "/p/olena", false, ["Хатха"], "Синтез", true, Day, "/media/a.webp")]));
        var server = new ScriptedServer(request =>
        {
            asked = request.RequestUri!.PathAndQuery;
            return ScriptedServer.Json(HttpStatusCode.OK, body);
        });
        var client = new HttpMyTeachersClient(new HttpClient(server) { BaseAddress = new Uri(Host) });

        var read = await client.ReadNearbyAsync(Me, everywhere, CancellationToken.None);

        Assert.Equal(("Київ", $"{Host}/media/a.webp"), (read.City, Assert.Single(read.Rows).PictureUrl));
        Assert.Equal(path, asked);
    }

    [Fact]
    public async Task TheCard_AndTheSchedules_AreAskedByTheirSubject()
    {
        var card = new MyTeacherCardDto(3, Day, new("8 занять", 5, false, Day), "olena");
        var (cards, asked) = Build(HttpStatusCode.OK, Sent(card));
        Assert.Equal(card, await cards.GetCardAsync(Me, Olena, CancellationToken.None));
        Assert.Equal($"/api/me/teachers/{Olena.Value}", asked.Seen.Single().Path);

        var classes = new CatalogSubjectSchedule([new(Guid.NewGuid(), "syntez", "Синтез", "Хатха", Day, Day.AddHours(1), "Олена", 8, 3, 30000, true, false, "Зала 1")], true, false, null) { ThisWeek = 2 };
        var (client, server) = Build(HttpStatusCode.OK, Sent(classes));
        Assert.Equal(Sent(classes), Sent(await client.ReadScheduleAsync(Olena.Value, false, CancellationToken.None)));
        await client.ReadScheduleAsync(Space, true, CancellationToken.None);
        Assert.Equal([$"/api/me/teachers/{Olena.Value}/schedule", $"/api/me/teachers/spaces/{Space}/schedule"], server.Seen.Select(s => s.Path));
    }

    [Fact]
    public async Task TheWrites_NameTheTeacher_AndSayWhatChanges()
    {
        var (favorites, marked) = Build(HttpStatusCode.OK, Sent(new FollowedPractitionerRow[] { new(Olena, "Олена", PhotoUrl: "/media/a.webp") }));
        Assert.Equal($"{Host}/media/a.webp", Assert.Single(await favorites.SetFavoriteAsync(Me, Olena, true, CancellationToken.None)).PhotoUrl);
        Assert.Equal((HttpMethod.Put, $"/api/me/teachers/{Olena.Value}/favorite", "{\"favorite\":true}"), (marked.Seen.Single().Method, marked.Seen.Single().Path, marked.Seen.Single().Body));

        var (client, server) = Build(HttpStatusCode.NoContent);
        await client.SetDisclosureAsync(Me, Olena, TeacherContactDisclosureKind.Phone, false, CancellationToken.None);
        await client.SetDisclosureAsync(Me, Olena, TeacherContactDisclosureKind.Email, null, CancellationToken.None);
        await client.RemoveAsync(Me, Olena, CancellationToken.None);

        Assert.Equal(
            [
                (HttpMethod.Put, $"/api/me/teachers/{Olena.Value}/contacts/phone", "{\"show\":false}"),
                (HttpMethod.Put, $"/api/me/teachers/{Olena.Value}/contacts/email", "{\"show\":null}"),
                (HttpMethod.Delete, $"/api/me/teachers/{Olena.Value}", ""),
            ],
            server.Seen.Select(s => (s.Method, s.Path, s.Body)));
    }

    [Fact]
    public async Task ARefusalOfTheDomain_ThrowsItsCode_AndAnyOtherTheServersAnswer()
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Build(HttpStatusCode.Conflict, "{\"error\":\"relationships.channel_closed\"}").Client.RemoveAsync(Me, Olena, CancellationToken.None));
        Assert.Equal("relationships.channel_closed", refused.Message);

        var other = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}").Client.ReadAsync(Me, CancellationToken.None));
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (other.Status, other.Error));
    }
}
