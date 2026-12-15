// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

public sealed record EraseSettledTeacherGiftWordsCommand(PlatformActorId TeacherId, TeacherMembershipGiftId GiftId);

// #12603 (DEC-431) — a gift of a teacher's plan settled and its buyer's account is gone: the words leave the gift and the order that paid for it.
public sealed class EraseSettledTeacherGiftWordsHandler(ITeacherMembershipRepository teacher)
{
    public async Task HandleAsync(EraseSettledTeacherGiftWordsCommand command, CancellationToken cancellationToken)
    {
        var gift = await teacher.FindGiftOfTeacherAsync(command.GiftId, command.TeacherId, cancellationToken).ConfigureAwait(false);
        if (gift is null || !gift.EraseWordsOnceSettled())
            return;

        foreach (var order in await teacher.GetGiftOrdersByIdsAsync([new TeacherGiftOrderId(gift.PurchaseId)], cancellationToken).ConfigureAwait(false))
            order.EraseWordsOnceClosed();

        await teacher.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record EraseClosedTeacherGiftOrderWordsCommand(PlatformActorId Buyer, TeacherGiftOrderId OrderId);

// #12603 (DEC-431) — an order of a deleted buyer was cancelled or lapsed: no gift will carry its words anywhere.
public sealed class EraseClosedTeacherGiftOrderWordsHandler(ITeacherMembershipRepository teacher)
{
    public async Task HandleAsync(EraseClosedTeacherGiftOrderWordsCommand command, CancellationToken cancellationToken)
    {
        var order = await teacher.FindGiftOrderAsync(command.OrderId, command.Buyer, cancellationToken).ConfigureAwait(false);
        if (order is null || order.Status is not (TeacherGiftOrderStatus.Cancelled or TeacherGiftOrderStatus.Lapsed) || !order.EraseWordsOnceClosed())
            return;

        await teacher.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
