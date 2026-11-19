// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #9826 (D52-M5) — the money for a membership EXTENSION landed: the extension is recorded as paid, once. Shared by every way money can land (the four settlement events), the
/// subclasses supply only the event type — the reason <see cref="MembershipGrantOnSettlementHandler"/> gives for its own four.
///
/// <para>Web layer, as every outbox consumer here: Payments must not reference Memberships and Memberships must not reference Payments.</para>
///
/// <para><b>Idempotent twice over.</b> The outbox delivers at least once, and a second Payment row can settle one order; the record is keyed by the extension id, so the second
/// finds it and stops (<see cref="RecordMembershipExtensionPaymentHandler"/>), with the primary key as the database's backstop. A payment that is not an extension's — a booking,
/// a purchase — is not an error either: every consumer sees every payment.</para>
/// </summary>
public abstract class MembershipExtensionPaidOnSettlementHandler : IOutboxEventHandler
{
    private readonly RecordMembershipExtensionPaymentHandler _record;
    private readonly IPaymentRepository _payments;
    private readonly ILogger _logger;

    protected MembershipExtensionPaidOnSettlementHandler(RecordMembershipExtensionPaymentHandler record, IPaymentRepository payments, ILogger logger)
    {
        _record = record;
        _payments = payments;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.payment_settlement_unreadable");

        if (!MembershipExtensionOrderId.TryParse(payload.OrderId, out var membershipId, out var extensionId))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var payment = await _payments.FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            _logger.LogWarning(
                "{EventType} for membership {MembershipId} extension {ExtensionId} (payment {PaymentId}, tenant {TenantId}) dropped: the payment was not found, so the extension was not recorded as paid.",
                EventType, membershipId, extensionId, payload.PaymentId.Value, tenantId.Value);
            return;
        }

        var recorded = await _record.HandleAsync(
            new RecordMembershipExtensionPaymentCommand(
                tenantId, new MembershipId(membershipId), new MembershipExtensionId(extensionId), payment.AmountKopecks, payload.OccurredAt),
            cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            recorded
                ? "Membership {MembershipId} extension {ExtensionId} recorded as paid after {EventType}."
                : "Ignoring {EventType} for membership {MembershipId} extension {ExtensionId}: already recorded, or the membership is not this tenant's.",
            recorded ? membershipId : EventType, recorded ? extensionId : membershipId, recorded ? EventType : extensionId);
    }

    private sealed record SettlementPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
