// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// WHO owns a payment provider connection, and therefore who the money reaches (DEC-095/ADR-0019,
// serving DEC-094 rule 1). Two owners today: a studio (keyed by its TenantId — every connection that
// existed before #4545) and a practitioner (keyed by their PlatformActorId).
//
// Persisted as a STRING, not by ordinal: two values with no lifecycle ordering. Note that a string
// column is NOT a general exemption from the append-only rule — the outbox serialises enums by
// ordinal (DomainEventOutboxInterceptor calls JsonSerializer.Serialize with no options), so a value
// inserted ahead of Practitioner would relabel every outbox row not yet drained. New values go at the
// END either way.
public enum ConnectionOwnerKind
{
    Studio,
    Practitioner,
}
