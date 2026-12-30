// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #8074 (DEC-455) — a voided order was never paid, so the coupon it took goes back to the client, with the expiry it had.
public sealed class DiscountCouponOnOrderVoidedHandler : IOutboxEventHandler
{
    private readonly ReleaseDiscountCouponHandler _release;

    public DiscountCouponOnOrderVoidedHandler(ReleaseDiscountCouponHandler release) => _release = release;

    public string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.OrderVoided).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<OrderVoidedPayload>(message.Payload);
        if (payload?.TenantId is null || payload.OrderId is null)
            throw new InvalidOperationException("outbox.order_voided_unreadable");

        await _release.HandleAsync(
            new ReleaseDiscountCouponCommand(new TenantId(payload.TenantId.Value), new OrderId(payload.OrderId.Value)), cancellationToken).ConfigureAwait(false);
    }

    private sealed record OrderVoidedPayload(GuidValue? TenantId, GuidValue? OrderId);

    private sealed record GuidValue(Guid Value);
}
