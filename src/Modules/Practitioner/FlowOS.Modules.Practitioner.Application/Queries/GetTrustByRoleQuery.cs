// SPDX-License-Identifier: Apache-2.0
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

        // Only role-tagged entries contribute; group by (role, edge-kind) and sum the effective delta.
        // The ledger is never split — this is a lens over the one entry stream.
        //
        // The sum is SIGNED, deliberately (#4030). It used to be floored per group with Math.Max(0m, …)
        // "same rule as Balance", but §5's floor is on Довіра — the one public number — and this is
        // neither: it is a self-only diagnostic (DEC-035/DEC-041, enforced by the claims-derived actorId
        // above). Flooring here made the direction structurally unable to read Weakened, so a teacher
        // with three KnowledgeWeakened and nothing else rendered "Neutral · 3 acts": the act count moved
        // and the direction could not. Group sums do not reconcile to Balance and are not meant to —
        // Balance floors once, over the whole ledger, after this lens is done with it.
        return ledger.Entries
            .Where(e => e.Role is not null)
            .GroupBy(e => (Role: e.Role!.Value, e.EdgeKind))
            .Select(g => new RoleTrustBreakdown(
                g.Key.Role,
                g.Key.EdgeKind,
                g.Sum(e => e.EffectiveDelta),
                g.Count()))
            .OrderBy(b => b.Role)
            .ThenBy(b => b.EdgeKind)
            .ToList();
    }
}
