// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

// #12603 — the buyer's own order. Keyed by the buyer, so another person's order is not found.
public sealed record GetTeacherGiftOrderQuery(TeacherGiftOrderId OrderId, PlatformActorId Buyer);

public sealed class GetTeacherGiftOrderHandler
{
    private readonly ITeacherMembershipRepository _repository;

    public GetTeacherGiftOrderHandler(ITeacherMembershipRepository repository) => _repository = repository;

    public async Task<TeacherGiftOrderDto?> HandleAsync(GetTeacherGiftOrderQuery query, CancellationToken cancellationToken)
    {
        var order = await _repository.FindGiftOrderAsync(query.OrderId, query.Buyer, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return null;

        var dto = TeacherGiftOrderDto.From(order);
        if (order.Status != TeacherGiftOrderStatus.Confirmed)
            return dto;

        // A spent or expired gift has no link to send on, so its code is not handed out again.
        var gift = await _repository.FindGiftByPurchaseAsync(order.Id.Value, query.Buyer, cancellationToken).ConfigureAwait(false);
        return gift is { State: GiftState.Issued } ? dto with { GiftCode = gift.Code.Value, GiftValidUntil = gift.ValidUntil } : dto;
    }
}
