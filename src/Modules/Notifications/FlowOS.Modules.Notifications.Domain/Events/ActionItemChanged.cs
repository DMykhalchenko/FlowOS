// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Domain.Events;

// #8467 — an ActionItem opened, was resolved, or expired. Raised by the aggregate itself, so it exists iff the commit
// that changed the item does (ADR-0015); a Web outbox handler turns it into a data-free live signal for the recipient's
// screens (ADR-0026). It names the recipient ref and nothing a screen could render from.
public sealed record ActionItemChanged(
    // Null for the item of a person with no studio (DEC-361).
    TenantId? TenantId,
    ActionItemId ActionItemId,
    // `actor:` / `client:` / `space:` — the same string form the item stores.
    string RecipientRef,
    ActionItemChange Change,
    DateTimeOffset OccurredAtUtc);
