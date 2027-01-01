// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #12603 (D52-X88) — a person orders a teacher's plan as a gift and will pay the teacher directly. The plan is looked up by the teacher's id, so another teacher's
// plan (or a space's) is simply not found. Nothing is issued here.
/// <param name="OrderId">The order as the caller named it before sending (#14051): sent again after a lost answer, it is the order already placed.</param>
public sealed record OrderTeacherGiftCommand(
    PlatformActorId TeacherId, MembershipPlanId PlanId, PlatformActorId Buyer, string? RecipientName, string? Wish, TeacherGiftOrderId? OrderId = null);

public sealed class OrderTeacherGiftHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public OrderTeacherGiftHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<TeacherGiftOrderDto> HandleAsync(OrderTeacherGiftCommand command, CancellationToken cancellationToken)
    {
        if (command.OrderId is { } named && await _repository.FindGiftOrderAsync(named, command.Buyer, cancellationToken).ConfigureAwait(false) is { } placed)
        {
            return placed.ActorId == command.TeacherId && placed.PlanId == command.PlanId
                ? TeacherGiftOrderDto.From(placed)
                : throw new InvalidOperationException("membership.plan_not_found");
        }

        var plan = await _repository.FindPlanAsync(command.PlanId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.plan_not_found");
        var order = plan.OrderGift(command.Buyer, command.RecipientName, command.Wish, _time.GetUtcNow(), command.OrderId);
        await _repository.AddGiftOrderAsync(order, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TeacherGiftOrderDto.From(order);
    }
}
