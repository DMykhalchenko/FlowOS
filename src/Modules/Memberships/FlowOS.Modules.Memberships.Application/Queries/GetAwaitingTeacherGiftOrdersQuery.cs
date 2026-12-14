// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Memberships.Application.Queries;

// #12603 (D52-X88) — the teacher's gift orders waiting for their «Прийняти». An order past its seven days is not listed: it can no longer be confirmed.
public sealed record GetAwaitingTeacherGiftOrdersQuery(PlatformActorId TeacherId);

public sealed class GetAwaitingTeacherGiftOrdersHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public GetAwaitingTeacherGiftOrdersHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<IReadOnlyList<TeacherGiftOrderDto>> HandleAsync(GetAwaitingTeacherGiftOrdersQuery query, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var orders = await _repository.GetAwaitingGiftOrdersAsync(query.TeacherId, cancellationToken).ConfigureAwait(false);
        return [.. orders.Where(o => !o.IsDue(now)).Select(TeacherGiftOrderDto.From)];
    }
}
