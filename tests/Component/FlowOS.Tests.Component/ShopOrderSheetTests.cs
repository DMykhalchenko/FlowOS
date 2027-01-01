using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Web.Components;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13749 (D36-M2; boards SpaceShopItem*) — a product ordered on the public shop. The sheet is opened through its real host, StudioShopPage, by the
// product's own address, so the wiring (slug, person, close, the shelf read again) is under test and not only the sheet.
public sealed class ShopOrderSheetTests : FlowOSTestContext
{
    private const string Phone = "+380671234512";
    private static readonly DateTimeOffset HeldUntil = new(2099, 10, 16, 9, 0, 0, TimeSpan.Zero);

    private readonly ProductDto _mat = new(Guid.NewGuid(), "Mat", "Equipment", 120_000, 20, IsAvailable: true, ImageRef: null);
    private readonly IPublicShopClient _shelf = Substitute.For<IPublicShopClient>();
    private readonly IPublicShopOrderClient _orders = Substitute.For<IPublicShopOrderClient>();

    private IRenderedComponent<StudioShopPage> Open(PlatformActorId? person = null, bool interactive = true)
    {
        _shelf.GetPublicProductsAsync("demo", Arg.Any<CancellationToken>()).Returns(("Demo Studio", (IReadOnlyList<ProductDto>)[_mat]));
        _orders.GetTermsAsync("demo", person, Arg.Any<CancellationToken>())
            .Returns(new ShopOrderTerms("Main St 12", person is null ? null : "Olha Koval", person is null ? null : Phone));
        _orders.SendCodeAsync(default!, default, default, default).ReturnsForAnyArgs(new ShopOrderCodeResult(Phone));
        Services.AddSingleton(_shelf);
        Services.AddSingleton(_orders);
        Services.AddSingleton(Substitute.For<IStudioPublicHomeClient>());
        Renderer.SetRendererInfo(new RendererInfo(interactive ? "Server" : "Static", interactive));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/s/demo/shop?product={_mat.Id}");

        var identity = person is { } actor ? new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, actor.Value.ToString())], "test") : new ClaimsIdentity();
        return Render<StudioShopPage>(p => p
            .Add(c => c.Slug, "demo")
            .AddCascadingValue(Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)))));
    }

    private static void Submit(IRenderedComponent<StudioShopPage> cut) => cut.Find("form.sos").Submit();

    private static void FillGuest(IRenderedComponent<StudioShopPage> cut)
    {
        cut.Find("input[name=shop-order-name]").Change("Olha");
        cut.Find("input[name=shop-order-phone]").Change("0671234512");
    }

    private static IRenderedComponent<StudioShopPage> OnCodeStep(IRenderedComponent<StudioShopPage> cut)
    {
        FillGuest(cut);
        Submit(cut);
        cut.Find("input[name=shop-order-code]").Change("481903");
        return cut;
    }

    private void Places(ShopOrderResult result) => _orders.PlaceAsGuestAsync(default!, default, default, default, default).ReturnsForAnyArgs(result);

    private static ShopOrderResult Placed(int quantity = 1) => new(new ShopOrderPlaced("Mat", quantity, 120_000 * quantity, HeldUntil));

    [Fact]
    public void AGuest_ChoosesHowMany_ProvesThePhone_AndTheOrderIsPlacedWithExactlyThat()
    {
        Places(Placed(2));
        var cut = Open();
        cut.FindAll(".flow-stepper__key")[1].Click();

        FillGuest(cut);
        Submit(cut);

        var choice = new ShopOrderChoice("demo", _mat.Id, 2, 120_000);
        _orders.Received(1).SendCodeAsync(choice, "Olha", "0671234512", Arg.Any<CancellationToken>());
        Assert.Contains("+380 67 ••• 45 12", cut.Markup);
        Assert.DoesNotContain(Phone, cut.Markup);
        cut.Find("input[name=shop-order-code]").Change("481903");
        Submit(cut);

        _orders.Received(1).PlaceAsGuestAsync(choice, "Olha", Phone, "481903", Arg.Any<CancellationToken>());
        Assert.Equal("Order placed", cut.Find("#sos-title").TextContent);
        Assert.Contains("Mat · 2 pcs", cut.Find(".sos-sub").TextContent);
        Assert.Empty(cut.FindAll("a[href='/me/payments']"));
        _shelf.Received(2).GetPublicProductsAsync("demo", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ASignedInPerson_SeesTheRecipient_GivesNothing_AndOrdersInOnePress()
    {
        var person = PlatformActorId.New();
        _orders.PlaceAsPersonAsync(default!, default, default).ReturnsForAnyArgs(Placed());
        var cut = Open(person);

        Assert.Empty(cut.FindAll("form.sos input"));
        Assert.Contains("Olha Koval · +380 67 ••• 45 12", cut.Markup);
        Assert.DoesNotContain("confirm the phone with a code", cut.Markup);
        Submit(cut);

        _orders.Received(1).PlaceAsPersonAsync(Arg.Is<ShopOrderChoice>(c => c.Order != null && c.Slug == "demo" && c.ProductId == _mat.Id && c.Quantity == 1 && c.ShownPriceKopecks == 120_000), person, Arg.Any<CancellationToken>());
        _orders.DidNotReceiveWithAnyArgs().SendCodeAsync(default!, default, default, default);
        Assert.Single(cut.FindAll("a[href='/me/payments']"));
    }

    // #14019 — in the app the answer can be lost on the way, with the order placed: the next press asks for that same order.
    [Fact]
    public void APressWithNoAnswer_IsTold_AndTheNextOneNamesTheSameOrder()
    {
        var asked = new List<ShopOrderChoice>();
        _orders.PlaceAsPersonAsync(default!, default, default).ReturnsForAnyArgs(call =>
        {
            asked.Add(call.Arg<ShopOrderChoice>());
            return asked.Count == 1 ? throw new HttpRequestException("no answer") : Task.FromResult(Placed());
        });
        var cut = Open(PlatformActorId.New());

        Submit(cut);
        Assert.NotEmpty(cut.Find(".sos-error").TextContent);
        Assert.False(cut.Find(".sos-key").HasAttribute("disabled"));
        Submit(cut);

        Assert.Equal("Order placed", cut.Find("#sos-title").TextContent);
        Assert.Equal(2, asked.Count);
        Assert.NotNull(asked[0].Order);
        Assert.Equal(asked[0], asked[1]);
    }

    // #14039 — while an order may stand unanswered, another quantity would not be ordered: it is not offered.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhileAPressIsUnanswered_TheQuantityStands_UntilTheServerAnswers(bool failed)
    {
        var asked = 0;
        _orders.PlaceAsPersonAsync(default!, default, default).ReturnsForAnyArgs(_ => ++asked == 1
            ? failed ? throw new HttpRequestException("no answer") : Task.FromResult(new ShopOrderResult(null, PublicShopOrderClient.Unexpected))
            : Task.FromResult(new ShopOrderResult(null, DomainErrorCodes.Shop.ProductOutOfStock, _mat with { StockCount = 5 })));
        var cut = Open(PlatformActorId.New());
        cut.FindAll(".flow-stepper__key")[1].Click();

        Submit(cut);
        Assert.All(cut.FindAll(".flow-stepper__key"), key => Assert.True(key.HasAttribute("disabled")));

        Submit(cut);
        Assert.All(cut.FindAll(".flow-stepper__key"), key => Assert.False(key.HasAttribute("disabled")));
    }

    // #14039 — the order sent again was cancelled meanwhile: it is not told as accepted, and the next press is a new order.
    [Fact]
    public void AnOrderCancelledMeanwhile_IsNotToldAsAccepted_AndTheNextPressIsANewOne()
    {
        var asked = new List<ShopOrderChoice>();
        _orders.PlaceAsPersonAsync(default!, default, default).ReturnsForAnyArgs(call =>
        {
            asked.Add(call.Arg<ShopOrderChoice>());
            return Task.FromResult(asked.Count == 1 ? new ShopOrderResult(null, DomainErrorCodes.Shop.OrderNotFound) : Placed());
        });
        var cut = Open(PlatformActorId.New());

        Submit(cut);
        Assert.NotEmpty(cut.Find(".sos-error").TextContent);
        Submit(cut);

        Assert.Equal("Order placed", cut.Find("#sos-title").TextContent);
        Assert.NotEqual(asked[0].Order, asked[1].Order);
    }

    [Fact]
    public void ADoublePress_PlacesOneOrder()
    {
        var pending = new TaskCompletionSource<ShopOrderResult>();
        _orders.PlaceAsPersonAsync(default!, default, default).ReturnsForAnyArgs(pending.Task);
        var cut = Open(PlatformActorId.New());

        Submit(cut);
        Submit(cut);

        Assert.True(cut.Find(".sos-key").HasAttribute("disabled"));
        pending.SetResult(Placed());
        cut.WaitForAssertion(() => Assert.Equal("Order placed", cut.Find("#sos-title").TextContent));
        _orders.ReceivedWithAnyArgs(1).PlaceAsPersonAsync(default!, default, default);
    }

    [Fact]
    public void WhenLessIsLeft_ItSaysHowMany_AndTheSameCodeOrdersFewer_WithoutASecondCode()
    {
        Places(new ShopOrderResult(null, DomainErrorCodes.Shop.ProductOutOfStock, _mat with { StockCount = 1 }));
        var cut = Open();
        cut.FindAll(".flow-stepper__key")[1].Click();
        OnCodeStep(cut);
        Submit(cut);

        Assert.Equal("Only 1 left. Reduce the quantity.", cut.Find("[role=alert].sos-error").TextContent);
        Assert.Contains("1 left", cut.Find(".sos-sub").TextContent);
        cut.FindAll(".flow-stepper__key")[0].Click();
        Places(Placed());
        Submit(cut);

        _orders.Received(1).PlaceAsGuestAsync(new ShopOrderChoice("demo", _mat.Id, 1, 120_000), "Olha", Phone, "481903", Arg.Any<CancellationToken>());
        _orders.ReceivedWithAnyArgs(1).SendCodeAsync(default!, default, default, default);
        Assert.Equal("Order placed", cut.Find("#sos-title").TextContent);
    }

    [Fact]
    public void APhoneChangedOnTheProductStep_AsksForANewCode_AndTheOldNumberDoesNotOrder()
    {
        Places(new ShopOrderResult(null, DomainErrorCodes.Shop.ProductOutOfStock, _mat with { StockCount = 1 }));
        var cut = Open();
        cut.FindAll(".flow-stepper__key")[1].Click();
        OnCodeStep(cut);
        Submit(cut);

        cut.FindAll(".flow-stepper__key")[0].Click();
        cut.Find("input[name=shop-order-phone]").Change("0501112233");
        Submit(cut);

        _orders.Received(1).SendCodeAsync(Arg.Any<ShopOrderChoice>(), "Olha", "0501112233", Arg.Any<CancellationToken>());
        _orders.ReceivedWithAnyArgs(1).PlaceAsGuestAsync(default!, default, default, default, default);
        Assert.Empty(cut.Find("input[name=shop-order-code]").GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void APriceThatChanged_IsShown_AndTheNextPressAgreesToTheNewOne()
    {
        var person = PlatformActorId.New();
        _orders.PlaceAsPersonAsync(default!, default, default)
            .ReturnsForAnyArgs(new ShopOrderResult(null, DomainErrorCodes.Shop.ConcurrentChange, _mat with { PriceKopecks = 130_000 }));
        var cut = Open(person);
        Submit(cut);

        Assert.StartsWith("The price has changed", cut.Find(".sos-error").TextContent);
        Submit(cut);

        _orders.Received(1).PlaceAsPersonAsync(Arg.Is<ShopOrderChoice>(c => c.ProductId == _mat.Id && c.Quantity == 1 && c.ShownPriceKopecks == 130_000), person, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true, "This product has just sold out.")]
    [InlineData(false, "This product is no longer in the shop.")]
    public void AProductThatIsGone_LeavesNoLiveKey(bool stillOnTheShelf, string text)
    {
        _orders.PlaceAsPersonAsync(default!, default, default).ReturnsForAnyArgs(stillOnTheShelf
            ? new ShopOrderResult(null, DomainErrorCodes.Shop.ProductOutOfStock, _mat with { StockCount = 0 })
            : new ShopOrderResult(null, DomainErrorCodes.Shop.ProductUnavailable));
        var cut = Open(PlatformActorId.New());
        Submit(cut);

        Assert.Equal(text, cut.Find(".sos-error").TextContent);
        Assert.True(cut.Find(".sos-key").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("auth.phone_otp_incorrect", 2, false)]
    [InlineData("auth.phone_otp_attempts_exceeded", null, true)]
    [InlineData("otp_code_required", null, false)]
    public void AWrongCode_IsToldUnderTheCode_AndTheLockTurnsTheKeyOff(string refusal, int? left, bool locked)
    {
        Places(new ShopOrderResult(null, refusal, AttemptsLeft: left));
        var cut = OnCodeStep(Open());
        Submit(cut);

        Assert.Equal("true", cut.Find("input[name=shop-order-code]").GetAttribute("aria-invalid"));
        Assert.Equal(locked, cut.Find(".sos-key").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("booking.guest_name_required", "shop-order-name")]
    [InlineData("account.phone_key_invalid", "shop-order-phone")]
    public void ABadNameOrPhone_IsToldAtItsField(string refusal, string field)
    {
        var cut = Open();
        _orders.SendCodeAsync(default!, default, default, default).ReturnsForAnyArgs(new ShopOrderCodeResult(null, refusal));
        Submit(cut);

        Assert.Equal("true", cut.Find($"input[name={field}]").GetAttribute("aria-invalid"));
        Assert.Single(cut.FindAll("[aria-invalid=true]"));
    }

    // The sheet was closed and opened again within the minute: a code is already with the person.
    [Fact]
    public void ACodeAskedTooSoon_OpensTheCodeStep_AndCountsTheWait()
    {
        var cut = Open();
        _orders.SendCodeAsync(default!, default, default, default)
            .ReturnsForAnyArgs(new ShopOrderCodeResult(Phone, "auth.phone_otp_resend_too_soon", RetryAfterSeconds: 30));
        FillGuest(cut);
        Submit(cut);

        Assert.Single(cut.FindAll("input[name=shop-order-code]"));
        Assert.NotNull(cut.FindComponent<PhoneCodeResend>().Instance.AvailableAt);
        Assert.Empty(cut.FindAll(".sos-error"));
    }

    [Fact]
    public void ChangeTheNumber_GoesBack_AndTheNextPressSendsANewCode()
    {
        var cut = OnCodeStep(Open());
        cut.Find(".sos-change").Click();
        cut.Find("input[name=shop-order-phone]").Change("0501112233");
        Submit(cut);

        _orders.Received(1).SendCodeAsync(Arg.Any<ShopOrderChoice>(), "Olha", "0501112233", Arg.Any<CancellationToken>());
        _orders.DidNotReceiveWithAnyArgs().PlaceAsGuestAsync(default!, default, default, default, default);
    }

    [Fact]
    public void Close_TakesTheProductOutOfTheAddress()
    {
        var cut = Open();
        cut.Find(".sos-close").Click();

        Assert.EndsWith("/s/demo/shop", Services.GetRequiredService<NavigationManager>().Uri);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("form.sos")));
    }

    // Before the circuit is up a pressed form would leave through the address bar, with the phone in it.
    [Fact]
    public void BeforeTheCircuit_ThereIsNoFormToPress() => Assert.Empty(Open(interactive: false).FindAll("form"));

    [Fact]
    public void EveryRefusalRow_HasItsText()
    {
        var localizer = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>();
        Assert.Equal(12, ShopOrderRefusals.Rows.Count);
        Assert.All(ShopOrderRefusals.Rows.Values.Append(ShopOrderRefusals.GenericKey), key => Assert.False(localizer[key].ResourceNotFound, key));
    }
}
