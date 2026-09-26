using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6336 — the Telegram bot and POST /public/{slug}/book/{slotId} confirmed every booking unpaid whatever the
// studio's payment-timing policy said. Both now hand back a checkout link through this service, which must
// ask the SAME questions the in-app door asks and never turn a committed booking into a failure.
public sealed class SelfServiceBookingCheckoutTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Slot = Guid.NewGuid();
    private static readonly Guid Booking = Guid.NewGuid();
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    [Theory]
    [InlineData(BookingPayFlow.OnlineRequired, true)]
    [InlineData(BookingPayFlow.Choice, false)]
    public async Task OwedBooking_OffersTheMonobankPage_MarkedByThePolicy(BookingPayFlow flow, bool required)
    {
        var client = ClientOwing(flow);
        client.InitiateBookingPaymentAsync(Slot, Booking, Actor, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.mbnk.biz/inv1"));

        var offer = await Offer(client);

        Assert.Equal(new SelfServiceCheckoutOffer("https://pay.mbnk.biz/inv1", required), offer);
    }

    // A LiqPay checkout is a signed form the pages POST; a link must carry the same pair, escaped.
    [Fact]
    public async Task OwedBooking_OnLiqPay_OffersTheCheckoutAsALinkCarryingTheSignedPair()
    {
        var client = ClientOwing(BookingPayFlow.OnlineRequired);
        client.InitiateBookingPaymentAsync(Slot, Booking, Actor, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OnlineCheckoutResult.FromLiqPay(new LiqPayCheckoutResult("eyJhIjoxfQ==", "sig+/=", Guid.NewGuid())));

        var offer = await Offer(client);

        Assert.Equal(
            "https://www.liqpay.ua/api/3/checkout?data=eyJhIjoxfQ%3D%3D&signature=sig%2B%2F%3D",
            offer!.CheckoutUrl);
    }

    // The callback URLs are the same ones the storefront hands the provider, so a settlement lands.
    [Fact]
    public async Task Checkout_IsOpenedWithTheProductsOwnCallbacks()
    {
        var client = ClientOwing(BookingPayFlow.Choice);

        await Offer(client, baseUrl: "https://flowos.example/");

        await client.Received(1).InitiateBookingPaymentAsync(
            Slot, Booking, Actor,
            $"https://flowos.example/payments/callback?tenantId={Tenant}",
            "https://flowos.example/payments/mono/callback",
            "https://flowos.example/return",
            Arg.Any<CancellationToken>());
    }

    // Policy Off, no rail, a free class, a membership seat: the payment state says nothing is owed, and no
    // checkout may be opened for it.
    [Fact]
    public async Task NothingOwed_OffersNothing_AndOpensNoCheckout()
    {
        var client = Substitute.For<IEventDetailClient>();
        client.GetBookingPaymentStateAsync(Slot, Booking, Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentState(BookingPayFlow.StudioOnly, 50000, CanPay: true, HasOutstandingDebt: true));

        var offer = await Offer(client);

        Assert.Null(offer);
        await client.DidNotReceiveWithAnyArgs().InitiateBookingPaymentAsync(default, default, default, default!, default!, default!, default);
    }

    [Fact]
    public async Task SettledOrder_OffersNothing()
    {
        var client = Substitute.For<IEventDetailClient>();
        client.GetBookingPaymentStateAsync(Slot, Booking, Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentState(BookingPayFlow.OnlineRequired, 50000, CanPay: false, HasOutstandingDebt: false));

        Assert.Null(await Offer(client));
    }

    // The booking has already committed: a provider refusal must not surface as a failed booking.
    [Fact]
    public async Task ProviderRefusal_DegradesToNoOffer_RatherThanThrowing()
    {
        var client = ClientOwing(BookingPayFlow.OnlineRequired);
        client.InitiateBookingPaymentAsync(Slot, Booking, Actor, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("payment.liqpay_demo_credential"));

        Assert.Null(await Offer(client));
    }

    // A monobank invoice is a network call; its failure is not a refusal, and must degrade the same way.
    [Fact]
    public async Task ProviderOutage_DegradesToNoOffer_RatherThanThrowing()
    {
        var client = ClientOwing(BookingPayFlow.OnlineRequired);
        client.InitiateBookingPaymentAsync(Slot, Booking, Actor, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("monobank unreachable"));

        Assert.Null(await Offer(client));
    }

    private static IEventDetailClient ClientOwing(BookingPayFlow flow)
    {
        var client = Substitute.For<IEventDetailClient>();
        client.GetBookingPaymentStateAsync(Slot, Booking, Arg.Any<CancellationToken>())
            .Returns(new BookingPaymentState(flow, 50000, CanPay: true, HasOutstandingDebt: true));
        return client;
    }

    private static Task<SelfServiceCheckoutOffer?> Offer(IEventDetailClient client, string baseUrl = "https://flowos.example")
    {
        var scopes = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var checkout = new SelfServiceBookingCheckout(client, scopes, NullLogger<SelfServiceBookingCheckout>.Instance);
        return checkout.OfferAsync(Tenant, Slot, Booking, Actor, baseUrl, "https://flowos.example/return", CancellationToken.None);
    }
}
