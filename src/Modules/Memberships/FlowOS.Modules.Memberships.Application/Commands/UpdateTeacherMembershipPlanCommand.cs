// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #12666 — the teacher's edit of their own plan, with its sale state («продається» / «знято з продажу»). A plan of another teacher is not found.
public sealed record UpdateTeacherMembershipPlanCommand(
    PlatformActorId TeacherId,
    MembershipPlanId PlanId,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    PlanScope Scope,
    bool IsActive,
    PlanGiftOfferEdit? GiftOffer = null);

public sealed class UpdateTeacherMembershipPlanHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public UpdateTeacherMembershipPlanHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<TeacherMembershipPlanDto> HandleAsync(UpdateTeacherMembershipPlanCommand command, CancellationToken cancellationToken)
    {
        var plan = await _repository.FindPlanAsync(command.PlanId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.plan_not_found");
        plan.UpdateDetails(command.Name, command.VisitCount, command.IsUnlimited, command.ValidityDays, command.PriceKopecks, command.Scope, _time.GetUtcNow());
        if (command.GiftOffer is { } gift)
            plan.SetGiftOffer(gift.ValidMonths, _time.GetUtcNow());
        if (command.IsActive)
            plan.Activate();
        else
            plan.Deactivate();
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TeacherMembershipPlanDto.From(plan);
    }
}
