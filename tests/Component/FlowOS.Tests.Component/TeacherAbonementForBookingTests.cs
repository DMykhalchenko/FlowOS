// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12666 — the abonement a student books a teacher's own class on: their valid one of THAT teacher, the soonest-ending, on the class's day.
public sealed class TeacherAbonementForBookingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstDay = new(2099, 1, 1);
    private static readonly DateTimeOffset ClassStart = new(2099, 1, 5, 9, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly List<TeacherMembership> _sold = [];

    [Fact]
    public async Task ThePick_IsTheValidAbonementOfThisTeacherThatEndsSoonest()
    {
        Sell(_teacher, _student, visits: 4, days: 30);
        var sooner = Sell(_teacher, _student, visits: 4, days: 10);
        Sell(PlatformActorId.New(), _student, visits: 4, days: 6);
        Sell(_teacher, _student, visits: 4, days: 2);

        var picked = await Build(flagOn: true).FindAsync(TeachersSlot(), _student, default);

        Assert.Equal(sooner.Id.Value, picked);
    }

    [Fact]
    public async Task WithNoValidAbonement_ThereIsNoPick()
    {
        Sell(_teacher, _student, visits: 4, days: 2);

        Assert.Null(await Build(flagOn: true).FindAsync(TeachersSlot(), _student, default));
    }

    [Fact]
    public async Task AtAStudiosOwnClass_OrWithTheFlagOff_ThereIsNoPick()
    {
        Sell(_teacher, _student, visits: 4, days: 30);
        var studioSlot = ScheduleSlot.Create(TenantId.New(), "Hatha", new TimeRange(ClassStart, ClassStart.AddHours(1)), 10, "Hatha", HallId.New());

        Assert.Null(await Build(flagOn: true).FindAsync(studioSlot, _student, default));
        Assert.Null(await Build(flagOn: false).FindAsync(TeachersSlot(), _student, default));
    }

    private TeacherMembership Sell(PlatformActorId teacher, PlatformActorId student, int visits, int days)
    {
        var membership = TeacherMembershipPlan.Create(teacher, "Пакет", visits, false, days, 80000, Now).Sell(student, FirstDay, Now);
        _sold.Add(membership);
        return membership;
    }

    // ScheduleSlot.Create refuses a start in the past against the real clock, so the class and the abonements' first day are far ahead.
    private ScheduleSlot TeachersSlot() =>
        ScheduleSlot.Create(
            null, "Hatha", new TimeRange(ClassStart, ClassStart.AddHours(1)), 10, "Hatha", hallId: null,
            location: "Park", ownedBy: SlotOwner.Practitioner(_teacher));

    private TeacherAbonementForBooking Build(bool flagOn)
    {
        var repository = Substitute.For<ITeacherMembershipRepository>();
        repository.GetSoldToAsync(Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(ci => (IReadOnlyList<TeacherMembership>)_sold
                .Where(m => m.ActorId == ci.ArgAt<PlatformActorId>(0) && ci.ArgAt<IReadOnlyCollection<PlatformActorId>>(1).Contains(m.StudentId))
                .ToList());

        var services = new ServiceCollection()
            .AddSingleton(repository)
            .AddScoped<GetTeacherMembershipsForStudentsHandler>()
            .BuildServiceProvider();

        IReleaseFlagGate flags = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.MembershipsTeacherSales) : new OffReleaseFlagGate();
        return new TeacherAbonementForBooking(services.GetRequiredService<IServiceScopeFactory>(), flags, new StudioTime(new ConfigurationBuilder().Build()));
    }
}
