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
    PlanPauseAllowanceEdit? PauseAllowance = null,
    PlanFirstVisitStartEdit? FirstVisitStart = null,
    PlanGiftOfferEdit? GiftOffer = null,
    PlanTermsEdit? Terms = null,
    PlanSharingEdit? Sharing = null);

/// <summary>DEC-418 (#10847) — the edit form's say on the pause allowance. Absent (<c>null</c> on the command) means the form does not know the field and the stored allowance stays;
/// present with <c>Days = null</c> clears it («no rule»), with a number sets it (0 = the plan sells no pause).</summary>
public sealed record PlanPauseAllowanceEdit(int? Days);

/// <summary>DEC-419 (#10848) — the edit form's say on the term start. Absent means the form does not know the field and the stored mode stays; present with <c>WithinDays = null</c> counts the term from the purchase,
/// with a number starts it at the first visit, no later than that many days after purchase.</summary>
public sealed record PlanFirstVisitStartEdit(int? WithinDays);

/// <summary>D52-X39 (#11551) — the edit form's say on gift sale. Absent means the form does not draw the group and the stored offer stays; present with <c>ValidMonths = null</c> takes the plan off gift sale,
/// with a number sells it as a gift that can be activated for that many months.</summary>
public sealed record PlanGiftOfferEdit(int? ValidMonths);

/// <summary>#10850 — the edit form's say on the «Умови користування» text. Absent means the form does not draw the field and the stored text stays; present with <c>Text = null</c> (or blank) clears it, with text sets it.</summary>
public sealed record PlanTermsEdit(string? Text);

/// <summary>DEC-451 — the edit form's say on who uses the membership. Absent means the form does not draw the group and the stored setting stays.</summary>
public sealed record PlanSharingEdit(int Seats, bool AllowsChildren);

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
        if (command.FirstVisitStart is { } start)
            plan.SetFirstVisitStart(start.WithinDays, _clock.GetUtcNow());
        if (command.GiftOffer is { } gift)
            plan.SetGiftOffer(gift.ValidMonths, _clock.GetUtcNow());
        if (command.Terms is { } terms)
            plan.SetTermsText(terms.Text, _clock.GetUtcNow());
        if (command.Sharing is { } sharing)
            plan.SetSharing(sharing.Seats, sharing.AllowsChildren, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipPlanDto.From(plan);
    }
}
