// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record CreateMembershipCommand(
    TenantId TenantId,
    MembershipClientId ClientId,
    string PlanName,
    int Visits,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    bool IsUnlimited = false,
    int? PauseDaysAllowed = null,
    int? FirstVisitStartWithinDays = null,
    Guid? SourcePlanId = null,
    int Seats = 1,
    bool AllowsChildren = false);

public sealed class CreateMembershipHandler
{
    private readonly IMembershipRepository _repository;
    public CreateMembershipHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<MembershipDto> HandleAsync(CreateMembershipCommand command, CancellationToken cancellationToken)
    {
        // DEC-419: a first-visit term is issued with the WIDEST window it could end with — the term counted from the latest start — exactly as a purchase is
        // (MembershipPurchase.TermWindowFrom); the first consumed visit pulls it in.
        var validUntil = command.ValidUntil;
        DateOnly? termStartLatestOn = null;
        if (command.FirstVisitStartWithinDays is { } within)
        {
            if (within is < 1 or > MembershipPlan.FirstVisitStartDaysMax)
                throw new InvalidOperationException("membership.plan_first_visit_start_invalid");

            validUntil = validUntil.AddDays(within);
            termStartLatestOn = DateOnly.FromDateTime(command.ValidFrom.UtcDateTime).AddDays(within);
        }

        var membership = Membership.Create(
            command.TenantId, command.ClientId, command.PlanName,
            command.Visits, command.ValidFrom, validUntil, command.IsUnlimited,
            pauseDaysAllowed: command.PauseDaysAllowed, termStartLatestOn: termStartLatestOn, sourcePlanId: command.SourcePlanId,
            seats: command.Seats, allowsChildren: command.AllowsChildren);
        await _repository.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipDto.From(membership);
    }
}
