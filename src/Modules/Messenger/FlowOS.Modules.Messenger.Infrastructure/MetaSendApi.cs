// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Infrastructure;

// The one place a Messenger Send API request and its error envelope are shaped — shared by the studio-Page
// sender and the platform-Page sender (#7121), which differ only in WHERE the page token comes from.
internal static class MetaSendApi
{
    // Messenger Platform error codes — see
    // developers.facebook.com/docs/messenger-platform/reference/send-api/error-codes. Code 10 covers
    // both "outside the standard messaging window" and "message tag does not permit this send", which
    // is the closest fit to OutsideWindow this port has; unmapped codes fall through to ProviderError.
    // Verify against the live Meta App at the #3710 App Review checkpoint before treating this mapping
    // as final.
    private const int ErrorCodeOutsideWindow = 10;

    // #7121 — a recipient who blocked the Page or whose account is unavailable. Meta documents 551 ("this
    // person isn't available right now") and code 100 with subcode 2018001 ("no matching user found") for
    // these. NOT verified against a live Page — same caveat as code 10 above: confirm at the first real send
    // on the platform Page before relying on the mapping.
    private const int ErrorCodePersonUnavailable = 551;
    private const int ErrorCodeInvalidParameter = 100;
    private const int ErrorSubcodeNoMatchingUser = 2018001;

    // #5024 — 401/429/503 are connection-health signals (bad/expired token, rate-limited, provider outage),
    // everything else is a generic provider fault. No HTTP status is available for a transport-level failure
    // (the request never got a response), hence the separate constant.
    private const string ProviderErrorCodeMeta = "meta_error";
    private const int MaxMessageLength = 300;

    public static async Task<MessengerSendResult> PostAsync(
        HttpClient http,
        string graphApiBaseUrl,
        MetaPageId pageId,
        string accessToken,
        string psid,
        MessengerTemplate template,
        bool isWithinMessagingWindow,
        CancellationToken cancellationToken)
    {
        // Inside the window, a standard RESPONSE send carries no tag at all — Meta rejects a tag on a
        // RESPONSE message. Outside it, MESSAGE_TAG + the template's tag is the only way to reach the
        // recipient; the dispatch worker has already refused an unrecognised tag on that path.
        object payload = isWithinMessagingWindow
            ? new
            {
                recipient = new { id = psid },
                messaging_type = "RESPONSE",
                message = new { text = template.Text },
            }
            : new
            {
                recipient = new { id = psid },
                messaging_type = "MESSAGE_TAG",
                tag = template.MessageTag,
                message = new { text = template.Text },
            };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{graphApiBaseUrl}/{pageId.Value}/messages")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
                                   && !cancellationToken.IsCancellationRequested)
        {
            // A caller-side cancellation (host shutdown) is NOT a provider fault and must not read as one — it
            // would mark a Page Degraded for the process stopping. It propagates instead.
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ProviderErrorCodeMeta);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ClassifyProviderErrorCode(response.StatusCode));
        }

        using var _ = document;
        var root = document.RootElement;

        // A proxy can answer 200 with `[]` or `null`; TryGetProperty would throw on anything but an object.
        if (root.ValueKind != JsonValueKind.Object)
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ClassifyProviderErrorCode(response.StatusCode));

        if (root.TryGetProperty("error", out var error))
        {
            var code = error.TryGetProperty("code", out var codeProp) && codeProp.TryGetInt32(out var c) ? c : 0;
            var subcode = error.TryGetProperty("error_subcode", out var subProp) && subProp.TryGetInt32(out var sc) ? sc : 0;
            return code switch
            {
                ErrorCodeOutsideWindow => MessengerSendResult.Failed(MessengerSendFailureReason.OutsideWindow),
                ErrorCodePersonUnavailable => MessengerSendResult.Failed(MessengerSendFailureReason.RecipientUnreachable),
                ErrorCodeInvalidParameter when subcode == ErrorSubcodeNoMatchingUser =>
                    MessengerSendResult.Failed(MessengerSendFailureReason.RecipientUnreachable),
                _ => MessengerSendResult.Failed(
                    MessengerSendFailureReason.ProviderError,
                    ClassifyProviderErrorCode(response.StatusCode),
                    ReadDetail(response.StatusCode, error, root)),
            };
        }

        if (!response.IsSuccessStatusCode)
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ClassifyProviderErrorCode(response.StatusCode));

        var providerMessageId = root.TryGetProperty("message_id", out var idProp) ? idProp.GetString() : null;

        return providerMessageId is null
            ? MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ClassifyProviderErrorCode(response.StatusCode))
            : MessengerSendResult.Sent(providerMessageId);
    }

    private static MessengerProviderErrorDetail ReadDetail(HttpStatusCode statusCode, JsonElement error, JsonElement root)
    {
        if (error.ValueKind != JsonValueKind.Object)
            return new MessengerProviderErrorDetail((int)statusCode, null, null, null, null, null);

        int? Int(string name) => error.TryGetProperty(name, out var p) && p.TryGetInt32(out var v) ? v : null;
        string? Text(JsonElement from, string name) =>
            from.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

        var message = Text(error, "message");
        if (message is { Length: > MaxMessageLength })
            message = message[..MaxMessageLength];

        return new MessengerProviderErrorDetail((int)statusCode, Int("code"), Int("error_subcode"), Text(error, "type"), message, Text(error, "fbtrace_id"));
    }

    private static string ClassifyProviderErrorCode(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.Unauthorized => "meta_401",
        HttpStatusCode.TooManyRequests => "meta_429",
        HttpStatusCode.ServiceUnavailable => "meta_503",
        _ => ProviderErrorCodeMeta,
    };
}
