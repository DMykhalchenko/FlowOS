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
        return order is null ? null : TeacherGiftOrderDto.From(order);
    }
}
