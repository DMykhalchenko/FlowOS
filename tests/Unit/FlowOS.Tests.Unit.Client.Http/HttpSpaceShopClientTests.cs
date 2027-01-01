// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Shop;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14019 — the shop of a space and an order in it, over HTTP.
public sealed class HttpSpaceShopClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly ProductDto Mat = new(Guid.NewGuid(), "Килимок", "Equipment", 120_000, 2, true, "mat.webp");

    private static (HttpSpaceShopClient Client, ScriptedServer Server) Build(HttpStatusCode status, object body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body as string ?? JsonSerializer.Serialize(body, FirstPartyJson.Options)));
        return (new HttpSpaceShopClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheShelfAndTheTerms_AreReadBackAsTheServerWroteThem()
    {
        var shop = new SpaceShop("Простір", [Mat], "/media/one.jpg", 0.4, 0.6);
        var (shelf, server) = Build(HttpStatusCode.OK, shop);
        Assert.Equivalent(shop, await shelf.ReadAsync("простір", Anyone, CancellationToken.None), strict: true);
        Assert.Equal($"/api/me/studios/{Uri.EscapeDataString("простір")}/shop", server.Seen[0].Path);

        var terms = new ShopOrderTerms("вул. Прикладна, 1", "Олена", "+380000000000");
        var (orders, asked) = Build(HttpStatusCode.OK, terms);
        Assert.Equal(terms, await orders.GetTermsAsync("lotus", Anyone, CancellationToken.None));
        Assert.Equal("/api/me/studios/lotus/shop/terms", asked.Seen[0].Path);
    }

    [Fact]
    public async Task AnOrder_IsPutUnderItsOwnName_AndAnswersWhatWasPlaced()
    {
        var placed = new ShopOrderResult(new ShopOrderPlaced("Килимок", 2, 240_000, new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.Zero)));
        var (client, server) = Build(HttpStatusCode.OK, placed);
        var order = Guid.NewGuid();

        Assert.Equal(placed, await client.PlaceAsPersonAsync(new ShopOrderChoice("lotus", Mat.Id, 2, 120_000, order), Anyone, CancellationToken.None));

        Assert.Equal($"/api/me/studios/lotus/shop/orders/{order}", server.Seen[0].Path);
    }

    // The product as it is now comes with the refusal: the sheet is redrawn from it.
    [Fact]
    public async Task ARefusedOrder_SaysWhy_AndWhatIsLeft_AndAnyOtherFailureThrows()
    {
        var refused = new ShopOrderResult(null, "shop.product_out_of_stock", Mat);
        var choice = new ShopOrderChoice("lotus", Mat.Id, 3, 120_000, Guid.NewGuid());

        Assert.Equal(refused, await Build(HttpStatusCode.Conflict, refused).Client.PlaceAsPersonAsync(choice, Anyone, CancellationToken.None));
        await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.InternalServerError, "{\"error\":\"unexpected\"}").Client.PlaceAsPersonAsync(choice, Anyone, CancellationToken.None));
    }

    [Fact]
    public async Task NoSuchShop_IsNull_AndAGuestOrdersOnTheSite()
    {
        var client = Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}").Client;

        Assert.Null(await client.ReadAsync("lotus", Anyone, CancellationToken.None));
        Assert.Null(await client.GetTermsAsync("lotus", Anyone, CancellationToken.None));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.PlaceAsGuestAsync(new ShopOrderChoice("lotus", Mat.Id, 1, 120_000), "Olha", "0", "1", CancellationToken.None));
    }
}
