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
    // Always a standard RESPONSE message, which Meta accepts only within 24 hours of the person's last message.
    // The caller holds the binding and so the clock: it does not call this once that window is closed.
    Task<MessengerSendResult> SendAsync(
        TenantId tenantId,
        string psid,
        MetaPageId pageId,
        MessengerSurface surface,
        string templateKey,
        string? userLocale,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? parameters = null);
}
