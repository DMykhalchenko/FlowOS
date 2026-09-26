// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Payments;

// #6336 — the checkout step for the two self-service doors that have no page to render one on: the Telegram
// bot and POST /public/{slug}/book/{slotId}. They used to confirm every booking unpaid whatever the studio's
// payment-timing policy said (the residual gap #5569 named and left).
//
// Deliberately NOT a second answer to "is this booking owed an online payment": it asks IEventDetailClient
// the same two questions the in-app door and the storefront ask (GetBookingPaymentStateAsync, then
// InitiateBookingPaymentAsync), so the policy, the rail, the membership/trial exemptions, the owed amount
// and checkout resume are decided in one place for every door. What is new here is only the SHAPE of the
// handoff — a link rather than a rendered form — because neither door can render one.
//
// Runs after the booking has committed, so nothing here may turn a booking into a reported failure: every
// refusal degrades to "no offer" and is logged, exactly as EventDetailClient.RegisterAsync degrades to Booked.
public sealed class SelfServiceBookingCheckout
{
    // LiqPay's hosted checkout accepts the same signed pair as a query string, which is what makes a LiqPay
    // checkout expressible as a link at all (the pages POST it as a form).
    internal const string LiqPayCheckoutEndpoint = "https://www.liqpay.ua/api/3/checkout";

    private readonly IEventDetailClient _eventDetail;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SelfServiceBookingCheckout> _logger;

    public SelfServiceBookingCheckout(
        IEventDetailClient eventDetail, IServiceScopeFactory scopeFactory, ILogger<SelfServiceBookingCheckout> logger)
    {
        _eventDetail = eventDetail;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<SelfServiceCheckoutOffer?> OfferAsync(
        Guid tenantId, Guid slotId, Guid bookingId, PlatformActorId actor, string baseUrl, string returnUrl,
        CancellationToken cancellationToken)
    {
        try
        {
            // #3675's window, on these doors too: the order OwesPayment reads is provisioned by the
            // BookingConfirmed outbox event, and without a drain it does not exist yet when we ask.
            await DrainOutboxAsync(cancellationToken).ConfigureAwait(false);

            var state = await _eventDetail.GetBookingPaymentStateAsync(slotId, bookingId, cancellationToken).ConfigureAwait(false);
            if (state is not { OwesPayment: true })
                return null;

            var root = baseUrl.TrimEnd('/');
            var checkout = await _eventDetail.InitiateBookingPaymentAsync(
                slotId, bookingId, actor,
                callbackUrl: $"{root}/payments/callback?tenantId={tenantId}",
                monobankWebHookUrl: $"{root}/payments/mono/callback",
                returnUrl: returnUrl,
                cancellationToken).ConfigureAwait(false);

            return checkout is not null && ToUrl(checkout) is { } url
                ? new SelfServiceCheckoutOffer(url, state.Flow == BookingPayFlow.OnlineRequired)
                : null;
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Opening a checkout for booking {BookingId} on slot {SlotId} was refused ({ErrorCode}); the booking stands unpaid.",
                bookingId, slotId, ex.Message);
            return null;
        }
        // Not only refusals: opening a monobank invoice is a network call, and an escape here would turn a
        // committed booking into a 500 on the API and a webhook Telegram redelivers (#2708).
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex,
                "Opening a checkout for booking {BookingId} on slot {SlotId} failed; the booking stands unpaid.",
                bookingId, slotId);
            return null;
        }
    }

    internal static string? ToUrl(OnlineCheckoutResult checkout) => checkout.Provider switch
    {
        PaymentProvider.Monobank => checkout.MonobankRedirectUrl,
        _ when checkout.LiqPayData is { } data && checkout.LiqPaySignature is { } signature =>
            $"{LiqPayCheckoutEndpoint}?data={Uri.EscapeDataString(data)}&signature={Uri.EscapeDataString(signature)}",
        _ => null,
    };

    private async Task DrainOutboxAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var drainer = scope.ServiceProvider.GetService<OutboxDrainer>();
        if (drainer is null)
            return;

        try
        {
            // Same batch size as OutboxDrainWorker and EventDetailClient.RegisterAsync's inline drain.
            await drainer.DrainAsync(100, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Inline outbox drain before opening a self-service checkout failed; the background worker will retry.");
        }
    }
}
