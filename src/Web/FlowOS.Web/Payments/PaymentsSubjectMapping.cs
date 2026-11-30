// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// DEC-094 rules 1 and 6 (#4544) — the one place a slot's owner becomes a payments subject.
//
// Scheduling's SlotOwner and Payments' ConnectionOwner are the same (Kind, Id) shape held apart on
// purpose: neither module may reference the other, so the mapping can only live in the composition root
// (AGENTS.md — Web composes; modules do not know each other). What it must not do is live in SEVERAL
// places there: two call sites mapping "kind 1" to opposite meanings is a payment routed to the wrong
// party, and nothing downstream could tell that from a legitimate value.
//
// Deliberately exhaustive with no default arm: adding a third owner kind must fail the build here rather
// than quietly settle to the studio.
internal static class PaymentsSubjectMapping
{
    // #11745 — the teacher whose own payment rules come first; null for a studio's class.
    internal static Guid? PractitionerActorId(this SlotOwner owner) => owner.Kind == SlotOwnerKind.Practitioner ? owner.Id : null;

    internal static ConnectionOwner ToPayee(this SlotOwner owner) => owner.Kind switch
    {
        SlotOwnerKind.Studio => ConnectionOwner.Studio(new TenantId(owner.Id)),
        SlotOwnerKind.Practitioner => ConnectionOwner.Practitioner(new PlatformActorId(owner.Id)),
        _ => throw new InvalidOperationException("scheduling.slot_owner_kind_unmapped"),
    };

    // The same party, in the shape the Web payments client speaks (it predates ConnectionOwner and is
    // what every settings/booking surface already passes).
    internal static PaymentsSubject ToSubject(this SlotOwner owner) => owner.Kind switch
    {
        SlotOwnerKind.Studio => PaymentsSubject.Studio(owner.Id),
        SlotOwnerKind.Practitioner => PaymentsSubject.Practitioner(owner.Id),
        _ => throw new InvalidOperationException("scheduling.slot_owner_kind_unmapped"),
    };
}
