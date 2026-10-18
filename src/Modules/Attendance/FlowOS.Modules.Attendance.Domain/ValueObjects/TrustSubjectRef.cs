// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// DEC-022 / DEC-029 (variant A): opaque, PII-free subject reference — structurally identical
// to Practitioner.Domain.TrustLedger.TrustSubjectRef, defined locally to avoid cross-module
// dependency. Guid.Empty is the reserved erasure sentinel; live subjects are never empty.
//
// DEC-057 — a discriminated (Kind, Guid), the same shape as PaymentClientId / ConnectionOwner /
// RentPayer / SubscriptionSubject (AGENTS.md: "the same shape three times, deliberately" — this
// is the fourth). A platform actor (DEC-011 (only its InstructorAssignment part is DEC-031's)) and a tenant-scoped CRM client are incompatible
// identity spaces; Kind says which one Opaque names. The positional constructor is public — same
// convention as PaymentClientId — for EF's complex-property materialisation and for tests; the two
// `From` factories below are the only construction path in production code, so a caller must say
// which space it means.
public readonly record struct TrustSubjectRef(TrustSubjectKind Kind, Guid Opaque)
{
    // DEC-057's own vocabulary. A tenant-local surrogate counts for presence-key assembly (Seal()
    // always proceeds) but is excluded from trust-edge eligibility (ComputeEligibleEdges) and from
    // receiving a trust signal (IssueTrustSignal) — there is no platform account behind it to move
    // trust for.
    public bool IsPlatformRooted => Kind == TrustSubjectKind.PlatformActor;

    public static TrustSubjectRef From(PlatformActorId actor)
    {
        if (actor.Value == Guid.Empty)
            throw new InvalidOperationException("trust.subject_must_be_opaque");
        return new TrustSubjectRef(TrustSubjectKind.PlatformActor, actor.Value);
    }

    // DEC-057 — mints a tenant-local surrogate for a participant with no platform identity
    // (CRM Client.LinkedActorId = null): sealing must not be held hostage to platform-registration
    // status. `tenant` matches DEC-057's own factory signature and guards against an empty tenant;
    // it is not mixed into Opaque — ClientId.Value is already a globally unique Guid.NewGuid(), so
    // no cross-tenant collision is possible, and the surrogate is scoped by the owning
    // ActOccurrence's own TenantId regardless of what produced Opaque.
    public static TrustSubjectRef From(TenantId tenant, ClientId client)
    {
        if (tenant.Value == Guid.Empty)
            throw new InvalidOperationException("trust.subject_must_be_opaque");
        if (client.Value == Guid.Empty)
            throw new InvalidOperationException("trust.subject_must_be_opaque");
        return new TrustSubjectRef(TrustSubjectKind.TenantSurrogate, client.Value);
    }

    public override string ToString() => Opaque.ToString();
}
