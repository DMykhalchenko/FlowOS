// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

// #6054 — the studio-announcement fan-out (StudioAnnouncementFanOut, Web layer) has no dedup key of its
// own: it re-broadcasts unconditionally, gated only by incidental business state (capacity, slot status)
// that an operator requeue (#5987) does not disturb. This is the idempotency key #6019's census found
// missing, keyed on the OUTBOX MESSAGE ID rather than (tenant, slot, event type): the same event id can
// never legitimately recur except as a replay of the exact same message (an ordinary at-least-once retry
// or an operator requeue), while two DIFFERENT genuine edits to the same slot get their own ids and must
// still both announce. Mirrors ITelegramDeduplicationStore's shape (the inbound-webhook dedup), for the
// outbound side.
public interface ITelegramAnnouncementDeduplicationStore
{
    Task<bool> WasAnnouncedAsync(Guid outboxMessageId, CancellationToken cancellationToken);

    Task MarkAnnouncedAsync(TenantId tenantId, Guid outboxMessageId, CancellationToken cancellationToken);
}
