// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #2278 — occurrence + parts for the host roster surface (blueprint §8: "admin/Host roster view,
// tenant-scoped"). Contract existed since #2277's design pass; this is its first handler.
// TenantId is null for the occurrence of a class with no studio (DEC-364); a tenant-scoped surface always passes its own tenant.
public sealed record GetActOccurrenceQuery(TenantId? TenantId, ActOccurrenceId OccurrenceId);

// SelfAttested (#3932) mirrors the exact field RemoveWalkInPart guards on, rather than the derived
// Evidence: a surface deciding whether to OFFER removal must ask the same question the aggregate will,
// or the two drift and the host gets a key that throws.
// DEC-148 rule 2 — PartId keys a walk-in's payment order (WalkInPaymentOrderId); OwnPaymentRequested/Settled are
// the two stamps RemoveWalkInPart also refuses on, carried for the same reason as SelfAttested.
// IsPlatformRooted (#6365) — true for a picked/phone-confirmed walk-in (a real platform actor), false
// for DEC-057's tenant-local surrogate (an anonymous visitor: Subject is the surrogate's CRM ClientId,
// never a PlatformActorId). Every Web-layer consumer that reconstructs a TrustSubjectRef from `Subject`
// alone, or resolves a CRM client from it, must branch on this — Subject is only ever the Guid, never
// enough on its own to say which identity space it names (found live, #6365: reconstructing it as a
// PlatformActorId unconditionally silently refused every walk-in action and the roster's own payment
// resolution for a surrogate row, matching nothing the aggregate actually holds).
public sealed record ParticipantPartDto(
    ActRole Role, Guid? Subject, PartFulfilment Fulfilment, CommitKind CommitKind, bool SelfAttested = false,
    Guid PartId = default, bool OwnPaymentRequested = false, bool OwnPaymentSettled = false, bool IsPlatformRooted = true,
    // DEC-390 — why a sealed record's part cannot be corrected (the act.* key), null when it can. Always null on a class that is not sealed.
    string? CorrectionLock = null);

public sealed record ActOccurrenceDto(
    Guid OccurrenceId,
    OccurrenceStatus Status,
    DateTimeOffset OpenedAt,
    DateTimeOffset? SealedAt,
    IReadOnlyList<ParticipantPartDto> Parts,
    // Denormalized on the occurrence at Open() (#2093). Nullable: a slot authored before that carries
    // none, and the mastery consumer skips such an occurrence rather than guessing a discipline.
    string? Discipline = null,
    // DEC-147 (#6362) — who conducts this class; null = no teacher with a platform account, the host conducts.
    Guid? Conductor = null,
    // DEC-384 / #7345 — what attending credits for mastery, once each: the practices of the class's parts as they stood at Open(), or just Discipline for a class of one
    // practice (ActOccurrence.CreditedDisciplines). Empty when the slot named no practice.
    IReadOnlyList<string>? CreditedDisciplines = null,
    // DEC-390 — the end of the correction window of a sealed record; null for a class that is not sealed.
    DateTimeOffset? CorrectionWindowEndsAt = null,
    // The slot the class is on: who a Host of the studio is to it depends on whose class the slot is (DEC-458).
    Guid SlotId = default);

public sealed class GetActOccurrenceQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetActOccurrenceQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<ActOccurrenceDto?> HandleAsync(GetActOccurrenceQuery query, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(query.OccurrenceId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (occurrence is null)
            return null;

        var sealedRecord = occurrence.Status == OccurrenceStatus.Sealed;
        var parts = occurrence.Parts
            .Select(p => new ParticipantPartDto(p.Role, p.Subject?.Opaque, p.Fulfilment, p.CommitKind, p.SelfAttestedAt.HasValue,
                p.Id.Value, p.OwnPaymentRequestedAt.HasValue, p.OwnPaymentSettledAt.HasValue, p.Subject?.IsPlatformRooted ?? true,
                sealedRecord ? occurrence.CorrectionLockOf(p) : null))
            .ToList();

        return new ActOccurrenceDto(
            occurrence.Id.Value, occurrence.Status, occurrence.OpenedAt, occurrence.SealedAt, parts, occurrence.Discipline, occurrence.Conductor?.Opaque,
            occurrence.CreditedDisciplines, sealedRecord ? occurrence.CorrectionWindowEndsAt : null, occurrence.SlotId.Value);
    }
}
