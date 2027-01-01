// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #13749 (D36-M2) — a product ordered on the public shop, through the app's own graph and a real database: whose client the order lands
/// on, what is refused, and that a code is spent once and only on an order that can be placed.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class PublicShopOrderClientTests : IDisposable
{
    private const long Price = 120_000;
    private static int _phoneSeed = 1374900;

    private readonly WidgetBookingWebFactory _root;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly IServiceScope _circuit;

    public PublicShopOrderClientTests(ScenarioWorld world)
    {
        _root = new WidgetBookingWebFactory(world.ConnectionString);
        _factory = _root.WithWebHostBuilder(b =>
        {
            b.UseSetting("Release:Platform:ProLimits", "true");
            b.UseSetting("RateLimiting:BookingPhoneStandingLookup:Enabled", "false");
        });
        _circuit = _factory.Services.CreateScope();
    }

    public void Dispose()
    {
        _circuit.Dispose();
        _factory.Dispose();
        _root.Dispose();
    }

    private IPublicShopOrderClient Client => _circuit.ServiceProvider.GetRequiredService<IPublicShopOrderClient>();

    [Fact]
    public async Task AGuest_WithTheCode_GetsAWaitingOrder_OnAnUnlinkedClientOfThatSpace()
    {
        var shop = await SeedAsync(stock: 5);
        var phone = NewPhone();

        var sent = await Client.SendCodeAsync(shop.Choice(2), "Olha Koval", phone, CancellationToken.None);
        Assert.Null(sent.Refusal);
        var result = await Client.PlaceAsGuestAsync(shop.Choice(2), "Olha Koval", phone, CodeSentTo(phone), CancellationToken.None);

        Assert.Null(result.Refusal);
        Assert.Equal(("Mat", 2, 2 * Price), (result.Placed!.ProductName, result.Placed.Quantity, result.Placed.TotalKopecks));
        var order = Assert.Single(await OrdersAsync(shop));
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(order.PlacedAt + Order.PaymentWindow, result.Placed.HeldUntilUtc, TimeSpan.FromMilliseconds(1));
        Assert.Equal(3, await StockAsync(shop));
        var client = await ClientOfAsync(shop, order);
        Assert.Equal(("Olha", "Koval", phone, ClientOrigin.Guest), (client.FirstName, client.LastName, client.Phone, client.Origin));
        Assert.Null(client.LinkedActorId);
    }

    [Fact]
    public async Task AWrongCode_PlacesNothing_AndTakesNoStock()
    {
        var shop = await SeedAsync(stock: 5);
        var phone = NewPhone();
        await Client.SendCodeAsync(shop.Choice(1), "Olha", phone, CancellationToken.None);
        var wrong = CodeSentTo(phone) == "000000" ? "111111" : "000000";

        var result = await Client.PlaceAsGuestAsync(shop.Choice(1), "Olha", phone, wrong, CancellationToken.None);

        Assert.Equal("auth.phone_otp_incorrect", result.Refusal);
        Assert.Empty(await OrdersAsync(shop));
        Assert.Equal(5, await StockAsync(shop));
    }

    [Fact]
    public async Task WithNoCodeProved_NothingIsPlaced()
    {
        var shop = await SeedAsync(stock: 5);

        var result = await Client.PlaceAsGuestAsync(shop.Choice(1), "Olha", NewPhone(), null, CancellationToken.None);

        Assert.Equal(PublicShopOrderClient.CodeRequired, result.Refusal);
        Assert.Empty(await OrdersAsync(shop));
    }

    // One proof places one order: a second press after the first landed asks for a code, it does not order again.
    [Fact]
    public async Task ASecondPress_AfterTheOrderIsPlaced_DoesNotPlaceAnother()
    {
        var shop = await SeedAsync(stock: 5);
        var phone = NewPhone();
        await Client.SendCodeAsync(shop.Choice(1), "Olha", phone, CancellationToken.None);
        var code = CodeSentTo(phone);

        var first = await Client.PlaceAsGuestAsync(shop.Choice(1), "Olha", phone, code, CancellationToken.None);
        var second = await Client.PlaceAsGuestAsync(shop.Choice(1), "Olha", phone, code, CancellationToken.None);

        Assert.NotNull(first.Placed);
        Assert.Null(second.Placed);
        Assert.Single(await OrdersAsync(shop));
    }

    // The stock ran out while the code was on its way: the refusal carries what is left, the code is not spent, and fewer pieces go through.
    [Fact]
    public async Task WhenLessIsLeft_TheRefusalSaysHowMany_AndTheSameCodeStillOrdersFewer()
    {
        var shop = await SeedAsync(stock: 3);
        var phone = NewPhone();
        await Client.SendCodeAsync(shop.Choice(3), "Olha", phone, CancellationToken.None);
        var code = CodeSentTo(phone);
        await SetStockAsync(shop, 2);

        var refused = await Client.PlaceAsGuestAsync(shop.Choice(3), "Olha", phone, code, CancellationToken.None);
        var placed = await Client.PlaceAsGuestAsync(shop.Choice(2), "Olha", phone, code, CancellationToken.None);

        Assert.Equal((DomainErrorCodes.Shop.ProductOutOfStock, 2), (refused.Refusal, refused.Current!.StockCount));
        Assert.NotNull(placed.Placed);
        Assert.Equal(0, await StockAsync(shop));
    }

    [Fact]
    public async Task APriceChangedMeanwhile_IsTold_BeforeAnyCodeIsSent()
    {
        var shop = await SeedAsync(stock: 3);
        var phone = NewPhone();

        var sent = await Client.SendCodeAsync(shop.Choice(1) with { ShownPriceKopecks = Price - 1 }, "Olha", phone, CancellationToken.None);

        Assert.Equal((DomainErrorCodes.Shop.ConcurrentChange, Price), (sent.Refusal, sent.Current!.PriceKopecks));
        Assert.DoesNotContain(_root.Sms.Sent, m => m.To == phone);
    }

    [Fact]
    public async Task AProductOfOneSpace_CannotBeOrderedThroughAnother()
    {
        var shop = await SeedAsync(stock: 5);
        var other = await SeedAsync(stock: 5);
        var person = await SeedAccountAsync(NewPhone());

        var result = await Client.PlaceAsPersonAsync(shop.Choice(1) with { Slug = other.Slug }, person, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.Shop.ProductUnavailable, result.Refusal);
        Assert.Empty(await OrdersAsync(shop));
        Assert.Empty(await OrdersAsync(other));
        Assert.Equal(5, await StockAsync(shop));
    }

    [Fact]
    public async Task ASignedInPerson_OrdersWithNoCode_AsTheirOwnClient_WhoseSourceIsTheShop()
    {
        var shop = await SeedAsync(stock: 5);
        var phone = NewPhone();
        var person = await SeedAccountAsync(phone);

        var result = await Client.PlaceAsPersonAsync(shop.Choice(1), person, CancellationToken.None);

        Assert.Null(result.Refusal);
        var client = await ClientOfAsync(shop, Assert.Single(await OrdersAsync(shop)));
        Assert.Equal((person, ClientOrigin.Shop), (client.LinkedActorId!.Value, client.Origin!.Value));
        Assert.DoesNotContain(_root.Sms.Sent, m => m.To == phone);
    }

    // #14019 — the same order sent again after its answer was lost is the order already placed, though the last pieces went with it; another person cannot reach it by its name.
    [Fact]
    public async Task AnOrderSentAgainUnderItsOwnName_IsTheSameOrder_AndIsNobodyElses()
    {
        var shop = await SeedAsync(stock: 2);
        var person = await SeedAccountAsync(NewPhone());
        var other = await SeedAccountAsync(NewPhone());
        var choice = shop.Choice(2) with { Order = Guid.NewGuid() };

        var first = await Client.PlaceAsPersonAsync(choice, person, CancellationToken.None);
        var again = await Client.PlaceAsPersonAsync(choice, person, CancellationToken.None);
        var theirs = await Client.PlaceAsPersonAsync(choice, other, CancellationToken.None);

        Assert.NotNull(first.Placed);
        Assert.Equal((first.Placed.Quantity, first.Placed.TotalKopecks), (again.Placed!.Quantity, again.Placed.TotalKopecks));
        Assert.Equal(first.Placed.HeldUntilUtc, again.Placed.HeldUntilUtc, TimeSpan.FromMilliseconds(1));
        Assert.Null(theirs.Placed);
        Assert.Equal(choice.Order, Assert.Single(await OrdersAsync(shop)).Id.Value);
        Assert.Equal(0, await StockAsync(shop));
    }

    // #14039 — the answer was lost and the space cancelled the order before the next press.
    [Fact]
    public async Task AnOrderSentAgain_AfterItWasCancelled_IsNotToldAsPlaced_AndPlacesNothing()
    {
        var shop = await SeedAsync(stock: 2);
        var person = await SeedAccountAsync(NewPhone());
        var choice = shop.Choice(1) with { Order = Guid.NewGuid() };
        await Client.PlaceAsPersonAsync(choice, person, CancellationToken.None);
        await CancelAsync(shop, choice.Order!.Value);

        var again = await Client.PlaceAsPersonAsync(choice, person, CancellationToken.None);

        Assert.Null(again.Placed);
        Assert.Equal(DomainErrorCodes.Shop.OrderNotFound, again.Refusal);
        Assert.Equal(OrderStatus.Cancelled, Assert.Single(await OrdersAsync(shop)).Status);
        Assert.Equal(2, await StockAsync(shop));
    }

    // Signed out, but the number keys an account: the order is that account's own, so it shows in «Мої оплати».
    [Fact]
    public async Task AGuestWhosePhoneKeysAnAccount_OrdersAsThatAccount()
    {
        var shop = await SeedAsync(stock: 5);
        var phone = NewPhone();
        var person = await SeedAccountAsync(phone);
        await Client.SendCodeAsync(shop.Choice(1), "Olha", phone, CancellationToken.None);

        var result = await Client.PlaceAsGuestAsync(shop.Choice(1), "Olha", phone, CodeSentTo(phone), CancellationToken.None);

        Assert.Null(result.Refusal);
        var client = await ClientOfAsync(shop, Assert.Single(await OrdersAsync(shop)));
        Assert.Equal(person, client.LinkedActorId!.Value);
    }

    // DEC-365: that the number belongs to an account with another key is told neither before the code nor after it.
    [Fact]
    public async Task ANumberHeldByAnEmailAccount_IsNotTold_AndOrdersAsAnUnlinkedClient()
    {
        var shop = await SeedAsync(stock: 5);
        var phone = NewPhone();
        await SeedEmailKeyedAccountHoldingAsync($"shop-{Guid.NewGuid():N}@example.com", phone);

        var sent = await Client.SendCodeAsync(shop.Choice(1), "Olha", phone, CancellationToken.None);
        Assert.Null(sent.Refusal);
        var result = await Client.PlaceAsGuestAsync(shop.Choice(1), "Olha", phone, CodeSentTo(phone), CancellationToken.None);

        Assert.Null(result.Refusal);
        Assert.Null((await ClientOfAsync(shop, Assert.Single(await OrdersAsync(shop)))).LinkedActorId);
    }

    private sealed record ShopFixture(TenantId Tenant, string Slug, Guid Product)
    {
        public ShopOrderChoice Choice(int quantity) => new(Slug, Product, quantity, Price);
    }

    private static string NewPhone() => $"+38067{Interlocked.Increment(ref _phoneSeed):D7}";

    private async Task<ShopFixture> SeedAsync(int stock)
    {
        using var scope = _factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        // The scenario world stands neither schema up; migrated through the app's own registrations, idempotently.
        await sp.GetRequiredService<ShopDbContext>().Database.MigrateAsync();
        await sp.GetRequiredService<RelationshipsDbContext>().Database.MigrateAsync();

        var tenant = Tenant.Create(TenantId.New(), "Shop studio", "s" + Guid.NewGuid().ToString("N")[..12]);
        var tenants = sp.GetRequiredService<ITenantRepository>();
        await tenants.AddAsync(tenant, CancellationToken.None);
        await tenants.SaveChangesAsync(CancellationToken.None);

        var product = Product.Create(tenant.Id, "Mat", "Equipment", Price, stock);
        var db = sp.GetRequiredService<ShopDbContext>();
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return new ShopFixture(tenant.Id, tenant.Slug, product.Id.Value);
    }

    private async Task<PlatformActorId> SeedAccountAsync(string phone)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RelationshipsDbContext>().Database.MigrateAsync();
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone));
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        return PlatformActorId.From(user.Id);
    }

    private async Task SeedEmailKeyedAccountHoldingAsync(string email, string phone)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(NewPhone()), email);
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.PhoneNumber = phone;
        user.PhoneNumberConfirmed = true;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("|", updated.Errors.Select(e => e.Description)));
    }

    private async Task CancelAsync(ShopFixture shop, Guid order)
    {
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CancelOrderHandler>()
            .HandleAsync(new CancelOrderCommand(shop.Tenant, new OrderId(order)), CancellationToken.None);
    }

    private async Task SetStockAsync(ShopFixture shop, int stock)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        (await db.Products.SingleAsync(p => p.TenantId == shop.Tenant)).UpdateDetails("Mat", "Equipment", Price, stock, isAvailable: true);
        await db.SaveChangesAsync();
    }

    private async Task<int> StockAsync(ShopFixture shop)
    {
        using var scope = _factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<ShopDbContext>().Products.AsNoTracking().SingleAsync(p => p.TenantId == shop.Tenant)).StockCount;
    }

    private async Task<List<Order>> OrdersAsync(ShopFixture shop)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ShopDbContext>().Orders.AsNoTracking().Where(o => o.TenantId == shop.Tenant).ToListAsync();
    }

    private async Task<FlowOS.Modules.CRM.Domain.Aggregates.Client> ClientOfAsync(ShopFixture shop, Order order)
    {
        using var scope = _factory.Services.CreateScope();
        var id = new ClientId(order.ClientId.Value);
        return await scope.ServiceProvider.GetRequiredService<CrmDbContext>().Clients.AsNoTracking().SingleAsync(c => c.Id == id && c.TenantId == shop.Tenant);
    }

    private string CodeSentTo(string phone) => Regex.Match(_root.Sms.Sent.Last(m => m.To == phone).Text, @"\d{4,8}").Value;
}
