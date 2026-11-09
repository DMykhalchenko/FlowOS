// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>The effective hiding levels of DEC-139 as numbers a consuming module can store without referencing Platform. The values are the contract of <c>HidingLevel</c> in Platform and are pinned to it by a test.</summary>
public static class HidingLevels
{
    public const int None = 0;

    /// <summary>CatalogueHide: gone from discover, search and the sitemap; the direct link keeps working.</summary>
    public const int Catalogue = 1;

    /// <summary>AccountLock: also gone from the feed and the public schedules.</summary>
    public const int Everywhere = 2;
}

/// <summary>
/// The actors a module's local hiding projection holds at or above a level (DEC-139 items 3, 7, 8), or the statement that it cannot say yet.
/// </summary>
/// <remarks>
/// <b>Fail closed.</b> A projection that has not been seeded by replay is <see cref="NotReady"/>, and <see cref="Hides"/> answers true for EVERY actor then:
/// the opposite failure puts a locked person on a public surface. An actor with no row is visible (nothing hides them); that is the ordinary answer while the projection is ready.
/// A caller filters IN THE DATABASE with <see cref="Hidden"/> where it can and returns nothing at all when it is not <see cref="Ready"/> — a filter applied after the query would under-fill a page.
/// </remarks>
public sealed record HiddenActorSet(bool Ready, IReadOnlyCollection<PlatformActorId> Hidden)
{
    public static HiddenActorSet NotReady { get; } = new(false, []);

    public bool Hides(PlatformActorId actor) => !Ready || Hidden.Contains(actor);
}
