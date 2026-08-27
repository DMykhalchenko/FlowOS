// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Audit;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #3250 (Epic #3237) — the first consumer of TrialClassPolicySet: it records a durable audit row for every
// trial-policy create/change (a money-adjacent governance action). This is the reason the event exists —
// the task added the event TOGETHER WITH its consumer so the system never carries an orphan event.
//
// It lives in the Web layer because Web is the composition root: the audit sink is a Payments concern
// (ITrialPolicyChangeAuditWriter) and the outbox is BuildingBlocks, and this is where they are wired
// (mirrors BookingConfirmedNotificationHandler, #1904).
//
// Idempotency is delegated to the writer, which dedups on the outbox message id — delivery is at-least-once.
public sealed class TrialClassPolicyAuditHandler : IOutboxEventHandler
{
    private readonly ITrialPolicyChangeAuditWriter _audit;

    public TrialClassPolicyAuditHandler(ITrialPolicyChangeAuditWriter audit) => _audit = audit;

    public string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.TrialClassPolicySet).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<TrialClassPolicySetPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.trial_class_policy_set_unreadable");

        await _audit.RecordAsync(
            new TrialPolicyChangeAuditEntry(
                message.Id,
                new TenantId(payload.TenantId.Value),
                payload.Enabled,
                payload.Mode,
                payload.DiscountedPriceKopecks,
                payload.PreviousEnabled,
                payload.PreviousMode,
                payload.PreviousDiscountedPriceKopecks,
                payload.OccurredAt),
            cancellationToken).ConfigureAwait(false);
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }; the
    // TrialPricingMode enum serialises as its numeric value (default JsonSerializer, matching the outbox
    // interceptor), which deserialises straight back into the enum here.
    private sealed record TrialClassPolicySetPayload(
        GuidValue TenantId,
        bool Enabled,
        TrialPricingMode Mode,
        long? DiscountedPriceKopecks,
        bool? PreviousEnabled,
        TrialPricingMode? PreviousMode,
        long? PreviousDiscountedPriceKopecks,
        DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
