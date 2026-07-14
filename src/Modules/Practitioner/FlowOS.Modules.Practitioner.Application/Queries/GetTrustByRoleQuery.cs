using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// DEC-041 / act-and-presence §7 (#452) — per-role/edge-kind projection over the ONE ledger
// (trust-as-teacher ≠ trust-as-student) WITHOUT splitting it. Self-only (invariant 7 / DEC-035):
// the caller must be the actor themselves. A read model — owns no state, never mutates the aggregate.
public sealed record GetTrustByRoleQuery(PlatformActorId ActorId);

public sealed class GetTrustByRoleHandler
{
    private readonly ITrustLedgerRepository _repository;

    public GetTrustByRoleHandler(ITrustLedgerRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<RoleTrustBreakdown>> HandleAsync(
        GetTrustByRoleQuery query,
        CancellationToken cancellationToken)
    {
        var ledger = await _repository.FindByActorAsync(query.ActorId, cancellationToken)
            .ConfigureAwait(false);

        if (ledger is null)
            return [];

        // Only role-tagged entries contribute; group by (role, edge-kind) and sum the effective delta,
        // floored at zero on this group's aggregate (§5 — same rule as the ledger's overall Balance).
        // The ledger is never split — this is a lens over the one entry stream.
        return ledger.Entries
            .Where(e => e.Role is not null)
            .GroupBy(e => (Role: e.Role!.Value, e.EdgeKind))
            .Select(g => new RoleTrustBreakdown(
                g.Key.Role,
                g.Key.EdgeKind,
                Math.Max(0m, g.Sum(e => e.EffectiveDelta)),
                g.Count()))
            .OrderBy(b => b.Role)
            .ThenBy(b => b.EdgeKind)
            .ToList();
    }
}
