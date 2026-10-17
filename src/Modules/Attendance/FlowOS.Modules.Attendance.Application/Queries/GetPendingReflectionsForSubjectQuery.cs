// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// One sealed act, anywhere, that still wants this person's reflection (#2601). TenantId travels with it
// because the act belongs to a studio even though the person does not: whoever renders the row needs it
// to name the studio and to resolve the slot back in Scheduling. Null for a studio-less act (DEC-364).
public sealed record PendingReflectionDto(
    Guid OccurrenceId,
    Guid SlotId,
    Guid? TenantId,
    DateTimeOffset SealedAt,
    string? Discipline);

// Self-only, and deliberately tenantless (#2601). A student is a PLATFORM user with no tenant, and the
// classes they attended this week may be at three different studios — so the question "what still wants
// an answer from me?" cannot be asked one studio at a time. (A tenant-scoped sibling that answered a
// studio's own version of this question once existed but had no surface; it was removed with the closing
// form, #3144, which reads the occurrence by id instead of through an inbox.)
public sealed record GetPendingReflectionsForSubjectQuery(TrustSubjectRef Self, DateTimeOffset Now);

public sealed class GetPendingReflectionsForSubjectQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetPendingReflectionsForSubjectQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PendingReflectionDto>> HandleAsync(
        GetPendingReflectionsForSubjectQuery query, CancellationToken cancellationToken)
    {
        var candidates = await _repository
            .FindSealedWithinReflectionWindowForSubjectAsync(query.Self, query.Now, cancellationToken)
            .ConfigureAwait(false);

        // Two doors, both to the closing form (#3144), decided by the aggregate:
        //  • a present participant with edges still to appraise — PendingReflectionEdgesFor > 0 (the aggregate
        //    drops already-signalled edges, student↔student, and acts the self was not present for); and
        //  • a timed-out participant whose part is self-attestable within the window — IsSelfAttestableBy
        //    (#3161). This second door was missing: the timeout seal (#3143) recorded them NotFulfilled with
        //    no edges, so the pending-edge check alone left them an email door (#3145) but no feed door.
        // The two are mutually exclusive per act — a self-attestable part is NotFulfilled, so it has no
        // pending edges until the person confirms — so an act appears at most once. A Host- or SelfDeclared-
        // provenance non-fulfilment satisfies neither and is not surfaced.
        return candidates
            .Where(o => o.PendingReflectionEdgesFor(query.Self, query.Now).Count > 0
                || (o.IsSelfAttestableBy(query.Self, query.Now) && o.HasPresentCoParticipantOf(query.Self)))
            .Select(o => new PendingReflectionDto(
                o.Id.Value,
                o.SlotId.Value,
                o.TenantIdOrNull?.Value,
                o.SealedAt!.Value,
                o.Discipline))
            .OrderByDescending(o => o.SealedAt)
            .ToList();
    }
}
