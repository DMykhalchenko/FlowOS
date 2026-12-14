// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #12603 (D52-X88) — the teacher took the money for a gift: the code is made now. SellerZone is the teacher's calendar, in which the gift's last day is counted.
public sealed record ConfirmTeacherGiftOrderCommand(
    PlatformActorId TeacherId, TeacherGiftOrderId OrderId, TeacherSalePaymentMethod Method, TimeZoneInfo SellerZone);

public sealed class ConfirmTeacherGiftOrderHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public ConfirmTeacherGiftOrderHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<TeacherGiftOrderDto> HandleAsync(ConfirmTeacherGiftOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await _repository.FindGiftOrderOfTeacherAsync(command.OrderId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.gift_order_not_found");
        var gift = order.ConfirmPayment(command.Method, GiftCode.New(), _time.GetUtcNow(), command.SellerZone);
        await _repository.AddGiftAsync(gift, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TeacherGiftOrderDto.From(order);
    }
}
