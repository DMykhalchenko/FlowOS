// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Settings;

namespace FlowOS.ClientHttp;

// IMySettingsClient over /api/me/settings (#13890). A refusal is said by the server, so a request names the language the interface is in.
public sealed class HttpMySettingsClient(HttpClient http) : IMySettingsClient
{
    // A photo of several megabytes goes up a phone's slow line.
    private static readonly TimeSpan PhotoTimeout = TimeSpan.FromMinutes(2);

    public async Task<MyProfile> GetProfileAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var profile = await AskAsync<MyProfile>(HttpMethod.Get, "profile", null, cancellationToken).ConfigureAwait(false);
        return profile with { PhotoSrc = OnHost(profile.PhotoSrc) };
    }

    public Task<SettingSaved> SaveNameAsync(PlatformActorId actor, string name, CancellationToken cancellationToken) =>
        AskAsync<SettingSaved>(HttpMethod.Put, "name", new { value = name }, cancellationToken);

    public Task<SettingSaved> SaveCityAsync(PlatformActorId actor, string city, CancellationToken cancellationToken) =>
        AskAsync<SettingSaved>(HttpMethod.Put, "city", new { value = city }, cancellationToken);

    public async Task<PhotoSaved> SavePhotoAsync(PlatformActorId actor, string contentType, byte[] photo, CancellationToken cancellationToken)
    {
        using var body = new ByteArrayContent(photo);
        body.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        var saved = await SendAsync<PhotoSaved>(HttpMethod.Put, "photo", body, PhotoTimeout, cancellationToken).ConfigureAwait(false);
        return saved with { PhotoSrc = OnHost(saved.PhotoSrc) };
    }

    public async Task<PhotoSaved> RemovePhotoAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var saved = await AskAsync<PhotoSaved>(HttpMethod.Delete, "photo", null, cancellationToken).ConfigureAwait(false);
        return saved with { PhotoSrc = OnHost(saved.PhotoSrc) };
    }

    public Task<MyNoticeSettings> GetNoticesAsync(PlatformActorId actor, string timeZoneId, CancellationToken cancellationToken) =>
        AskAsync<MyNoticeSettings>(HttpMethod.Get, $"notices?zone={Uri.EscapeDataString(timeZoneId)}", null, cancellationToken);

    public Task<QuietHoursSaved> SaveQuietHoursAsync(PlatformActorId actor, bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken cancellationToken) =>
        AskAsync<QuietHoursSaved>(HttpMethod.Put, "quiet-hours", new { isEnabled, start, end, zone = timeZoneId }, cancellationToken);

    public Task<QuietHoursSaved> SavePassThroughAsync(PlatformActorId actor, QuietHoursPassThrough passThrough, string timeZoneId, CancellationToken cancellationToken) =>
        AskAsync<QuietHoursSaved>(HttpMethod.Put, "quiet-hours/pass-through", new { kinds = passThrough, zone = timeZoneId }, cancellationToken);

    public Task<NoticeChannelLink> ConnectAsync(PlatformActorId actor, NoticeChannelKind channel, Guid? spaceId, CancellationToken cancellationToken) =>
        AskAsync<NoticeChannelLink>(HttpMethod.Post, "notices/link", new { channel, spaceId }, cancellationToken);

    private string? OnHost(string? photo) => photo is not null && http.BaseAddress is { } host ? new Uri(host, photo).AbsoluteUri : photo;

    private Task<T> AskAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken) =>
        SendAsync<T>(method, path, body is null ? null : JsonContent.Create(body, body.GetType(), options: FirstPartyJson.Options), null, cancellationToken);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, HttpContent? body, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, "/api/me/settings/" + path);
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        request.Content = body;
        if (timeout is { } allowed)
            request.Options.Set(FirstPartyTimeoutHandler.Allowed, allowed);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"/api/me/settings/{path} answered with nothing.");
    }
}
