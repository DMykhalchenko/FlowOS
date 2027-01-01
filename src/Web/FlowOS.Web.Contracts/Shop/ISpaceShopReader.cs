// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Shop.Application.Queries;

namespace FlowOS.Web.Shop;

/// <summary>The shelf of a space in one read (#14019), for a screen with no server behind it: the app over the first-party API.</summary>
public interface ISpaceShopReader
{
    /// <summary>The page behind <c>/s/{slug}/shop</c>, or null when nobody is owed one at that address. A space that sells nothing has an empty shelf.</summary>
    Task<SpaceShop?> ReadAsync(string slug, PlatformActorId viewer, CancellationToken cancellationToken);
}

/// <param name="Photo">The picture of the space, drawn beside the shelf on a wide screen.</param>
public sealed record SpaceShop(string SpaceName, IReadOnlyList<ProductDto> Products, string? Photo = null, double? PhotoFocusX = null, double? PhotoFocusY = null);
