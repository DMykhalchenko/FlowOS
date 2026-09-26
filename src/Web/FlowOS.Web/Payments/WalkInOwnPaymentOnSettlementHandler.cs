// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// DEC-148 rule 2 (#6362, proposed) — a walk-in's own money for this class landed through a provider, so their
/// part is stamped. Whether that wakes them is the aggregate's call at read time (it also needs the conductor's
/// Present mark standing at the seal); this handler only records the fact.
/// </summary>
/// <remarks>
/// <para><b>Three settlement events, not four.</b> <c>PaymentCompleted</c> (LiqPay), <c>MonobankPaymentCompleted</c>
/// and <c>PosChargeCompleted</c> are the provider's word. <c>PaymentAccepted</c> is deliberately NOT subscribed:
/// it is the desk marker — cash, a comp, a write-off — recorded by the conductor, and the conductor's word is
/// exactly what a walk-in's dormancy distrusts. The <c>*SettledAfterFailure</c> pair land the row in
/// <c>RefundOwed</c>: money owed back is not the walk-in's payment for the class.</para>
///
/// <para><b>A settlement on a VOIDED order stamps nothing.</b> That money is owed straight back (#3821's family
/// records it), so it is not payment for a class the person takes part in.</para>
///
/// <para>Web layer because Payments must not reference Attendance and Attendance must not reference Payments
/// (#1904). Every "not mine" answer is a return, never a throw: an outbox handler that throws jams the row for
/// every other subscriber of the same event.</para>
/// </remarks>
public abstract class WalkInOwnPaymentOnSettlementHandler : IOutboxEventHandler
{
    private readonly IActOccurrenceRepository _occurrences;
    private readonly IOrderRepository _orders;
    private readonly ILogger _logger;

    protected WalkInOwnPaymentOnSettlementHandler(IActOccurrenceRepository occurrences, IOrderRepository orders, ILogger logger)
    {
        _occurrences = occurrences;
        _orders = orders;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.payment_settlement_unreadable");

        if (!WalkInPaymentOrderId.TryParsePartId(payload.OrderId, out var partGuid))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var subjectRef = WalkInPaymentOrderId.For(partGuid);

        var order = await _orders.FindBySubjectRefAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);
        if (order is null || order.IsVoided)
        {
            _logger.LogWarning(
                "{EventType} for walk-in order {SubjectRef} found {State} — no part stamped.",
                EventType, subjectRef, order is null ? "no order" : "a voided order");
            return;
        }

        var partId = new ParticipantPartId(partGuid);
        var occurrence = await _occurrences.FindByPartAsync(partId, tenantId, cancellationToken).ConfigureAwait(false);

        // Unreachable by construction — RemoveWalkInPart refuses a part once its payment was requested, and the
        // request is laid before any checkout exists — so reaching it means that ordering was broken. Warn, never
        // throw: a throw jams the row for every other subscriber of the same event.
        if (occurrence is null
            || occurrence.Parts.FirstOrDefault(p => p.Id == partId) is not { Role: ActRole.Student, CommitKind: CommitKind.WalkIn })
        {
            _logger.LogWarning(
                "{EventType} for walk-in order {SubjectRef} found no walk-in part {PartId} — money is on the books for a participation that does not exist; nothing stamped.",
                EventType, subjectRef, partGuid);
            return;
        }

        occurrence.RecordOwnPaymentSettled(partId, payload.OccurredAt);
        await _occurrences.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Walk-in part {PartId} stamped as paid by {EventType}.", partGuid, EventType);
    }

    private sealed record SettlementPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
