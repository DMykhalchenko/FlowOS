// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

/// <summary>
/// The networks a practitioner may publish a link to on their public page (#5514). Declared in the
/// canon render order (docs/ui/pages/p/[slug]/spec.md → Соцмережі), which is what the projection and the
/// editor both iterate — so the order lives here once rather than in each of them.
/// </summary>
/// <remarks>
/// Persisted BY NAME, not by ordinal: <see cref="PractitionerProfileConfiguration"/> serializes each link
/// as <c>{ Network: "Instagram", Url: "…" }</c> inside the profile's jsonb column. That is why a value may
/// be inserted mid-list here — the append-only rule in AGENTS.md binds an ordinal-persisted enum, and this
/// one is not. Renaming a member IS breaking, and would need a read-side fallback.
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
