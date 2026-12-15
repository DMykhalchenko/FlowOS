// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

// #12603 (board TeacherPackagesGifts) — the teacher's gifts that are not activated, and those past their date whose money is still to go back.
public sealed record GetTeacherOpenGiftsQuery(PlatformActorId TeacherId);

public sealed record TeacherOpenGiftDto(
    Guid Id,
    Guid BuyerId,
    string PlanName,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    string RecipientName,
    DateTimeOffset ValidUntil,
    // Past its date: it can no longer be activated and the money is owed back.
    bool ReturnDue);

public sealed class GetTeacherOpenGiftsHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public GetTeacherOpenGiftsHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<IReadOnlyList<TeacherOpenGiftDto>> HandleAsync(GetTeacherOpenGiftsQuery query, CancellationToken cancellationToken)
    {
        var gifts = await _repository.GetOpenGiftsOfTeacherAsync(query.TeacherId, cancellationToken).ConfigureAwait(false);
        if (gifts.Count == 0)
            return [];

        var orders = (await _repository.GetGiftOrdersByIdsAsync([.. gifts.Select(g => new TeacherGiftOrderId(g.PurchaseId))], cancellationToken).ConfigureAwait(false))
            .ToDictionary(o => o.Id.Value);
        var now = _time.GetUtcNow();
        return
        [
            .. gifts.Where(g => orders.ContainsKey(g.PurchaseId)).Select(g =>
            {
                var order = orders[g.PurchaseId];
                return new TeacherOpenGiftDto(
                    g.Id.Value, g.Buyer.Value, g.PlanName, order.VisitCount, order.IsUnlimited, order.ValidityDays, order.PriceKopecks, g.RecipientName, g.ValidUntil,
                    g.State == GiftState.Expired || g.IsPastDate(now));
            }),
        ];
    }
}
