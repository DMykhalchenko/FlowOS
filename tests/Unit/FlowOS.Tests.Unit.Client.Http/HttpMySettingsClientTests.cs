// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Settings;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13890 — the person's settings over HTTP.
public sealed class HttpMySettingsClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly QuietHoursDto Night = new(true, new TimeOnly(22, 0), new TimeOnly(8, 0), "Europe/Kyiv", QuietHoursPassThrough.ClassChange | QuietHoursPassThrough.Message);

    private static (HttpMySettingsClient Client, ScriptedServer Server) Build(object answer, HttpStatusCode status = HttpStatusCode.OK)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, JsonSerializer.Serialize(answer, answer.GetType(), FirstPartyJson.Options)));
        return (new HttpMySettingsClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheProfile_IsReadBack_WithThePhotoOnTheServersHost()
    {
        var (client, server) = Build(new MyProfile("Марія Бондар", "Київ", "М", "/media/abc"));

        Assert.Equal(new MyProfile("Марія Бондар", "Київ", "М", "https://flowos.in.ua/media/abc"), await client.GetProfileAsync(Anyone, CancellationToken.None));
        Assert.Equal("/api/me/settings/profile", server.Seen.Single().Path);
    }

    [Fact]
    public async Task ThePhoto_GoesOutAsAFile_AndComesBackOnTheServersHost()
    {
        var (client, server) = Build(new PhotoSaved("/media/new"));

        Assert.Equal(new PhotoSaved("https://flowos.in.ua/media/new"), await client.SavePhotoAsync(Anyone, "image/jpeg", "face"u8.ToArray(), CancellationToken.None));
        Assert.Equal((HttpMethod.Put, "/api/me/settings/photo", "face"), (server.Seen.Single().Method, server.Seen.Single().Path, server.Seen.Single().Body));
    }

    [Fact]
    public async Task ARemovedPhoto_LeavesNone_AndARefusalKeepsTheOneThatStands()
    {
        var (client, server) = Build(new PhotoSaved(null));
        Assert.Equal(new PhotoSaved(null), await client.RemovePhotoAsync(Anyone, CancellationToken.None));
        Assert.Equal((HttpMethod.Delete, "/api/me/settings/photo"), (server.Seen.Single().Method, server.Seen.Single().Path));

        var (refusing, _) = Build(new PhotoSaved("/media/old", "Завелике фото."));
        Assert.Equal(new PhotoSaved("https://flowos.in.ua/media/old", "Завелике фото."), await refusing.SavePhotoAsync(Anyone, "image/png", [1], CancellationToken.None));
    }

    [Fact]
    public async Task ARefusedName_IsAnAnswer()
    {
        var (client, server) = Build(new SettingSaved("Марія", "Введіть ім’я."));

        Assert.Equal(new SettingSaved("Марія", "Введіть ім’я."), await client.SaveNameAsync(Anyone, "", CancellationToken.None));
        Assert.Equal((HttpMethod.Put, "/api/me/settings/name", "{\"value\":\"\"}"), (server.Seen.Single().Method, server.Seen.Single().Path, server.Seen.Single().Body));
    }

    [Fact]
    public async Task TheNotices_ComeBackWithTheirChannelsAndHours()
    {
        NoticeChannel[] channels = [new(NoticeChannelKind.Telegram, Guid.NewGuid(), "Лотос", false), new(NoticeChannelKind.Instagram, null, null, false, Awaiting: true)];
        var (client, _) = Build(new MyNoticeSettings(channels, Night));

        var read = await client.GetNoticesAsync(Anyone, "Europe/Kyiv", CancellationToken.None);

        Assert.Equal(channels, read.Channels);
        Assert.Equal(Night, read.QuietHours);
    }

    [Fact]
    public async Task TheHours_GoOutWithTheClockTheyAreReadBy()
    {
        var (client, server) = Build(new QuietHoursSaved(Night));

        await client.SaveQuietHoursAsync(Anyone, true, Night.Start, Night.End, "Europe/Kyiv", CancellationToken.None);
        await client.SavePassThroughAsync(Anyone, Night.PassThrough, "Europe/Kyiv", CancellationToken.None);

        Assert.Equal(["{\"isEnabled\":true,\"start\":\"22:00:00\",\"end\":\"08:00:00\",\"zone\":\"Europe/Kyiv\"}", "{\"kinds\":\"ClassChange, Message\",\"zone\":\"Europe/Kyiv\"}"], server.Seen.Select(s => s.Body));
    }

    [Fact]
    public async Task ASpentSession_Throws()
    {
        var (client, _) = Build(new { error = "rate_limited" }, HttpStatusCode.TooManyRequests);

        await Assert.ThrowsAsync<FirstPartyApiException>(() => client.ConnectAsync(Anyone, NoticeChannelKind.Telegram, Guid.NewGuid(), CancellationToken.None));
    }
}
