// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-249 D21-K1 (#7422) — the in-app notes a teacher gets about a hosting request they sent a studio: the
// studio confirmed it, declined it, or it expired unanswered at the class start. Lives in Domain for the same
// reason the other template-key catalogs do: the classification catalog (NotificationTaxonomy) and the Web
// handler that dispatches it share ONE string and cannot drift onto different ones, and an unregistered key
// would fall silently through to the generic in-app title. In-app only (no Email.<key>.* template).
public static class SlotHostingNotificationTemplateKeys
{
    public const string Confirmed = "slot_hosting.confirmed";
    public const string Declined = "slot_hosting.declined";
    public const string Expired = "slot_hosting.expired";
}
