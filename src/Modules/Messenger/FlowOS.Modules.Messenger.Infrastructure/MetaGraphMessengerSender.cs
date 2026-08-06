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
// sees a template's Meta-side name, a provider error code, or the raw HTTP response.
//
// Modelled on Meta's template-message contract (name + language, no free-text body from the caller —
// Meta serves the approved copy) because that is the only shape consistent with IMessengerSender's own
// signature: templateKey + userLocale and nothing else. Per the issue's own caveat, this should be
// confirmed against the live Meta App's actual template-approval model before this schema is treated
// as final; the error-code mapping below uses Meta's real WhatsApp Cloud API codes (131047 / 132001)
// specifically so that confirmation is a verification step, not a rewrite.
public sealed class MetaGraphMessengerSender : IMessengerSender
{
    // Meta/WhatsApp Cloud API error codes — see developers.facebook.com/docs/whatsapp/cloud-api/support/error-codes.
    private const int ErrorCodeOutsideWindow = 131047; // re-engagement message outside the 24h window
    private const int ErrorCodeTemplateNotApproved = 132001; // template name does not exist / not approved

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
        CancellationToken cancellationToken)
    {
        var templateName = _templates.Resolve(templateKey);
        if (templateName is null)
            return MessengerSendResult.Failed(MessengerSendFailureReason.TemplateNotApproved);

        var connection = await _connections.FindConnectedByTenantAsync(tenantId, surface, cancellationToken).ConfigureAwait(false);
        if (connection is null)
            return MessengerSendResult.Failed(MessengerSendFailureReason.PageNotConnected);

        var accessToken = _encryption.Decrypt(connection.PageAccessToken, tenantId);

        var payload = new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to = psid,
            type = "template",
            template = new { name = templateName, language = new { code = userLocale ?? "en_US" } },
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
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        JsonElement root;
        try
        {
            root = JsonDocument.Parse(body).RootElement;
        }
        catch (JsonException)
        {
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError);
        }

        if (root.TryGetProperty("error", out var error))
        {
            var code = error.TryGetProperty("code", out var codeProp) && codeProp.TryGetInt32(out var c) ? c : 0;
            return code switch
            {
                ErrorCodeOutsideWindow => MessengerSendResult.Failed(MessengerSendFailureReason.OutsideWindow),
                ErrorCodeTemplateNotApproved => MessengerSendResult.Failed(MessengerSendFailureReason.TemplateNotApproved),
                _ => MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError),
            };
        }

        if (!response.IsSuccessStatusCode)
            return MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError);

        var providerMessageId = root.TryGetProperty("messages", out var messages)
            && messages.ValueKind == JsonValueKind.Array
            && messages.GetArrayLength() > 0
            && messages[0].TryGetProperty("id", out var idProp)
                ? idProp.GetString()
                : null;

        return providerMessageId is null
            ? MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError)
            : MessengerSendResult.Sent(providerMessageId);
    }
}
