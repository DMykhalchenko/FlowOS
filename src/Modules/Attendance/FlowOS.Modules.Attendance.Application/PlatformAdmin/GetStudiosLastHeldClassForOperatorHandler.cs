// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;

namespace FlowOS.Modules.Attendance.Application.PlatformAdmin;

public sealed record GetStudiosLastHeldClassForOperatorQuery(OperatorContext Operator, IReadOnlyCollection<Guid> StudioIds);

/// <summary>A moment per space and nothing else: the type has no member that could carry a person (D34-S2, INV-PRIV-003).</summary>
public sealed record StudiosLastHeldClass(IReadOnlyDictionary<Guid, DateTimeOffset> LastSealedAt);

/// <summary>
/// When each space on the operator's list last held and closed a class (#7555, D34-S1: «остання активність»). Writes no audit entry of its own —
/// it is composed into the studios list, whose search the Platform module has already recorded.
/// </summary>
public sealed class GetStudiosLastHeldClassForOperatorHandler
{
    private readonly IActOccurrenceRepository _occurrences;

    public GetStudiosLastHeldClassForOperatorHandler(IActOccurrenceRepository occurrences) => _occurrences = occurrences;

    public async Task<StudiosLastHeldClass> HandleAsync(GetStudiosLastHeldClassForOperatorQuery query, CancellationToken cancellationToken)
    {
        if (query.StudioIds.Count == 0)
            return new StudiosLastHeldClass(new Dictionary<Guid, DateTimeOffset>());

        var last = await _occurrences.LastSealedAtForTenantsAsync([.. query.StudioIds.Select(id => new TenantId(id))], cancellationToken).ConfigureAwait(false);
        return new StudiosLastHeldClass(last.ToDictionary(x => x.Key.Value, x => x.Value));
    }
}
