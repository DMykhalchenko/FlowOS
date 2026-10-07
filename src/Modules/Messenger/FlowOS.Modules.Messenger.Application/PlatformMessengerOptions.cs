// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application;

/// #7121 / DEC-167 — the FlowOS-operated platform Facebook Page and Instagram account. **Configuration plus
/// a secret, not a database row** (owner ruling 2026-10-07), the shape <c>PlatformTelegramBotOptions</c>
/// already has: it is a single-instance operator secret, and a table would only add the question "which
/// row is the real one".
public sealed class PlatformMessengerOptions
{
    public const string SectionName = "Messenger:Platform";

    /// <summary>The Facebook Page id. A <c>page</c> webhook entry carries it as <c>entry.id</c>, and
    /// <c>m.me/&lt;id&gt;</c> resolves it.</summary>
    public string? FacebookPageId { get; set; }

    /// <summary>The Instagram professional account id (what an <c>instagram</c> webhook entry carries as
    /// <c>entry.id</c>).</summary>
    public string? InstagramAccountId { get; set; }

    /// <summary>The Instagram @username — <c>ig.me/m/&lt;username&gt;</c> needs it, the id does not
    /// resolve.</summary>
    public string? InstagramUsername { get; set; }

    /// <summary>Page access token. The secret; never logged, never in an event.</summary>
    public string? PageAccessToken { get; set; }

    /// <summary>Every part a surface needs must be present. A half-configured surface is worse than none:
    /// it mints deep links to an account that cannot answer, or receives a webhook it cannot send from.</summary>
    public bool IsConfigured(MessengerSurface surface) => surface switch
    {
        MessengerSurface.Facebook => Has(FacebookPageId) && Has(PageAccessToken),
        MessengerSurface.Instagram => Has(InstagramAccountId) && Has(Username) && Has(PageAccessToken),
        _ => false,
    };

    /// <summary>The platform account a person writes to for this surface; null when not configured.</summary>
    public MetaPageId? AccountIdFor(MessengerSurface surface) => !IsConfigured(surface)
        ? null
        : new MetaPageId(Clean(surface == MessengerSurface.Facebook ? FacebookPageId : InstagramAccountId)!);

    /// <summary>True when <paramref name="accountId"/> is the id configured for this surface — by id ALONE,
    /// whether or not the rest of the surface is configured. An entry for the platform account must never
    /// fall through to the cross-tenant studio lookup just because the token secret is not set yet: that
    /// would drop a person's code and log it as an unknown studio Page, hiding the misconfiguration.</summary>
    public bool IsPlatformAccountId(MessengerSurface surface, string accountId) =>
        Clean(surface == MessengerSurface.Facebook ? FacebookPageId : InstagramAccountId) is { } own
        && own == accountId;

    public string? DeepLink(MessengerSurface surface, string code) => !IsConfigured(surface)
        ? null
        : surface == MessengerSurface.Instagram
            ? $"https://ig.me/m/{Username}?ref={code}"
            : $"https://m.me/{Clean(FacebookPageId)}?ref={code}";

    // Values arrive from configuration and secrets, where a stray space or an @ prefix is routine: either
    // would produce a broken link or an id the webhook never matches.
    private string? Username => Clean(InstagramUsername)?.TrimStart('@');

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool Has(string? value) => Clean(value) is not null;
}
