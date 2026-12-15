// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8363 (board EventFollower, D52-E5) — «або з абонемента простору» is drawn only when the space sells a plan that covers the class: the real client over the real
// query handler, the plans and the class's areas as doubles; and the view draws the clause only when told so.
public sealed class SpaceMembershipCoverageClientTests : FlowOSTestContext
{
    private static readonly TenantId Space = TenantId.New();
    private static readonly Guid Slot = Guid.NewGuid();
    private static readonly DateTimeOffset ClassStart = new(2099, 3, 3, 10, 0, 0, TimeSpan.Zero);

    private static Task<bool> Covers(PlanScope classAreas, params MembershipPlan[] plans)
    {
        var repository = Substitute.For<IMembershipPlanRepository>();
        repository.GetActiveAsync(Space, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<MembershipPlan>>(plans));
        var format = Substitute.For<ISlotFormatLookup>();
        format.AreasAsync(Space, Slot, Arg.Any<CancellationToken>()).Returns(Task.FromResult(classAreas));

        var services = new ServiceCollection()
            .AddSingleton(repository).AddSingleton(format).AddScoped<GetMembershipPlansHandler>()
            .BuildServiceProvider();
        return new SpaceMembershipCoverageClient(services.GetRequiredService<IServiceScopeFactory>()).CoversAsync(Space.Value, Slot, CancellationToken.None);
    }

    private static MembershipPlan Plan(PlanScope scope) => MembershipPlan.Create(Space, "Місяць", 8, false, 30, 80000, scope);

    [Fact]
    public async Task APlanOfTheSpaceThatCoversTheClassAreas_Covers()
    {
        Assert.True(await Covers(PlanScope.Group, Plan(PlanScope.Group)));
        Assert.True(await Covers(PlanScope.Group | PlanScope.Online, Plan(PlanScope.Online)));
    }

    [Fact]
    public async Task APlanForOtherAreasOnly_OrNoPlanAtAll_DoesNotCover()
    {
        Assert.False(await Covers(PlanScope.Individual, Plan(PlanScope.Group)));
        Assert.False(await Covers(PlanScope.Group));
    }

    [Fact]
    public void TheFollowerView_DrawsTheClauseOnlyWhenTold_AndNotForAFreeClass()
    {
        string Price(bool covered, long kopecks) => Render<EventFollowerView>(p => p
                .Add(c => c.Title, "Йога")
                .Add(c => c.StartUtc, ClassStart).Add(c => c.EndUtc, ClassStart.AddHours(1))
                .Add(c => c.PriceKopecks, kopecks).Add(c => c.CoveredBySpaceMembership, covered)
                .Add(c => c.OnUnfollow, Microsoft.AspNetCore.Components.EventCallback.Empty))
            .FindAll(".efv-value").Last().TextContent;

        Assert.Contains("or with the space membership", Price(covered: true, kopecks: 30000));
        Assert.DoesNotContain("membership", Price(covered: false, kopecks: 30000));
        Assert.DoesNotContain("membership", Price(covered: true, kopecks: 0));
    }
}
