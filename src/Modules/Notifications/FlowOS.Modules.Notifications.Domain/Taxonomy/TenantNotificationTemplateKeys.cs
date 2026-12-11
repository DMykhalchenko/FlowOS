// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-339 item 3 (#7628) — the notices a space's owner gets about the space itself, as opposed to the Pro subscription's
// own (`platform.subscription.*`).
public static class TenantNotificationTemplateKeys
{
    // The platform operator suspended the space. The notice carries no cause: the operator's free text is for the operator
    // and the audit trail (DEC-296 K-T2), and the owner reads the closed reason on the page the suspended space opens.
    public const string Suspended = "platform.tenant.suspended";
}
