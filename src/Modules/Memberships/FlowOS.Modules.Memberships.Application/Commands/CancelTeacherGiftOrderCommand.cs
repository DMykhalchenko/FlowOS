// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #12603 (D52-X88) — the teacher cancels a gift order that was not paid.
public sealed record CancelTeacherGiftOrderCommand(PlatformActorId TeacherId, TeacherGiftOrderId OrderId);

public sealed class CancelTeacherGiftOrderHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public CancelTeacherGiftOrderHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<TeacherGiftOrderDto> HandleAsync(CancelTeacherGiftOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await _repository.FindGiftOrderOfTeacherAsync(command.OrderId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.gift_order_not_found");
        order.Cancel(_time.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TeacherGiftOrderDto.From(order);
    }
}
