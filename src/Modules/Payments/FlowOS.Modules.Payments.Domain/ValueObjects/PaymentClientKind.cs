// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// WHICH identity space a PaymentClientId names (#4638). Two spaces today: a CRM Client — a per-tenant
// record minted by ClientRepository.ClientId.New() — and a platform actor, a tenant-less PlatformActorId
// (DEC-011 (only its InstructorAssignment part is DEC-031's)). Both are Guids, independently generated, never equal except by coincidence — the whole bug
// PaymentClientId used to have no way to ask about.
//
// Persisted as a STRING, not by ordinal, the same reasoning as ConnectionOwnerKind: two values with no
// lifecycle ordering. A string column is NOT a general exemption from the append-only rule — the outbox
// serialises enums by ordinal (DomainEventOutboxInterceptor calls JsonSerializer.Serialize with no
// options), so a value inserted ahead of PlatformActor would relabel every outbox row not yet drained.
// New values go at the END either way.
public enum PaymentClientKind
{
    CrmClient,
    PlatformActor,
}
