// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Web.Analytics;

/// <summary>
/// #12756 — FlowOS's own subscription sale counted as a GA4 <c>purchase</c>: a paid hosted checkout of a buyer who accepted analytics.
/// A renewal charge has no checkout and is not counted. <c>transaction_id</c> is the order's random part: the whole order reference
/// names the subscriber. Best effort: never throws.
/// </summary>
internal sealed class Ga4PurchaseOnSubscriptionCheckoutPaidHandler(Ga4ConversionSender sender) : IOutboxEventHandler
{
    public string EventType => typeof(SubscriptionCheckoutPaid).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var paid = JsonSerializer.Deserialize<Payload>(message.Payload);
        if (paid is null || !BillingOrderReference.TryParse(paid.OrderId, out var order))
            return;

        var parameters = new Dictionary<string, object>
        {
            ["transaction_id"] = order.Nonce,
            ["value"] = decimal.Round(paid.AmountKopecks / 100m, 2),
            ["currency"] = "UAH",
        };
        await sender.SendAsync(new Ga4Conversion(new Ga4Visitor(paid.ClientId, paid.SessionId, paid.AdConsent), "purchase", parameters), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record Payload(string OrderId, long AmountKopecks, string ClientId, string? SessionId, bool AdConsent);
}
