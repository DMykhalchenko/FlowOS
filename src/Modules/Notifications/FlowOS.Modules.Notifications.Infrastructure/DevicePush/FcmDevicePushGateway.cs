// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Notifications.Infrastructure.DevicePush;

// IDevicePushGateway over FCM HTTP v1 (net11 3.7, #11872). What FCM said becomes what the sender must do: delivered, retry later, or the token is dead and its row goes.
// A token that is not an FCM registration token (a raw APNs token) is not this gateway's to send: it answers Retry, which keeps the row and deletes nothing.
public sealed class FcmDevicePushGateway : IDevicePushGateway, IDisposable
{
    private const string SendUrlFormat = "https://fcm.googleapis.com/v1/projects/{0}/messages:send";

    private readonly HttpClient _http;
    private readonly FcmAccessTokenProvider _tokens;
    private readonly string? _projectId;
    private readonly GoogleServiceAccount? _account;

    public FcmDevicePushGateway(HttpClient http, IOptions<FcmOptions> options, TimeProvider clock)
    {
        _http = http;
        _tokens = new FcmAccessTokenProvider(http, clock);
        var settings = options.Value;
        _projectId = settings.ProjectId;
        _account = GoogleServiceAccount.TryParse(!string.IsNullOrWhiteSpace(settings.ServiceAccountJson) ? settings.ServiceAccountJson : ReadFile(settings.ServiceAccountPath));
    }

    public void Dispose() => _tokens.Dispose();

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_projectId) && _account is not null;

    public async Task<DevicePushOutcome> SendAsync(DevicePushTarget target, DevicePushPayload payload, CancellationToken cancellationToken)
    {
        if (!IsConfigured || target.Provider != DevicePushTokenProvider.Fcm)
            return DevicePushOutcome.Retry;

        try
        {
            var access = await _tokens.GetAsync(_account!, cancellationToken).ConfigureAwait(false);
            if (access is null)
                return DevicePushOutcome.Retry;

            using var request = new HttpRequestMessage(HttpMethod.Post, string.Format(System.Globalization.CultureInfo.InvariantCulture, SendUrlFormat, Uri.EscapeDataString(_projectId!)))
            {
                Content = JsonContent.Create(Message(target, payload)),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);

            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                return DevicePushOutcome.Sent;

            if (response.StatusCode == HttpStatusCode.Unauthorized)
                _tokens.Forget();

            return await ReadErrorCodeAsync(response, cancellationToken).ConfigureAwait(false) is "UNREGISTERED" or "SENDER_ID_MISMATCH"
                ? DevicePushOutcome.TokenInvalid
                : DevicePushOutcome.Retry;
        }
        catch (HttpRequestException)
        {
            return DevicePushOutcome.Retry;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DevicePushOutcome.Retry;
        }
    }

    private static object Message(DevicePushTarget target, DevicePushPayload payload) => new
    {
        message = new
        {
            token = target.Token,
            notification = new { title = payload.Title, body = payload.Body },
            data = new Dictionary<string, string> { ["url"] = payload.Url, ["tag"] = payload.Tag },
            android = new { notification = new { tag = payload.Tag } },
        },
    };

    // The FCM error is `error.details[].errorCode` (the FcmError one) or, failing that, `error.status`; «UNREGISTERED» is the dead-token answer.
    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
            if (!body.RootElement.TryGetProperty("error", out var error))
                return null;

            if (error.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Array)
                foreach (var detail in details.EnumerateArray())
                    if (detail.TryGetProperty("errorCode", out var code) && code.GetString() is { } named)
                        return named;

            return error.TryGetProperty("status", out var status) ? status.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
