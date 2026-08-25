// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #4435 — the busy-block half of conflict detection. Deliberately returns only start/end (mirrors
// PractitionerCalendarBusyBlock's own privacy-by-construction: there is no content field to leak). The
// other half (the practitioner's own Scheduling sessions) cannot live in this handler — Practitioner must
// not reference Scheduling — so the full conflict composition is a Web-layer query
// (GetPractitionerCalendarConflictsQuery) that calls this one and Scheduling's GetTeacherCommitmentsQuery.
public sealed record GetPractitionerCalendarBusyBlocksQuery(PlatformActorId ActorId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetPractitionerCalendarBusyBlocksHandler
{
    private readonly IPractitionerCalendarBusyBlockRepository _blocks;

    public GetPractitionerCalendarBusyBlocksHandler(IPractitionerCalendarBusyBlockRepository blocks) => _blocks = blocks;

    public async Task<IReadOnlyList<PractitionerCalendarBusyRange>> HandleAsync(
        GetPractitionerCalendarBusyBlocksQuery query, CancellationToken cancellationToken)
    {
        var blocks = await _blocks
            .GetByActorAndWindowAsync(query.ActorId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return blocks.Select(b => new PractitionerCalendarBusyRange(b.StartUtc, b.EndUtc)).ToList();
    }
}
