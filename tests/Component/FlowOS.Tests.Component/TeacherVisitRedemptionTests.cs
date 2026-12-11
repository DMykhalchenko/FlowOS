// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Adapters;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12666 (DEC-417 item 4) — a visit at the teacher's own class is drawn from the student's abonement of that teacher, through the
// real Redeem handler over real aggregates; the store is a double keyed by the teacher, as the real one is.
public sealed class TeacherVisitRedemptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassEnd = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstDay = new(2026, 12, 1);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly List<TeacherMembership> _sold = [];
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private int _slotReads;

    [Fact]
    public async Task AtTheTeachersClassWithNoStudio_TheValidAbonementThatEndsSoonest_LosesOneVisit()
    {
        var later = Sell(_teacher, _student, visits: 4, days: 30);
        var sooner = Sell(_teacher, _student, visits: 4, days: 10);
        var otherTeachers = Sell(PlatformActorId.New(), _student, visits: 4, days: 5);
        var slot = TeachersSlot(tenant: null);

        await Build(flagOn: true).RedeemAsync(slot.Id.Value, ClassEnd, [Present(_student)], default);

        Assert.Equal(3, sooner.RemainingVisits);
        Assert.Equal(4, later.RemainingVisits);
        Assert.Equal(4, otherTeachers.RemainingVisits);
    }

    [Fact]
    public async Task AtTheTeachersClassInARentedHall_TheTeachersAbonementIsDrawn()
    {
        var abonement = Sell(_teacher, _student, visits: 4, days: 30);
        var slot = TeachersSlot(tenant: TenantId.New());

        await Build(flagOn: true).RedeemAsync(slot.Id.Value, ClassEnd, [Present(_student)], default);

        Assert.Equal(3, abonement.RemainingVisits);
    }

    [Fact]
    public async Task AtAStudiosOwnClass_NoTeacherAbonementIsDrawn()
    {
        var abonement = Sell(_teacher, _student, visits: 4, days: 30);
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(TenantId.New(), "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New());
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);

        await Build(flagOn: true).RedeemAsync(slot.Id.Value, ClassEnd, [Present(_student)], default);

        Assert.Equal(4, abonement.RemainingVisits);
    }

    [Fact]
    public async Task AnAbonementThatEndedBeforeTheClass_IsNotDrawn_AndNothingThrows()
    {
        var ended = Sell(_teacher, _student, visits: 4, days: 2);
        var slot = TeachersSlot(tenant: null);

        await Build(flagOn: true).RedeemAsync(slot.Id.Value, ClassEnd, [Present(_student)], default);

        Assert.Equal(4, ended.RemainingVisits);
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsReadOrDrawn()
    {
        var abonement = Sell(_teacher, _student, visits: 4, days: 30);
        var slot = TeachersSlot(tenant: null);

        await Build(flagOn: false).RedeemAsync(slot.Id.Value, ClassEnd, [Present(_student)], default);

        Assert.Equal(4, abonement.RemainingVisits);
        Assert.Equal(0, _slotReads);
    }

    private TeacherMembership Sell(PlatformActorId teacher, PlatformActorId student, int visits, int days)
    {
        var membership = TeacherMembershipPlan.Create(teacher, "Пакет", visits, false, days, 80000, Now).Sell(student, FirstDay, Now);
        _sold.Add(membership);
        return membership;
    }

    private ScheduleSlot TeachersSlot(TenantId? tenant)
    {
        var start = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(
            tenant, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha",
            hallId: tenant is null ? null : HallId.New(), location: tenant is null ? "Park" : null, ownedBy: SlotOwner.Practitioner(_teacher));
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _slotReads++;
            return slot;
        });
        return slot;
    }

    private static SealedPresence Present(PlatformActorId student) => new(Guid.NewGuid(), TrustSubjectRef.From(student));

    private TeacherVisitRedemption Build(bool flagOn)
    {
        var repository = Substitute.For<ITeacherMembershipRepository>();
        repository.GetSoldToAsync(Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(ci => (IReadOnlyList<TeacherMembership>)_sold
                .Where(m => m.ActorId == ci.ArgAt<PlatformActorId>(0) && ci.ArgAt<IReadOnlyCollection<PlatformActorId>>(1).Contains(m.StudentId))
                .ToList());
        repository.FindAsync(Arg.Any<MembershipId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(ci => _sold.SingleOrDefault(m => m.Id == ci.ArgAt<MembershipId>(0) && m.ActorId == ci.ArgAt<PlatformActorId>(1)));

        var services = new ServiceCollection()
            .AddSingleton(repository)
            .AddSingleton(_slots)
            .AddSingleton(TimeProvider.System)
            .AddScoped<GetTeacherMembershipsForStudentsHandler>()
            .AddScoped<RedeemTeacherMembershipVisitHandler>()
            .BuildServiceProvider();

        IReleaseFlagGate flags = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.MembershipsTeacherSales) : new OffReleaseFlagGate();
        return new TeacherVisitRedemption(
            services.GetRequiredService<IServiceScopeFactory>(), flags, new StudioTime(new ConfigurationBuilder().Build()),
            NullLogger<TeacherVisitRedemption>.Instance);
    }
}
