// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>
/// Puts a plan on sale or withdraws it. One command with a flag rather than an Activate/Deactivate pair,
/// because the two differ only in the boolean and the aggregate makes both idempotent.
///
/// <para>Withdrawing does NOT revoke memberships already issued from the plan — see
/// <see cref="Domain.Aggregates.MembershipPlan.Deactivate"/>.</para>
/// </summary>
public sealed record SetMembershipPlanActiveCommand(TenantId TenantId, MembershipPlanId PlanId, bool IsActive);

public sealed class SetMembershipPlanActiveHandler
{
    private readonly IMembershipPlanRepository _repository;
    public SetMembershipPlanActiveHandler(IMembershipPlanRepository repository) => _repository = repository;

    public async Task<MembershipPlanDto> HandleAsync(SetMembershipPlanActiveCommand command, CancellationToken cancellationToken)
    {
        var plan = await _repository.FindAsync(command.PlanId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.plan_not_found");

        if (command.IsActive)
            plan.Activate();
        else
            plan.Deactivate();

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipPlanDto.From(plan);
    }
}
