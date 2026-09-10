// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Contact;

/// <summary>
/// The networks an actor (practitioner, or a studio's <c>Tenant</c>) may publish a link to on their own
/// public page. Declared in the canon render order (docs/ui/pages/p/[slug]/spec.md → Соцмережі), which is
/// what every projection and editor iterates — so the order lives here once rather than in each of them.
/// </summary>
/// <remarks>
/// Moved here from <c>FlowOS.Modules.Practitioner.Domain.ValueObjects</c> (#5499): a studio's own links
/// live on <c>Tenant</c> (Platform module), and Practitioner/Platform must not reference each other, so the
/// shared shape belongs in BuildingBlocks rather than in either module.
///
/// Persisted BY NAME, not by ordinal — both callers serialize each link as
/// <c>{ Network: "Instagram", Url: "…" }</c> inside a jsonb column. That is why a value may be inserted
/// mid-list here — the append-only rule in AGENTS.md binds an ordinal-persisted enum, and this one is not.
/// Renaming a member IS breaking, and would silently orphan every already-stored row of that network — the
/// deserializer drops what it cannot parse, with no error anywhere (see each configuration's own note).
/// </remarks>
public enum SocialNetwork
{
    Instagram,
    Telegram,
    Facebook,
    TikTok,
    YouTube,
    Viber,

    /// <summary>Anything not on the list — a personal site, a network nobody anticipated. URL only.</summary>
    Website
}
