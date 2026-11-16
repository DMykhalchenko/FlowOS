// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.Notifications;

// D42-W1 / D42-K-E2 (DEC-337, DEC-339) — a letter about a space's own matter comes from the NAME of the space: «Простір Дихання через FlowOS»;
// FlowOS speaks in its own name only for security, documents and data. The address is the platform's no-reply in both, and Reply-To stays unset.
//
// Which keys are a space's own matter is decided here by their family and not by the taxonomy: the taxonomy answers WHETHER a person may mute a
// letter, and a muted-or-mandatory letter has no bearing on whose name it carries. A family that is not listed keeps the platform's own name — the safe
// direction, since a letter that names a space it is not from is worse than one that says FlowOS.
internal static class SpaceSender
{
    private static readonly string[] SpaceFamilies = ["booking.", "class.", "attendance.", "payment.", "telegram.waitlist."];

    /// <summary>Whether the template key belongs to a family that is written in the space's name.</summary>
    internal static bool SpeaksInTheSpacesName(string templateKey) =>
        SpaceFamilies.Any(family => templateKey.StartsWith(family, StringComparison.Ordinal));

    /// <summary>
    /// «{space} через FlowOS» for a space-owned notification of such a family, or null — the platform's configured name then applies. A tenant that no
    /// longer resolves, or one with no readable name, is null too: the letter goes out as FlowOS rather than not at all.
    /// </summary>
    internal static async Task<string?> FromNameAsync(
        NotificationRequest notification, ITenantRepository? tenants, CancellationToken cancellationToken)
    {
        if (tenants is null || notification.TenantIdOrNull is not { } space || !SpeaksInTheSpacesName(notification.TemplateKey))
            return null;

        var tenant = await tenants.FindAsync(space, cancellationToken).ConfigureAwait(false);
        var name = EmailSenderName.Clean(tenant?.Name);

        return name is null ? null : StudioLessSender.Through(name);
    }
}
