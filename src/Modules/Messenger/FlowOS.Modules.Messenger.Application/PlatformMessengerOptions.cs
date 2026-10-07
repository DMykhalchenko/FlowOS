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
        MessengerSurface.Instagram => Has(InstagramAccountId) && Has(InstagramUsername) && Has(PageAccessToken),
        _ => false,
    };

    /// <summary>The platform account a person writes to for this surface; null when not configured.</summary>
    public MetaPageId? AccountIdFor(MessengerSurface surface) => !IsConfigured(surface)
        ? null
        : new MetaPageId(surface == MessengerSurface.Facebook ? FacebookPageId! : InstagramAccountId!);

    /// <summary>True when <paramref name="accountId"/> is THE platform account for this surface — how the
    /// webhook tells a platform entry from a studio one.</summary>
    public bool OwnsAccount(MessengerSurface surface, string accountId) =>
        AccountIdFor(surface) is { } own && own.Value == accountId;

    public string? DeepLink(MessengerSurface surface, string code) => !IsConfigured(surface)
        ? null
        : surface == MessengerSurface.Instagram
            ? $"https://ig.me/m/{InstagramUsername}?ref={code}"
            : $"https://m.me/{FacebookPageId}?ref={code}";

    private static bool Has(string? value) => !string.IsNullOrWhiteSpace(value);
}
