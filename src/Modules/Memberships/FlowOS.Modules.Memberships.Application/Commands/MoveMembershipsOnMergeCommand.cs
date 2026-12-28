// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record MoveMembershipsOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);

// DEC-137 §4/§6 (#11580) — this module's step of the orchestrated account merge. Memberships holds person references of its own: the teacher's plans and packages (the teacher, and the student who holds a package)
// and, for a gift, the account that bought it, the account that activated it, the purchase's gift buyer, and the links into a shared membership (#13667). Until this step they kept the retired actor's id after a merge, so the surviving account did not hold
// what the person had bought or been given. Idempotent the way MoveGamificationOnMergeHandler is: the retired actor's rows are read fresh on every call, so a redelivered PlatformAccountsMerged finds nothing left.
// A studio's membership of a CLIENT is never read here: a CRM ClientId sharing the retired Guid is not that person (ADR-0019), and CRM's own merge step moves clients.
public sealed class MoveMembershipsOnMergeHandler
{
    private readonly ITeacherMembershipRepository _teacher;
    private readonly IMembershipGiftRepository _gifts;
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IMembershipInviteRepository _invites;

    public MoveMembershipsOnMergeHandler(ITeacherMembershipRepository teacher, IMembershipGiftRepository gifts, IMembershipPurchaseRepository purchases, IMembershipInviteRepository invites)
    {
        _teacher = teacher;
        _gifts = gifts;
        _purchases = purchases;
        _invites = invites;
    }

    public async Task HandleAsync(MoveMembershipsOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retired = PlatformActorId.From(command.RetiredAccountId);
        var survivor = PlatformActorId.From(command.SurvivorAccountId);

        foreach (var plan in await _teacher.GetPlansToMoveAsync(retired, cancellationToken).ConfigureAwait(false))
            plan.MoveActorOnMerge(retired, survivor);

        foreach (var membership in await _teacher.GetInvolvingAsync(retired, cancellationToken).ConfigureAwait(false))
            membership.MoveActorOnMerge(retired, survivor);

        foreach (var sale in await _teacher.GetSalesInvolvingAsync(retired, cancellationToken).ConfigureAwait(false))
            sale.MoveActorOnMerge(retired, survivor);

        foreach (var order in await _teacher.GetGiftOrdersInvolvingAsync(retired, cancellationToken).ConfigureAwait(false))
            order.MoveActorOnMerge(retired, survivor);

        foreach (var teacherGift in await _teacher.GetGiftsInvolvingAsync(retired, cancellationToken).ConfigureAwait(false))
            teacherGift.MoveActorOnMerge(retired, survivor);

        foreach (var gift in await _gifts.GetInvolvingActorAsync(retired, cancellationToken).ConfigureAwait(false))
            gift.MoveActorOnMerge(retired, survivor);

        foreach (var invite in await _invites.GetByActorAsync(retired, cancellationToken).ConfigureAwait(false))
            invite.MoveActorOnMerge(retired, survivor);

        foreach (var purchase in await _purchases.GetByGiftBuyerAsync(retired, cancellationToken).ConfigureAwait(false))
            purchase.MoveGiftBuyerOnMerge(retired, survivor);

        // One DbContext carries all these reads, so one save writes the person's rows together or not at all.
        await _teacher.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
