// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

/// <summary>#12666 — the teacher's own abonement plans («Мої абонементи», board TeacherPackages, DEC-417). Every call is keyed by the signed-in teacher's actor id,
/// so a plan of another teacher, or of a studio, is never read or changed here.</summary>
public interface ITeacherMembershipPlansClient
{
    Task<IReadOnlyList<TeacherMembershipPlanDto>> GetPlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task<TeacherMembershipPlanDto> CreateAsync(PlatformActorId teacherId, TeacherPlanInput input, CancellationToken cancellationToken);

    Task<TeacherMembershipPlanDto> UpdateAsync(PlatformActorId teacherId, Guid planId, TeacherPlanInput input, bool isActive, CancellationToken cancellationToken);

    // «Продати абонемент» from the student card (board TeacherSellNoPay): the sale waits for the money in the teacher's «Оплати»; nothing is issued yet.
    Task<TeacherMembershipSaleDto> SellAsync(PlatformActorId teacherId, Guid planId, PlatformActorId studentId, DateOnly firstDay, CancellationToken cancellationToken);

    // The card's «Абонемент» row: the abonements this teacher sold to this student, never a studio's or another teacher's.
    Task<IReadOnlyList<TeacherMembershipDto>> GetSoldToAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken);
}

public sealed record TeacherPlanInput(string Name, int VisitCount, bool IsUnlimited, int ValidityDays, long PriceKopecks, PlanScope Scope, PlanGiftOfferEdit? GiftOffer = null);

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
}
