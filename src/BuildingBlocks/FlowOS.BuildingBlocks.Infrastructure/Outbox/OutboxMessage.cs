// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// A domain event, durably written in the SAME transaction as the aggregate that raised it
// (ADR-0015). This is the row that makes an event outlive the request — the thing FlowOS had never had
// before this: events discarded by persistence (~106 types raised, most read by nobody) (#2544). That
// is ended; every raised event is now written here. The remaining gap is a CONSUMER per event type: a
// row whose EventType has no IOutboxEventHandler is drained and marked handled-with-no-subscriber (#3187).
//
// Deliberately NOT a domain type. It is a persistence record about a domain event, not a concept in
// any bounded context, so it lives in infrastructure and no module's Domain layer can see it.
public sealed class OutboxMessage
{
    public Guid Id { get; private set; }

    // The tenant travels WITH the event rather than being re-derived by whoever handles it — a
    // projection may never read across tenants.
    //
    // NULLABLE, and deliberately so. Not every aggregate is tenant-owned: 10 of the 38 that raise
    // events are IPlatformOwned (FollowEdge, StudentProfile, TrustLedger, PractitionerProfile…) and
    // have no tenant AT ALL — the platform is their scope. Demanding a TenantId from them would mean
    // either inventing one (a lie a projection would then trust) or refusing to record the event.
    // So the scope is taken from the AGGREGATE, never guessed from the event: tenant-owned → its
    // tenant; platform-owned → none. A null here means "platform scope", never "we didn't know".
    public TenantId? TenantId { get; private set; }

    public string EventType { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;

    // When the domain says it happened, which is not when the row was written.
    public DateTimeOffset OccurredAtUtc { get; private set; }

    // Commit order. The drain reads by this, so handlers see events in the order they became true.
    public long Sequence { get; private set; }

    // Null until a drain has handled it. Delivery is at-least-once by construction (a worker can
    // crash after handling and before stamping this), so every handler must be idempotent — see
    // ADR-0015. Nothing here pretends otherwise.
    public DateTimeOffset? HandledAtUtc { get; private set; }

    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    // Set only by an operator's explicit requeue (#5987) — never by the ordinary at-least-once retry
    // path, which crashes-and-retries within the same drain and leaves this false. A handler reads
    // this to tell the two apart: an ordinary retry can still be racing its own first attempt (a
    // pending-only dedup guard is correct there), but a requeue deliberately replays a message whose
    // subscribers may have already reached a TERMINAL state (Sent, not merely Requested) — see
    // docs/architecture/domain-event-outbox.md → "Requeue safety — idempotency census (#6019)" for why
    // that distinction matters and which handlers act on it (#6053).
    public bool WasRequeued { get; private set; }

    private OutboxMessage() { }

    public static OutboxMessage For(TenantId? tenantId, string eventType, string payload, DateTimeOffset occurredAtUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            EventType = eventType,
            Payload = payload,
            OccurredAtUtc = occurredAtUtc,
        };

    public void MarkHandled(DateTimeOffset now)
    {
        HandledAtUtc = now;
        LastError = null;
    }

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error;
    }

    // Resets the row so the next drain picks it up again, and stamps WasRequeued so every subscriber
    // can tell this replay apart from an ordinary at-least-once retry. Not yet called by any production
    // caller — #5987 (operator requeue) is the feature that will call this; #6053 adds it now so the
    // handler-side guard has something real to key on ahead of that feature shipping. Resets Attempts
    // too: a requeue is a fresh chance, not a continuation of the old failure count toward MaxAttempts.
    public void MarkRequeued()
    {
        HandledAtUtc = null;
        Attempts = 0;
        LastError = null;
        WasRequeued = true;
    }
}
