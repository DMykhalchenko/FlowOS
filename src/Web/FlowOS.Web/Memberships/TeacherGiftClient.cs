// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

// Resolved per operation from a fresh DI child scope (ADR-0014): the public pages share their circuit with other components.
public sealed class TeacherGiftClient : ITeacherGiftClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _release;

    public TeacherGiftClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate release)
    {
        _scopeFactory = scopeFactory;
        _release = release;
    }

    public async Task<IReadOnlyList<TeacherMembershipPlanDto>> GetGiftablePlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        if (!_release.IsEnabled(ReleaseFlags.MembershipsTeacherGift))
            return [];

        await using var scope = _scopeFactory.CreateAsyncScope();
        var plans = await scope.ServiceProvider.GetRequiredService<GetTeacherMembershipPlansHandler>()
            .HandleAsync(new GetTeacherMembershipPlansQuery(teacherId), cancellationToken).ConfigureAwait(false);
        return plans.Where(p => p.IsActive && p.GiftValidMonths is not null).ToList();
    }

    public async Task<TeacherGiftOrderDto> OrderAsync(
        PlatformActorId teacherId, Guid planId, PlatformActorId buyer, string? recipientName, string? wish, CancellationToken cancellationToken, Guid? order = null)
    {
        if (!_release.IsEnabled(ReleaseFlags.MembershipsTeacherGift))
            throw new InvalidOperationException("membership.plan_not_giftable");

        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OrderTeacherGiftHandler>()
            .HandleAsync(new OrderTeacherGiftCommand(teacherId, new MembershipPlanId(planId), buyer, recipientName, wish, order is { } named ? new TeacherGiftOrderId(named) : null), cancellationToken).ConfigureAwait(false);
    }

    public async Task<TeacherGiftOrderDto?> GetOrderAsync(Guid orderId, PlatformActorId buyer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTeacherGiftOrderHandler>()
            .HandleAsync(new GetTeacherGiftOrderQuery(new TeacherGiftOrderId(orderId), buyer), cancellationToken).ConfigureAwait(false);
    }
}
