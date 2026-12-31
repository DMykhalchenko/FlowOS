// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Settings;

namespace FlowOS.ClientHttp;

// IMySettingsClient over /api/me/settings (#13890). A refusal is said by the server, so a request names the language the interface is in.
public sealed class HttpMySettingsClient(HttpClient http) : IMySettingsClient
{
    public async Task<MyProfile> GetProfileAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var profile = await AskAsync<MyProfile>(HttpMethod.Get, "profile", null, cancellationToken).ConfigureAwait(false);
        return profile.PhotoSrc is { } photo && http.BaseAddress is { } host ? profile with { PhotoSrc = new Uri(host, photo).AbsoluteUri } : profile;
    }

    public Task<SettingSaved> SaveNameAsync(PlatformActorId actor, string name, CancellationToken cancellationToken) =>
        AskAsync<SettingSaved>(HttpMethod.Put, "name", new { value = name }, cancellationToken);

    public Task<SettingSaved> SaveCityAsync(PlatformActorId actor, string city, CancellationToken cancellationToken) =>
        AskAsync<SettingSaved>(HttpMethod.Put, "city", new { value = city }, cancellationToken);

    public Task<MyNoticeSettings> GetNoticesAsync(PlatformActorId actor, string timeZoneId, CancellationToken cancellationToken) =>
        AskAsync<MyNoticeSettings>(HttpMethod.Get, $"notices?zone={Uri.EscapeDataString(timeZoneId)}", null, cancellationToken);

    public Task<QuietHoursSaved> SaveQuietHoursAsync(PlatformActorId actor, bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId, CancellationToken cancellationToken) =>
        AskAsync<QuietHoursSaved>(HttpMethod.Put, "quiet-hours", new { isEnabled, start, end, zone = timeZoneId }, cancellationToken);

    public Task<QuietHoursSaved> SavePassThroughAsync(PlatformActorId actor, QuietHoursPassThrough passThrough, string timeZoneId, CancellationToken cancellationToken) =>
        AskAsync<QuietHoursSaved>(HttpMethod.Put, "quiet-hours/pass-through", new { kinds = passThrough, zone = timeZoneId }, cancellationToken);

    public Task<NoticeChannelLink> ConnectAsync(PlatformActorId actor, NoticeChannelKind channel, Guid? spaceId, CancellationToken cancellationToken) =>
        AskAsync<NoticeChannelLink>(HttpMethod.Post, "notices/link", new { channel, spaceId }, cancellationToken);

    private async Task<T> AskAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, "/api/me/settings/" + path);
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: FirstPartyJson.Options);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"/api/me/settings/{path} answered with nothing.");
    }
}
