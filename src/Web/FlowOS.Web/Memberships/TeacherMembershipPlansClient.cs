// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

// Resolved per operation from a fresh DI child scope (ADR-0014): the page and its form live on one circuit beside other components.
public sealed class TeacherMembershipPlansClient : ITeacherMembershipPlansClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TeacherMembershipPlansClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<TeacherMembershipPlanDto>> GetPlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTeacherMembershipPlansHandler>()
            .HandleAsync(new GetTeacherMembershipPlansQuery(teacherId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<TeacherMembershipPlanDto> CreateAsync(PlatformActorId teacherId, TeacherPlanInput input, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CreateTeacherMembershipPlanHandler>()
            .HandleAsync(new CreateTeacherMembershipPlanCommand(teacherId, input.Name, input.VisitCount, input.IsUnlimited, input.ValidityDays, input.PriceKopecks, input.Scope, input.GiftOffer?.ValidMonths), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TeacherMembershipPlanDto> UpdateAsync(PlatformActorId teacherId, Guid planId, TeacherPlanInput input, bool isActive, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UpdateTeacherMembershipPlanHandler>()
            .HandleAsync(new UpdateTeacherMembershipPlanCommand(teacherId, new MembershipPlanId(planId), input.Name, input.VisitCount, input.IsUnlimited, input.ValidityDays, input.PriceKopecks, input.Scope, isActive, input.GiftOffer), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TeacherMembershipSaleDto> SellAsync(PlatformActorId teacherId, Guid planId, PlatformActorId studentId, DateOnly firstDay, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SellTeacherMembershipHandler>()
            .HandleAsync(new SellTeacherMembershipCommand(teacherId, new MembershipPlanId(planId), studentId, firstDay), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TeacherMembershipDto>> GetSoldToAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTeacherMembershipsForStudentsHandler>()
            .HandleAsync(new GetTeacherMembershipsForStudentsQuery(teacherId, [studentId]), cancellationToken).ConfigureAwait(false);
    }

    public async Task<SoldAbonementDetail?> GetSoldDetailAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var id = new MembershipId(membershipId);
        var repository = sp.GetRequiredService<ITeacherMembershipRepository>();
        var membership = await repository.FindAsync(id, teacherId, cancellationToken).ConfigureAwait(false);
        if (membership is null || membership.StudentId != studentId)
            return null;

        var sale = (await repository.GetSalesInvolvingAsync(teacherId, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(s => s.MembershipId == id && s.ActorId == teacherId && s.StudentId == studentId);
        return new SoldAbonementDetail(
            membership.IsUnlimited ? 0 : membership.RemainingVisits + membership.ConsumedVisits.Count,
            await MembershipVisits.ReadAsync(sp, membership.ConsumedVisits, cancellationToken).ConfigureAwait(false),
            sale is { PriceKopecks: > 0 } ? new MembershipPurchaseView(sale.SoldAt, sale.PriceKopecks) : null);
    }
}
