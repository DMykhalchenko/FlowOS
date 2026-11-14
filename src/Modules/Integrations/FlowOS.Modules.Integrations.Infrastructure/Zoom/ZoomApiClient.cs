// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.Modules.Integrations.Application.Zoom;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Integrations.Infrastructure.Zoom;

// Typed HttpClient over Zoom's REST API, no SDK — as the Google adapters. Every failure becomes a
// ZoomApiException whose Failure says whether Zoom answered (Refused/Unauthorized/RateLimited) or the outcome
// is not known (Unknown: a timeout, a dropped connection, a 5xx). The code is OURS ("http_400"), never Zoom's
// free text, which can echo personal data. A fake HttpMessageHandler is how tests exercise this.
public sealed class ZoomApiClient : IZoomApiClient
{
    private const string TokenEndpoint = "https://zoom.us/oauth/token";
    private const string ApiBase = "https://api.zoom.us/v2";
    private const int MaxListPages = 10;

    private readonly HttpClient _http;
    private readonly ZoomOptions _options;

    public ZoomApiClient(HttpClient http, IOptions<ZoomOptions> options)
    {
        _http = http;
        _options = options.Value;
    }

    public Task<ZoomTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);
        return PostTokenAsync(
            new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirectUri },
            cancellationToken);
    }

    public Task<ZoomTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        return PostTokenAsync(
            new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken },
            cancellationToken);
    }

    public async Task<ZoomAccount> GetAccountAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, $"{ApiBase}/users/me", accessToken, body: null, cancellationToken).ConfigureAwait(false);
        var dto = await ReadAsync<UserDto>(response, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(dto.Id))
            throw new ZoomApiException(ZoomApiFailure.Refused, "no_user");

        return new ZoomAccount(dto.Id, dto.Type);
    }

    public async Task<ZoomMeeting> CreateMeetingAsync(string accessToken, ZoomMeetingSpec spec, CancellationToken cancellationToken)
    {
        var body = new
        {
            topic = spec.Topic,
            type = 2,
            start_time = spec.StartsAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
            duration = spec.DurationMinutes,
            timezone = "UTC",
            agenda = spec.Agenda,
            settings = new { approval_type = 2 },
        };

        using var response = await SendAsync(HttpMethod.Post, $"{ApiBase}/users/me/meetings", accessToken, body, cancellationToken).ConfigureAwait(false);
        var dto = await ReadAsync<MeetingDto>(response, cancellationToken).ConfigureAwait(false);
        if (dto.Id <= 0 || string.IsNullOrWhiteSpace(dto.JoinUrl))
            throw new ZoomApiException(ZoomApiFailure.Unknown, "no_meeting_in_answer");

        return new ZoomMeeting(dto.Id, dto.JoinUrl);
    }

    public async Task DeleteMeetingAsync(string accessToken, long meetingId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"{ApiBase}/meetings/{meetingId}", accessToken, body: null, cancellationToken, allowNotFound: true).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ZoomListedMeeting>> ListUpcomingMeetingsAsync(string accessToken, CancellationToken cancellationToken)
    {
        var meetings = new List<ZoomListedMeeting>();
        string? pageToken = null;
        for (var page = 0; page < MaxListPages; page++)
        {
            var url = $"{ApiBase}/users/me/meetings?type=upcoming&page_size=300"
                + (pageToken is null ? string.Empty : $"&next_page_token={Uri.EscapeDataString(pageToken)}");
            using var response = await SendAsync(HttpMethod.Get, url, accessToken, body: null, cancellationToken).ConfigureAwait(false);
            var dto = await ReadAsync<MeetingListDto>(response, cancellationToken).ConfigureAwait(false);

            foreach (var m in dto.Meetings ?? [])
                meetings.Add(new ZoomListedMeeting(m.Id, m.JoinUrl ?? string.Empty, m.Agenda ?? string.Empty));

            pageToken = dto.NextPageToken;
            if (string.IsNullOrEmpty(pageToken))
                break;
        }

        return meetings;
    }

    private async Task<ZoomTokens> PostTokenAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint) { Content = new FormUrlEncodedContent(form) };
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);

        using var response = await SendCoreAsync(request, cancellationToken).ConfigureAwait(false);
        // The token endpoint answers a refused code or refresh token with 400 (invalid_grant) — for these two
        // grants that always means «this credential is no good», i.e. Unauthorized, not a transient refusal.
        if (response.StatusCode is HttpStatusCode.BadRequest)
            throw new ZoomApiException(ZoomApiFailure.Unauthorized, "invalid_grant");

        EnsureSuccess(response);
        var dto = await ReadAsync<TokenDto>(response, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(dto.AccessToken) || string.IsNullOrWhiteSpace(dto.RefreshToken))
            throw new ZoomApiException(ZoomApiFailure.Refused, "no_token_in_answer");

        return new ZoomTokens(dto.AccessToken, dto.RefreshToken, dto.ExpiresIn > 0 ? dto.ExpiresIn : 3600);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, string accessToken, object? body, CancellationToken cancellationToken, bool allowNotFound = false)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (body is not null)
            request.Content = JsonContent.Create(body);

        HttpResponseMessage response;
        try
        {
            response = await SendCoreAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            request.Dispose();
        }

        if (allowNotFound && response.StatusCode == HttpStatusCode.NotFound)
            return response;

        try
        {
            EnsureSuccess(response);
        }
        catch
        {
            response.Dispose();
            throw;
        }

        return response;
    }

    private async Task<HttpResponseMessage> SendCoreAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new ZoomApiException(ZoomApiFailure.Unknown, "unreachable", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ZoomApiException(ZoomApiFailure.Unknown, "timeout", ex);
        }
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;

        var status = (int)response.StatusCode;
        throw response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => new ZoomApiException(ZoomApiFailure.Unauthorized, "http_401"),
            HttpStatusCode.TooManyRequests => new ZoomApiException(ZoomApiFailure.RateLimited, "http_429"),
            _ when status >= 500 => new ZoomApiException(ZoomApiFailure.Unknown, $"http_{status}"),
            _ => new ZoomApiException(ZoomApiFailure.Refused, $"http_{status}"),
        };
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken).ConfigureAwait(false)
                ?? throw new ZoomApiException(ZoomApiFailure.Unknown, "empty_answer");
        }
        catch (JsonException ex)
        {
            // The call succeeded and we cannot read what came back: for a create, that is an unknown outcome.
            throw new ZoomApiException(ZoomApiFailure.Unknown, "unreadable_answer", ex);
        }
    }

    private sealed record TokenDto(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record UserDto(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("type")] int Type);

    private sealed record MeetingDto(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("join_url")] string? JoinUrl);

    private sealed record MeetingListDto(
        [property: JsonPropertyName("next_page_token")] string? NextPageToken,
        [property: JsonPropertyName("meetings")] List<ListedMeetingDto>? Meetings);

    private sealed record ListedMeetingDto(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("join_url")] string? JoinUrl,
        [property: JsonPropertyName("agenda")] string? Agenda);
}
