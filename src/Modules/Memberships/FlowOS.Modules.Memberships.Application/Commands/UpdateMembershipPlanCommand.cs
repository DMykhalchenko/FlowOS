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
    bool CoversIndividualSessions);

public sealed class UpdateMembershipPlanHandler
{
    private readonly IMembershipPlanRepository _repository;
    public UpdateMembershipPlanHandler(IMembershipPlanRepository repository) => _repository = repository;

    public async Task<MembershipPlanDto> HandleAsync(UpdateMembershipPlanCommand command, CancellationToken cancellationToken)
    {
        var plan = await _repository.FindAsync(command.PlanId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.plan_not_found");
        plan.UpdateDetails(
            command.Name, command.VisitCount, command.IsUnlimited,
            command.ValidityDays, command.PriceKopecks, command.CoversIndividualSessions);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipPlanDto.From(plan);
    }
}
