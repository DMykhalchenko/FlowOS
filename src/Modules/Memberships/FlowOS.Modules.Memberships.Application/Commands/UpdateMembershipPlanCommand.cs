// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record UpdateMembershipPlanCommand(
    TenantId TenantId,
    MembershipPlanId PlanId,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    PlanScope Scope,
    PlanPauseAllowanceEdit? PauseAllowance = null);

/// <summary>DEC-418 (#10847) — the edit form's say on the pause allowance. Absent (<c>null</c> on the command) means the form does not know the field and the stored allowance stays;
/// present with <c>Days = null</c> clears it («no rule»), with a number sets it (0 = the plan sells no pause).</summary>
public sealed record PlanPauseAllowanceEdit(int? Days);

public sealed class UpdateMembershipPlanHandler
{
    private readonly IMembershipPlanRepository _repository;
    private readonly TimeProvider _clock;

    public UpdateMembershipPlanHandler(IMembershipPlanRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<MembershipPlanDto> HandleAsync(UpdateMembershipPlanCommand command, CancellationToken cancellationToken)
    {
        var plan = await _repository.FindAsync(command.PlanId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.plan_not_found");
        plan.UpdateDetails(
            command.Name, command.VisitCount, command.IsUnlimited,
            command.ValidityDays, command.PriceKopecks, command.Scope);
        if (command.PauseAllowance is { } pause)
            plan.SetPauseAllowance(pause.Days, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipPlanDto.From(plan);
    }
}
