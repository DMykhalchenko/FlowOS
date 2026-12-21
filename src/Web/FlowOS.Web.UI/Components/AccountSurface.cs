// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// What MainLayout has already resolved for the header and the «Акаунт» screen needs again (D46, #7655): the
// person's name and avatar, and the two gated rows. MainLayout cascades it around @Body so the page renders what
// the shell computed instead of a second round of the same profile and billing reads.
public sealed record AccountSurface(
    string DisplayName,
    string AvatarInitial,
    string? AvatarSrc,
    string? ProUpgradeHref,
    IReadOnlyList<PlatformLink> PlatformLinks,
    // The roles: those she holds (the active one among them) and those she can still activate. The role chip left the header (owner 2026-10-21); the switch and the activation rows live on «Акаунт».
    IReadOnlyList<FacetOption> HeldFacets,
    IReadOnlyList<FacetActivation> ActivatableFacets,
    AppFacet ActiveFacet,
    // «Мій публічний профіль →» (the boards Profile / NavProfile): only for one who TEACHES — a practitioner whose public page answers, `/p/{slug}`. Null for everyone else, so
    // the row is absent, not a dead link (owner 2026-10-22, #8337). Trailing and defaulted so the positional fixtures need no change.
    string? PublicProfileHref = null,
    // The crown key «Розблокувати Pro» of the «Меню» personal block (boards MeTeacherPro, DeskMenuTeacherPro, #11996): only for a teacher with no space of her own who does
    // not hold Pro, and it leads to her own plans page. A host's Pro offer is ProUpgradeHref above, which no menu board draws as a key.
    string? ProKeyHref = null)
{
    // The letter on the avatar (header and «Меню» card): the first letter of the profile's name; a person with no name yet has the first letter of the e-mail they signed in with
    // (boards TabletMenuMeNoName, MeStudent — as FlowAvatar does everywhere), and «?» only when there is neither. The sign-in name is the PHONE, whose first character is «+» — not a letter, so skipped.
    public static string InitialOf(string? name, string? email) =>
        FirstLetter(name) ?? FirstLetter(email) ?? "?";

    private static string? FirstLetter(string? text) =>
        text?.Trim().FirstOrDefault(char.IsLetter) is { } letter && letter != '\0' ? char.ToUpperInvariant(letter).ToString() : null;

    // The one rule of that link: /p/{slug} resolves only for an ACTIVE practitioner profile (#6696), so a slug alone is not enough, and a person with no profile has none.
    public static string? PublicProfileHrefOf(FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto? profile) =>
        profile is { Slug.Length: > 0 } teacher && teacher.Status == nameof(FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerStatus.Active)
            ? $"/p/{teacher.Slug}"
            : null;
}
