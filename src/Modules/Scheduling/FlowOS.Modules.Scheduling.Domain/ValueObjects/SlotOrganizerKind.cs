// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-249 item 6 (D21-O1/O2) — WHO organises a class, as the teacher chooses it in wizard step 1. Richer
// than SlotOwner (the derived payment/entitlement authority) and distinct from the venue (TenantId/HallId):
//   Self       — the teacher themself (особисто); resolves to a Practitioner owner.
//   OwnSpace   — the teacher's own studio (мій простір); resolves to a Studio owner.
//   HostStudio — a studio where the teacher teaches (за запитом); resolves to that Studio owner.
// OwnSpace and HostStudio both resolve to SlotOwner.Studio(tenant) — the owner cannot tell them apart, and
// that distinction is exactly what drives the HostStudio confirmation lifecycle (SlotHostingRequest,
// DEC-249 D21-K1), which is why the organiser is stored IN ADDITION to the owner, not derived from it.
//
// Unlike SlotOwnerKind this enum is persisted as a string (see SchedulingDbContext) AND is deliberately kept
// OUT of every domain event payload, so the outbox's ordinal-serialisation trap (SlotOwnerKind.cs) does not
// reach it: value order here is free. Should a later task ever put SlotOrganizer on an event, that trap
// reactivates and a new kind must go at the END.
public enum SlotOrganizerKind
{
    Self,
    OwnSpace,
    HostStudio,
}
