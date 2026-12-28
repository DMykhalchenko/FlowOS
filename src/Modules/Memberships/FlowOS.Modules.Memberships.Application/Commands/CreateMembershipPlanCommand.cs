// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>
/// #3729 — every term is required. There is deliberately no default on <c>ValidityDays</c> (or any other
/// field): see <see cref="MembershipPlan.ValidityDays"/> for why a plausible fallback here would be
/// indistinguishable from a deliberate choice once stored.
/// </summary>
public sealed record CreateMembershipPlanCommand(
    TenantId TenantId,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    PlanScope Scope = PlanScopes.Default,
    int? PauseDaysAllowed = null,
    int? FirstVisitStartWithinDays = null,
    int? GiftValidMonths = null,
    string? TermsText = null,
    int Seats = 1,
    bool AllowsChildren = false);

public sealed class CreateMembershipPlanHandler
{
    private readonly IMembershipPlanRepository _repository;
    public CreateMembershipPlanHandler(IMembershipPlanRepository repository) => _repository = repository;

    public async Task<MembershipPlanDto> HandleAsync(CreateMembershipPlanCommand command, CancellationToken cancellationToken)
    {
        var plan = MembershipPlan.Create(
            command.TenantId, command.Name, command.VisitCount,
            command.IsUnlimited, command.ValidityDays, command.PriceKopecks, command.Scope, command.PauseDaysAllowed, command.FirstVisitStartWithinDays, command.GiftValidMonths, command.TermsText, command.Seats, command.AllowsChildren);
        await _repository.AddAsync(plan, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipPlanDto.From(plan);
    }
}
