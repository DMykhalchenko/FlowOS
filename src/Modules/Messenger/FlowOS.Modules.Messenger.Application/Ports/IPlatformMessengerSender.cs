// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Ports;

// #7121 / DEC-167 — the send port for the FlowOS-operated PLATFORM Page. It has no TenantId because there is
// none: the page token comes from PlatformMessengerOptions, not from a tenant's stored connection. Kept apart
// from IMessengerSender rather than passing a null tenant to it, so a platform send can never be mistaken for
// a studio one in a call site or a test double.
public interface IPlatformMessengerSender
{
    // Same messaging_type decision as IMessengerSender: the caller owns the clock and says whether the
    // recipient's 24 h window is open.
    Task<MessengerSendResult> SendAsync(
        string psid,
        MetaPageId pageId,
        MessengerSurface surface,
        string templateKey,
        string? userLocale,
        bool isWithinMessagingWindow,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? parameters = null);
}
