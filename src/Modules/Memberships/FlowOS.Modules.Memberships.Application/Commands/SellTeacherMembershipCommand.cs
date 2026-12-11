// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// DEC-417 (#9266) — the teacher sells one of their own plans to a student, who is a platform actor. The plan is looked up by
// the teacher's id, so another teacher's plan (or a studio's) is simply not found. #12666 (owner 11.12, option c): the sale waits for the money,
// and the abonement is issued only when the teacher accepts the money (the accept step of the sale) — there is no Order (DEC-107).
public sealed record SellTeacherMembershipCommand(
    PlatformActorId TeacherId,
    MembershipPlanId PlanId,
    PlatformActorId StudentId,
    DateOnly FirstDay);

public sealed class SellTeacherMembershipHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public SellTeacherMembershipHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<TeacherMembershipSaleDto> HandleAsync(SellTeacherMembershipCommand command, CancellationToken cancellationToken)
    {
        var plan = await _repository.FindPlanAsync(command.PlanId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.plan_not_found");
        var sale = plan.StartSale(command.StudentId, command.FirstDay, _time.GetUtcNow());
        await _repository.AddSaleAsync(sale, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TeacherMembershipSaleDto.From(sale);
    }
}
