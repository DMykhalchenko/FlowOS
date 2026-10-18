// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// Payload deliberately excludes the masked display itself — no unnecessary internal aggregate state
// leakage; a subscriber that needs the new value reads it back via the query, not the event.
// DEC-095/ADR-0019 (#4545) — carries the connection's OWNER, not a TenantId: the subject may be a
// practitioner, who has no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)). A consumer that needs the studio asks Owner for it
// (ConnectionOwner.AsStudioTenantId) rather than assuming one exists.
public sealed record PayoutDestinationUpdated(
    ConnectionOwner Owner, PaymentProviderConnectionId PaymentProviderConnectionId,
    PaymentProvider Provider, DateTimeOffset OccurredAt);
