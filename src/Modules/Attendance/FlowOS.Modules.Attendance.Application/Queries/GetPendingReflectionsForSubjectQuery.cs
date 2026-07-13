using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// One sealed act, anywhere, that still wants this person's reflection (#2601). TenantId travels with it
// because the act belongs to a studio even though the person does not: whoever renders the row needs it
// to name the studio and to resolve the slot back in Scheduling.
public sealed record PendingReflectionDto(
    Guid OccurrenceId,
    Guid SlotId,
    Guid TenantId,
    DateTimeOffset SealedAt,
    string? Discipline);

// Self-only, and deliberately tenantless (#2601). A student is a PLATFORM user with no tenant, and the
// classes they attended this week may be at three different studios — so the question "what still wants
// an answer from me?" cannot be asked one studio at a time. The sibling
// GetOccurrencesAwaitingReflectionQuery stays tenant-scoped: it answers a studio's question, which is a
// different question with a different scope.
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

        // An act with no pending edges left is answered — it must not keep asking. The aggregate decides
        // that (already-signalled edges, never student↔student, self must have been present); the feed
        // only shows what it hands back.
        return candidates
            .Where(o => o.PendingReflectionEdgesFor(query.Self, query.Now).Count > 0)
            .Select(o => new PendingReflectionDto(
                o.Id.Value,
                o.SlotId.Value,
                o.TenantId.Value,
                o.SealedAt!.Value,
                o.Discipline))
            .OrderByDescending(o => o.SealedAt)
            .ToList();
    }
}
