// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #2278 — occurrence + parts for the host roster surface (blueprint §8: "admin/Host roster view,
// tenant-scoped"). Contract existed since #2277's design pass; this is its first handler.
public sealed record GetActOccurrenceQuery(TenantId TenantId, ActOccurrenceId OccurrenceId);

// SelfAttested (#3932) mirrors the exact field RemoveWalkInPart guards on, rather than the derived
// Evidence: a surface deciding whether to OFFER removal must ask the same question the aggregate will,
// or the two drift and the host gets a key that throws.
// DEC-148 rule 2 — PartId keys a walk-in's payment order (WalkInPaymentOrderId); OwnPaymentRequested/Settled are
// the two stamps RemoveWalkInPart also refuses on, carried for the same reason as SelfAttested.
public sealed record ParticipantPartDto(
    ActRole Role, Guid? Subject, PartFulfilment Fulfilment, CommitKind CommitKind, bool SelfAttested = false,
    Guid PartId = default, bool OwnPaymentRequested = false, bool OwnPaymentSettled = false);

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
    Guid? Conductor = null);

public sealed class GetActOccurrenceQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetActOccurrenceQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<ActOccurrenceDto?> HandleAsync(GetActOccurrenceQuery query, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(query.OccurrenceId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (occurrence is null)
            return null;

        var parts = occurrence.Parts
            .Select(p => new ParticipantPartDto(p.Role, p.Subject?.Opaque, p.Fulfilment, p.CommitKind, p.SelfAttestedAt.HasValue,
                p.Id.Value, p.OwnPaymentRequestedAt.HasValue, p.OwnPaymentSettledAt.HasValue))
            .ToList();

        return new ActOccurrenceDto(
            occurrence.Id.Value, occurrence.Status, occurrence.OpenedAt, occurrence.SealedAt, parts, occurrence.Discipline, occurrence.Conductor?.Opaque);
    }
}
