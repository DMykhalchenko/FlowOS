// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// DEC-417 (#9266) — a teacher with no space creates a package plan in their own name.
public sealed record CreateTeacherMembershipPlanCommand(
    PlatformActorId TeacherId,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    PlanScope Scope = PlanScopes.Default,
    int? GiftValidMonths = null);

public sealed class CreateTeacherMembershipPlanHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public CreateTeacherMembershipPlanHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<TeacherMembershipPlanDto> HandleAsync(CreateTeacherMembershipPlanCommand command, CancellationToken cancellationToken)
    {
        var plan = TeacherMembershipPlan.Create(
            command.TeacherId, command.Name, command.VisitCount, command.IsUnlimited, command.ValidityDays,
            command.PriceKopecks, _time.GetUtcNow(), command.Scope, command.GiftValidMonths);
        await _repository.AddPlanAsync(plan, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TeacherMembershipPlanDto.From(plan);
    }
}
