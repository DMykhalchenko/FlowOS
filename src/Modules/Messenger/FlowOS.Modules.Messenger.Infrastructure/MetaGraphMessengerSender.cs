// SPDX-License-Identifier: Apache-2.0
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

        return await MetaSendApi
            .PostAsync(_http, _options.GraphApiBaseUrl, pageId, accessToken, psid, template, isWithinMessagingWindow, cancellationToken)
            .ConfigureAwait(false);
    }
}
