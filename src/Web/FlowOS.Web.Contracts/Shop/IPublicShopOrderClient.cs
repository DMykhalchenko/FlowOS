// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Shop.Application.Queries;

namespace FlowOS.Web.Shop;

/// <summary>What the sheet shows as chosen. The price is carried so that a price changed meanwhile is told, never silently charged.</summary>
/// <param name="Order">The name the sheet gave the order: pressed again after an answer that was lost on the way, a signed-in person gets the order already placed, not a second one (#14019).</param>
public sealed record ShopOrderChoice(string Slug, Guid ProductId, int Quantity, long ShownPriceKopecks, Guid? Order = null);

/// <summary>Where the order is picked up, and — for a signed-in person — whose name and number the space will see.</summary>
public sealed record ShopOrderTerms(string? PickupAddress, string? RecipientName, string? RecipientPhone);

public sealed record ShopOrderPlaced(string ProductName, int Quantity, long TotalKopecks, DateTimeOffset HeldUntilUtc);

/// <summary>
/// Exactly one of the two outcomes: <see cref="Placed"/>, or a <see cref="Refusal"/> code. <see cref="Current"/> is the product as it
/// stands now when the refusal is about the product itself (null there means it left the shelf).
/// </summary>
public sealed record ShopOrderResult(
    ShopOrderPlaced? Placed, string? Refusal = null, ProductDto? Current = null, int? AttemptsLeft = null);

/// <summary>A null <see cref="Refusal"/> means the code is on its way to <see cref="Phone"/>.</summary>
public sealed record ShopOrderCodeResult(
    string? Phone, string? Refusal = null, ProductDto? Current = null, int? RetryAfterSeconds = null);

// #13749 (D36-M2) — an order placed from the public shop: picked up and paid at the reception, by a guest whose phone a code proved, or
// by a signed-in person. It signs nobody in and takes no money.
public interface IPublicShopOrderClient
{
    /// <summary>Null when the space does not exist.</summary>
    Task<ShopOrderTerms?> GetTermsAsync(string slug, PlatformActorId? person, CancellationToken cancellationToken);

    /// <summary>Checks the name and the product before the code is sent, so no code is spent on an order that cannot be placed.</summary>
    Task<ShopOrderCodeResult> SendCodeAsync(
        ShopOrderChoice choice, string? fullName, string? phone, CancellationToken cancellationToken);

    /// <summary>
    /// A right code stays good for this phone, in this circuit, until an order is placed with it: a product that ran out in between is
    /// corrected without a second code (pass a null <paramref name="code"/> then).
    /// </summary>
    Task<ShopOrderResult> PlaceAsGuestAsync(
        ShopOrderChoice choice, string? fullName, string? phone, string? code, CancellationToken cancellationToken);

    Task<ShopOrderResult> PlaceAsPersonAsync(ShopOrderChoice choice, PlatformActorId person, CancellationToken cancellationToken);
}
