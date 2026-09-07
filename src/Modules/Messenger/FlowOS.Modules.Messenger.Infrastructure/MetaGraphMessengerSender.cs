// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Application.Security;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Messenger.Infrastructure;

// Adapter boundary rule: the only place a Graph API request/response shape is known. Application never
// sees a provider error code or the raw HTTP response.
//
// Corrected post-review (#3725): the first version of this adapter sent a WhatsApp Cloud API payload
// (messaging_product: "whatsapp", WhatsApp's 131047/132001 error codes) despite the task, its parent
// #3680 ("Connect Facebook/Instagram"), and meta-social-blueprint.md all naming Facebook/Instagram
// Messenger — a different Graph API surface with a different request/response shape and no
// provider-hosted template copy. This version targets the actual Messenger Send API: recipient by
// PSID, a Message Tag (IMessengerTemplateRegistry.Resolve) to cross the 24h window, and FlowOS's own
// rendered text as the message body.
public sealed class MetaGraphMessengerSender : IMessengerSender
{
    // Messenger Platform error codes — see
    // developers.facebook.com/docs/messenger-platform/reference/send-api/error-codes. Code 10 covers
    // both "outside the standard messaging window" and "message tag does not permit this send", which
    // is the closest fit to OutsideWindow this port has; unmapped codes fall through to ProviderError.
    // Verify against the live Meta App at the #3710 App Review checkpoint before treating this mapping
    // as final.
    private const int ErrorCodeOutsideWindow = 10;

    private readonly HttpClient _http;
    private readonly IMessengerPageConnectionRepository _connections;
    private readonly IMessengerTemplateRegistry _templates;
    private readonly ICredentialEncryptionService _encryption;
    private readonly MetaAppOptions _options;

    public MetaGraphMessengerSender(
        HttpClient http,
        IMessengerPageConnectionRepository connections,
        IMessengerTemplateRegistry templates,
        ICredentialEncryptionService encryption,
        IOptions<MetaAppOptions> options)
    {
        _http = http;
        _connections = connections;
        _templates = templates;
        _encryption = encryption;
        _options = options.Value;
    }

    public async Task<MessengerSendResult> SendAsync(
        TenantId tenantId,
        string psid,
        MetaPageId pageId,
        MessengerSurface surface,
        string templateKey,
        string? userLocale,
        bool isWithinMessagingWindow,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        var template = _templates.Resolve(templateKey, userLocale ?? "en", parameters);
        if (template is null)
            return MessengerSendResult.Failed(MessengerSendFailureReason.TemplateNotApproved);

        var connection = await _connections.FindConnectedByTenantAsync(tenantId, surface, cancellationToken).ConfigureAwait(false);
        if (connection is null)
            return MessengerSendResult.Failed(MessengerSendFailureReason.PageNotConnected);

        var accessToken = _encryption.Decrypt(connection.PageAccessToken, tenantId);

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

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_options.GraphApiBaseUrl}/{pageId.Value}/messages")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ProviderErrorCodeMeta);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        JsonElement root;
        try
        {
            root = JsonDocument.Parse(body).RootElement;
        }
        catch (JsonException)
        {
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ClassifyProviderErrorCode(response.StatusCode));
        }

        if (root.TryGetProperty("error", out var error))
        {
            var code = error.TryGetProperty("code", out var codeProp) && codeProp.TryGetInt32(out var c) ? c : 0;
            return code switch
            {
                ErrorCodeOutsideWindow => MessengerSendResult.Failed(MessengerSendFailureReason.OutsideWindow),
                _ => MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ClassifyProviderErrorCode(response.StatusCode)),
            };
        }

        if (!response.IsSuccessStatusCode)
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ClassifyProviderErrorCode(response.StatusCode));

        var providerMessageId = root.TryGetProperty("message_id", out var idProp) ? idProp.GetString() : null;

        return providerMessageId is null
            ? MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, ClassifyProviderErrorCode(response.StatusCode))
            : MessengerSendResult.Sent(providerMessageId);
    }

    // #5024 — the classification MarkMessengerPageDegradedCommand's own doc-comment always assumed this
    // adapter would make: 401/429/503 are connection-health signals (bad/expired token, rate-limited,
    // provider outage), everything else is a generic provider fault. No HTTP status is available for a
    // transport-level failure (the request never got a response), hence the separate constant below.
    private const string ProviderErrorCodeMeta = "meta_error";

    private static string ClassifyProviderErrorCode(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.Unauthorized => "meta_401",
        HttpStatusCode.TooManyRequests => "meta_429",
        HttpStatusCode.ServiceUnavailable => "meta_503",
        _ => ProviderErrorCodeMeta,
    };
}
