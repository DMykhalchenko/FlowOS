// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// DEC-417 (#9266) — the teacher sells one of their own plans to a student, who is a platform actor. The plan is looked up by
// the teacher's id, so another teacher's plan (or a studio's) is simply not found. Taking the payment is a separate step.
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

    public async Task<TeacherMembershipDto> HandleAsync(SellTeacherMembershipCommand command, CancellationToken cancellationToken)
    {
        var plan = await _repository.FindPlanAsync(command.PlanId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.plan_not_found");
        var membership = plan.Sell(command.StudentId, command.FirstDay, _time.GetUtcNow());
        await _repository.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TeacherMembershipDto.From(membership);
    }
}
