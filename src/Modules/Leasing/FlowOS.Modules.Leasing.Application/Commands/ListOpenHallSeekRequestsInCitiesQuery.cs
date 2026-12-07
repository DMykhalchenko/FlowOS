// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Commands;

// «Шукають зал» at the host (D52-X63b, #12320 layer 3): the open requests in the cities the host's rentable halls stand in. The caller
// (the Web layer) knows the city of a space and the person's name; Leasing knows the request and answers by city only.
public sealed record ListOpenHallSeekRequestsInCitiesQuery(IReadOnlyCollection<string> CitySlugs);

public sealed record HallSeekRequestForHostDto(
    Guid Id,
    PlatformActorId TeacherActorId,
    HallSeekWhen When,
    HallSeekPlace Place,
    HallSeekDuration Duration,
    HallSeekArrangement Arrangement,
    long? MaxHourPriceKopecks,
    int People,
    IReadOnlyList<string> Needs,
    string? Discipline);

public sealed class ListOpenHallSeekRequestsInCitiesHandler
{
    // A host reads a screenful; the newest requests come first, so a bound drops the oldest.
    public const int MaxRows = 100;

    private readonly IHallSeekRepository _requests;
    private readonly TimeProvider _clock;

    public ListOpenHallSeekRequestsInCitiesHandler(IHallSeekRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task<IReadOnlyList<HallSeekRequestForHostDto>> HandleAsync(ListOpenHallSeekRequestsInCitiesQuery query, CancellationToken cancellationToken)
    {
        var rows = await _requests.ListOpenInCitiesAsync(query.CitySlugs, _clock.GetUtcNow(), MaxRows, cancellationToken).ConfigureAwait(false);
        return
        [
            .. rows.Select(r => new HallSeekRequestForHostDto(
                r.Id.Value, r.TeacherActorId, r.When, r.Place, r.Duration, r.Arrangement, r.MaxHourPriceKopecks, r.People, r.Needs, r.Discipline)),
        ];
    }
}
