// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

// DEC-154 item 1 — the EnrollmentSubject shape (DEC-146). A CRM ClientId and a PlatformActorId share one
// Guid column, so a Guid alone never identifies a subject: every read matches Kind AND Id (ADR-0019).
// The client id stays a bare Guid — this module must not reference CRM.
public readonly record struct GamificationSubject(GamificationSubjectKind Kind, Guid Id)
{
    public static GamificationSubject OfClient(Guid clientId) => new(GamificationSubjectKind.Client, clientId);

    public static GamificationSubject OfActor(PlatformActorId actorId) => new(GamificationSubjectKind.PlatformActor, actorId.Value);

    // Guid.Empty is what default(GamificationSubject) reads as.
    public bool IsUnset => Id == Guid.Empty;

    // DEC-154 item 2 — a tenant is present iff the subject is a Client: a platform actor has no tenant
    // (DEC-011), and a client means nothing outside one. The database holds the same rule in a CHECK.
    public void EnsureTenantPairing(TenantId? tenantId)
    {
        if (IsUnset)
            throw new InvalidOperationException("gamification.subject_required");

        var paired = Kind switch
        {
            GamificationSubjectKind.Client => tenantId is not null,
            GamificationSubjectKind.PlatformActor => tenantId is null,
            _ => false,
        };

        if (!paired)
            throw new InvalidOperationException("gamification.subject_tenant_mismatch");
    }
}
