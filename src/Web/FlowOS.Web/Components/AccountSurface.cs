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
    AppFacet ActiveFacet);
