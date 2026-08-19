// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Ports;

// The dispatch port (#3707) — the Notifications module's outbox handlers call this without knowing
// Meta Graph API exists. templateKey names a FlowOS-side template; resolving it to the provider's own
// approved template name is the adapter's job (IMessengerTemplateRegistry), not the caller's.
public interface IMessengerSender
{
    // isWithinMessagingWindow decides messaging_type: RESPONSE (standard, no tag) inside the 24h window,
    // MESSAGE_TAG (with the template's configured tag) outside it. The caller owns the clock — it holds
    // the binding this decision is based on; the adapter only shapes the Graph API payload from it.
    Task<MessengerSendResult> SendAsync(
        TenantId tenantId,
        string psid,
        MetaPageId pageId,
        MessengerSurface surface,
        string templateKey,
        string? userLocale,
        bool isWithinMessagingWindow,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? parameters = null);
}
