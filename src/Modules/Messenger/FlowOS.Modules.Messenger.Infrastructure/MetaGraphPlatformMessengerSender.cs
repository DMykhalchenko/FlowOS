// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Messenger.Infrastructure;

// #7121 / DEC-167 — sends from the FlowOS-operated platform Page. The page token is configuration plus a
// secret (PlatformMessengerOptions), not a stored, tenant-keyed connection, so nothing here is decrypted and
// no tenant is involved.
public sealed class MetaGraphPlatformMessengerSender : IPlatformMessengerSender
{
    private readonly HttpClient _http;
    private readonly IMessengerTemplateRegistry _templates;
    private readonly PlatformMessengerOptions _platform;
    private readonly MetaAppOptions _meta;

    public MetaGraphPlatformMessengerSender(
        HttpClient http,
        IMessengerTemplateRegistry templates,
        PlatformMessengerOptions platform,
        IOptions<MetaAppOptions> meta)
    {
        _http = http;
        _templates = templates;
        _platform = platform;
        _meta = meta.Value;
    }

    public async Task<MessengerSendResult> SendAsync(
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

        // A PSID is valid only on the Page that received the message. If the configured account is not the one
        // this binding was made against (the operator changed it, or half of it is missing), posting would
        // carry the new token to the old account's URL — which Meta rejects as a generic error, hiding the cause.
        if (_platform.AccountIdFor(surface) is not { } own || own != pageId)
            return MessengerSendResult.Failed(MessengerSendFailureReason.PageNotConnected);

        return await MetaSendApi
            .PostAsync(_http, _meta.GraphApiBaseUrl, pageId, _platform.PageAccessToken!.Trim(), psid, template,
                isWithinMessagingWindow, cancellationToken)
            .ConfigureAwait(false);
    }
}
