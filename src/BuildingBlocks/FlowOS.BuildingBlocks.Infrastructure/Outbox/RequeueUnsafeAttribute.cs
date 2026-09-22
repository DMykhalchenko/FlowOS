// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// #5987 — marks an IOutboxEventHandler that must NOT be replayed by an operator-initiated requeue
// (docs/architecture/domain-event-outbox.md → "Requeue safety — idempotency census (#6019)"). Absence
// means safe, matching the current true state of all 79 registered handlers as of this writing: #6053
// and #6054 closed the two known gaps (the shared NotificationRequest pending-only dedup guard, and
// the five Telegram StudioAnnouncementHandlerBase handlers with no dedup key at all). A future handler
// that cannot tolerate a WasRequeued replay carries this attribute instead of the census going stale
// silently.
[AttributeUsage(AttributeTargets.Class)]
public sealed class RequeueUnsafeAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
