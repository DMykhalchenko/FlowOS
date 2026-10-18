// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// #4638 — a discriminated (Kind, Guid), not a bare Guid. The old shape claimed to be "a mirror of the
// client identity, no dependency on CRM" but could not say WHICH identity it mirrored: callers were
// filling it from two incompatible spaces — a CRM Client's per-tenant ClientId, and a tenant-less
// PlatformActorId (DEC-011 (only its InstructorAssignment part is DEC-031's)) — with three different, disagreeing policies, and no later reader could tell
// which one produced a given row. Same (Kind, Guid) shape as ConnectionOwner/SlotOwner/SubscriptionSubject
// (AGENTS.md: "the same shape three times, deliberately").
//
// The two factories are the only construction path outside this file and tests — there is no public
// positional-constructor use in production code, so a caller must say which space it means.
public readonly record struct PaymentClientId(PaymentClientKind Kind, Guid Value)
{
    public static PaymentClientId ForCrmClient(Guid crmClientId) =>
        crmClientId == Guid.Empty
            ? throw new InvalidOperationException("payment.client_id_required")
            : new(PaymentClientKind.CrmClient, crmClientId);

    public static PaymentClientId ForPlatformActor(PlatformActorId actorId) =>
        actorId.Value == Guid.Empty
            ? throw new InvalidOperationException("payment.client_id_required")
            : new(PaymentClientKind.PlatformActor, actorId.Value);

    public Guid? AsCrmClientId => Kind == PaymentClientKind.CrmClient ? Value : null;

    public PlatformActorId? AsPlatformActorId => Kind == PaymentClientKind.PlatformActor ? new PlatformActorId(Value) : null;
}
