// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #12603 (board TeacherGiftReturn) — the teacher records that the money for an unactivated gift past its date went back to the buyer. The sweep may not have stored the expiry yet.
public sealed record RefundTeacherGiftCommand(PlatformActorId TeacherId, TeacherMembershipGiftId GiftId, TeacherSalePaymentMethod Method);

public sealed class RefundTeacherGiftHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public RefundTeacherGiftHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task HandleAsync(RefundTeacherGiftCommand command, CancellationToken cancellationToken)
    {
        var gift = await _repository.FindGiftOfTeacherAsync(command.GiftId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("gift.not_found");
        var now = _time.GetUtcNow();
        // A gift still inside its date is not returned from here: the recipient may yet activate it.
        if (gift.State == GiftState.Issued)
            gift.Expire(now);

        gift.Refund(now, command.Method);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
