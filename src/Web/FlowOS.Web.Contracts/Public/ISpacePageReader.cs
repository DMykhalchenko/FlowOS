// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Public;

/// <summary>The public page of a space in one read (#13999), for a screen with no server behind it: the app over the first-party API.</summary>
public interface ISpacePageReader
{
    /// <summary>The page behind <c>/s/{slug}</c>, or null when nobody is owed one at that address.</summary>
    Task<SpacePage?> ReadAsync(string slug, PlatformActorId viewer, CancellationToken cancellationToken);

    /// <summary>Puts the space into the viewer's favourites or takes it out; false when there is no public page at that address.</summary>
    Task<bool> SetFavoriteAsync(string slug, PlatformActorId viewer, bool favorite, CancellationToken cancellationToken);
}

/// <summary>What the page draws, and nothing it does not: the app gets the same as anybody who opens the address.</summary>
/// <param name="Home">The space; null for one that is switched off.</param>
/// <param name="Off">What the visitor of a switched-off space is told; null for a working one.</param>
/// <param name="HasLearning">Whether the space has published learning plans.</param>
/// <param name="SeekOn">Whether the space can be asked for a class («Немає зручного часу?»).</param>
/// <param name="ProposeTo">The teachers who can be asked for a class, by a key of their own: the accounts behind the names are left out. The page offers it from «В обраному».</param>
/// <param name="Favorite">Whether the viewer has the space «В обраному»; null where the key is not offered: to a host of the space, and on a switched-off one.</param>
public sealed record SpacePage(
    StudioPublicHome? Home,
    PublicSpaceStatus? Off,
    IReadOnlyList<StudioContentPageLink> Pages,
    bool HasLearning,
    bool SeekOn,
    IReadOnlyList<SessionRequestRecipient> ProposeTo,
    ClassCatalogueLink? MoreClasses,
    ClassCatalogueLink? Guide,
    bool? Favorite);
