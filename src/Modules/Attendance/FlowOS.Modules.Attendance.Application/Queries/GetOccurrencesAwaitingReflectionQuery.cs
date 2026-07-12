using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// Self-only (privacy): the caller asks only for their OWN pending reflections. Now is supplied
// by the boundary so the 24h window is evaluated against a single, testable instant.
public sealed record GetOccurrencesAwaitingReflectionQuery(TenantId TenantId, TrustSubjectRef Self, DateTimeOffset Now);

public sealed class GetOccurrencesAwaitingReflectionQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetOccurrencesAwaitingReflectionQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<OccurrenceAwaitingReflectionDto>> HandleAsync(GetOccurrencesAwaitingReflectionQuery query, CancellationToken cancellationToken)
    {
        var candidates = await _repository.FindSealedWithinReflectionWindowAsync(query.TenantId, query.Self, query.Now, cancellationToken).ConfigureAwait(false);

        var inbox = new List<OccurrenceAwaitingReflectionDto>();
        foreach (var occurrence in candidates)
        {
            var edges = occurrence.PendingReflectionEdgesFor(query.Self, query.Now);
            if (edges.Count == 0)
                continue;

            // Students who were actually PRESENT, counted off the act itself. The teacher and the studio
            // are named in their own rows on the page, so they are not attendees of it (#2598).
            var studentsPresent = occurrence.Parts.Count(p =>
                p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present);

            inbox.Add(new OccurrenceAwaitingReflectionDto(
                occurrence.Id.Value,
                occurrence.SlotId.Value,
                occurrence.SealedAt!.Value,
                studentsPresent,
                edges.Select(e => new ReflectionEdgeDto(e.Subject.Opaque, e.EdgeKind)).ToList()));
        }

        return inbox;
    }
}
