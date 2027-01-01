// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Shop;

namespace FlowOS.ClientHttp;

// The shop of a space over /api/me/studios/{slug}/shop (#14019). The person is the token's, so the actor is not sent; a guest orders on the site.
public sealed class HttpSpaceShopClient(HttpClient http) : ISpaceShopReader, IPublicShopOrderClient
{
    public Task<SpaceShop?> ReadAsync(string slug, PlatformActorId viewer, CancellationToken cancellationToken) =>
        ReadAsync<SpaceShop>(PathOf(slug), cancellationToken);

    public Task<ShopOrderTerms?> GetTermsAsync(string slug, PlatformActorId? person, CancellationToken cancellationToken) =>
        ReadAsync<ShopOrderTerms>(PathOf(slug) + "/terms", cancellationToken);

    public async Task<ShopOrderResult> PlaceAsPersonAsync(ShopOrderChoice choice, PlatformActorId person, CancellationToken cancellationToken)
    {
        var path = $"{PathOf(choice.Slug)}/orders/{choice.Order ?? Guid.NewGuid()}";
        using var response = await http.PutAsJsonAsync(
            path, new { choice.ProductId, choice.Quantity, choice.ShownPriceKopecks }, FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Conflict)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<ShopOrderResult>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }

    public Task<ShopOrderCodeResult> SendCodeAsync(ShopOrderChoice choice, string? fullName, string? phone, CancellationToken cancellationToken) => throw OnTheSite();

    public Task<ShopOrderResult> PlaceAsGuestAsync(ShopOrderChoice choice, string? fullName, string? phone, string? code, CancellationToken cancellationToken) => throw OnTheSite();

    private static NotSupportedException OnTheSite() => new("The first-party API has no order by a guest; a guest orders on the site.");

    private static string PathOf(string slug) => $"/api/me/studios/{Uri.EscapeDataString(slug)}/shop";

    private async Task<T?> ReadAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }
}
