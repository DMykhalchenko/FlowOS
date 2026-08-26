// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-094 rule 1 — WHO owns an event, and therefore who takes its payment. Two owners today: the studio
// the class happens in (keyed by its TenantId, which is every slot that existed before #4543) and a
// practitioner working under a temporary host grant (keyed by their PlatformActorId, rule 2).
//
// Persisted to the DATABASE as a string (see the mapping in SchedulingDbContext), which is the safer
// choice for two values with no lifecycle ordering — the reasoning ScheduleEventType applied in #3330.
//
// That is NOT a general exemption from the append-only rule, and this comment said it was until review
// caught it. The OUTBOX serialises this enum by ORDINAL: DomainEventOutboxInterceptor calls
// JsonSerializer.Serialize(domainEvent, type) with no options, so ScheduleCreated.Owner.Kind goes on the
// wire as a number. Inserting a value ahead of Practitioner would silently relabel every outbox row not
// yet drained — exactly the trap of AGENTS.md/#3087, one layer removed from the column that is safe.
// So: a new kind goes at the END, and this stays true until the outbox serialises enums as strings.
public enum SlotOwnerKind
{
    Studio,
    Practitioner,
}
