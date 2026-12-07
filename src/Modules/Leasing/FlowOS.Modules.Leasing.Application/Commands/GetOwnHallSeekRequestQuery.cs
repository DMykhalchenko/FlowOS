// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Commands;

public sealed record GetOwnHallSeekRequestQuery(PlatformActorId TeacherActorId);

// What the teacher's own sheet shows. An Open request past its expiry that the sweep has not reached yet is not shown as live.
public sealed record HallSeekRequestDto(
    Guid Id,
    HallSeekWhen When,
    HallSeekPlace Place,
    HallSeekDuration Duration,
    HallSeekArrangement Arrangement,
    long? MaxHourPriceKopecks,
    int People,
    IReadOnlyList<string> Needs,
    string? Discipline,
    DateTimeOffset ExpiresAtUtc);

public sealed class GetOwnHallSeekRequestHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly TimeProvider _clock;

    public GetOwnHallSeekRequestHandler(IHallSeekRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task<HallSeekRequestDto?> HandleAsync(GetOwnHallSeekRequestQuery query, CancellationToken cancellationToken)
    {
        var request = await _requests.FindOpenAsync(query.TeacherActorId, cancellationToken).ConfigureAwait(false);
        if (request is null || !request.IsOpenAt(_clock.GetUtcNow()))
            return null;

        return new HallSeekRequestDto(
            request.Id.Value, request.When, request.Place, request.Duration, request.Arrangement,
            request.MaxHourPriceKopecks, request.People, [.. request.Needs], request.Discipline, request.ExpiresAtUtc);
    }
}
