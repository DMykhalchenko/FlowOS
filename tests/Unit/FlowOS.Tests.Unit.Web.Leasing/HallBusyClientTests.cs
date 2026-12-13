// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// D47-P3 (#10828 layer 3d-2). The busy handler is the real one and the doubles are the repositories at the module edges. What is pinned is what the client DOES with them: the stretches of one
// day on the studio's own wall clock, a stretch that runs to midnight ending at 00:00 of the next date, and a hall that is not this studio's refused like an unknown one.
public sealed class HallBusyClientTests
{
    private static readonly DateOnly Monday = new(2030, 10, 28);
    private static readonly DateTimeOffset Now = new(2030, 10, 28, 6, 0, 0, TimeSpan.Zero);

    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IHallRepository _halls = Substitute.For<IHallRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly ILeasedHostGrantRepository _grants = Substitute.For<ILeasedHostGrantRepository>();
    private readonly IRentalTermsRepository _terms = Substitute.For<IRentalTermsRepository>();
    private readonly Tenant _studio = Tenant.Create(TenantId.New(), "Studio", "studio");
    private readonly Hall _hall;

    public HallBusyClientTests()
    {
        _studio.UpdateStudioSettings("test", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", GeoCoordinates.Create(50.45, 30.52), Now);
        _tenants.FindAsync(_studio.Id, Arg.Any<CancellationToken>()).Returns(_studio);
        _hall = Hall.Create(_studio.Id, "Світлий зал", 14);
        _halls.FindAsync(_hall.Id, _studio.Id, Arg.Any<CancellationToken>()).Returns(_hall);
        _grants.ListForHallAsync(default, default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<LeasedHostGrant>>([]));
    }

    private static DateTimeOffset KyivToUtc(DateOnly day, int hour, int minute = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv")), TimeSpan.Zero);

    private void GivenSlots(params ScheduleSlot[] slots) =>
        _slots.GetOverlappingAsync(default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<ScheduleSlot>>(slots));

    private ScheduleSlot StudioClass(string title, DateTimeOffset start, DateTimeOffset end) =>
        ScheduleSlot.Create(_studio.Id, title, new TimeRange(start, end), 10, "yoga", _hall.Id, ownedBy: SlotOwner.Studio(_studio.Id));

    private HallBusyClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_tenants);
        services.AddSingleton(_terms);
        services.AddSingleton(new GetHallBusyIntervalsHandler(_halls, _slots, _grants));
        return new HallBusyClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private async Task<IReadOnlyList<HallBusySpan>> DayAsync() =>
        (await Client().ForMonthAsync(_studio.Id, _hall.Id.Value, Monday, null, CancellationToken.None))[Monday];

    // #7661 — one read answers every day of the month, the first and the last included, whatever day of it was asked about.
    [Fact]
    public async Task AMonth_IsOneRead_FromItsFirstDayToItsLast()
    {
        GivenSlots(
            StudioClass("Перший", KyivToUtc(new DateOnly(2030, 10, 1), 0), KyivToUtc(new DateOnly(2030, 10, 1), 1)),
            StudioClass("Останній", KyivToUtc(new DateOnly(2030, 10, 31), 23), KyivToUtc(new DateOnly(2030, 11, 1), 1)),
            StudioClass("Листопад", KyivToUtc(new DateOnly(2030, 11, 2), 10), KyivToUtc(new DateOnly(2030, 11, 2), 11)));

        var month = await Client().ForMonthAsync(_studio.Id, _hall.Id.Value, Monday, null, CancellationToken.None);

        Assert.Equal(31, month.Count);
        Assert.Equal("Перший", Assert.Single(month[new DateOnly(2030, 10, 1)]).Title);
        Assert.Equal(new DateTime(2030, 11, 1), Assert.Single(month[new DateOnly(2030, 10, 31)]).EndLocal);
        Assert.Equal(2, month.Values.Sum(spans => spans.Count));
        await _slots.ReceivedWithAnyArgs(1).GetOverlappingAsync(default, default, default, default, default, default, default);
    }

    [Fact]
    public async Task AClassOnTheHalfHour_IsReturnedOnTheStudiosWallClock_WithItsTitle()
    {
        GivenSlots(StudioClass("Pilates для спини", KyivToUtc(Monday, 19, 30), KyivToUtc(Monday, 20, 30)));

        var span = Assert.Single(await DayAsync());

        Assert.Equal(new DateTime(2030, 10, 28, 19, 30, 0), span.StartLocal);
        Assert.Equal(new DateTime(2030, 10, 28, 20, 30, 0), span.EndLocal);
        Assert.Equal(HallBusyKind.OwnSchedule, span.Kind);
        Assert.Equal("Pilates для спини", span.Title);
    }

    // A stretch that runs to midnight ends at 00:00 of the NEXT date: a time of day could not say it.
    [Fact]
    public async Task AClassOverMidnight_EndsAtMidnightOfTheNextDate_OnTheDayItStarted()
    {
        GivenSlots(StudioClass("Нічна практика", KyivToUtc(Monday, 23, 30), KyivToUtc(Monday.AddDays(1), 0, 45)));

        var span = Assert.Single(await DayAsync());

        Assert.Equal(new DateTime(2030, 10, 28, 23, 30, 0), span.StartLocal);
        Assert.Equal(new DateTime(2030, 10, 29, 0, 0, 0), span.EndLocal);
    }

    [Fact]
    public async Task ADayWithNothingOnIt_HasNoSpan()
    {
        GivenSlots();

        Assert.Empty(await DayAsync());
    }

    [Fact]
    public async Task ARentersClass_IsReturnedRented_WithNoTitle()
    {
        GivenSlots(ScheduleSlot.Create(
            _studio.Id, "Приватне заняття", new TimeRange(KyivToUtc(Monday, 14), KyivToUtc(Monday, 15)), 10, "yoga", _hall.Id,
            ownedBy: SlotOwner.Practitioner(PlatformActorId.New())));

        var span = Assert.Single(await DayAsync());

        Assert.Equal(HallBusyKind.Rented, span.Kind);
        Assert.Null(span.Title);
    }

    [Fact]
    public async Task AnUnknownStudio_AnotherStudiosHall_AndAnUnknownHall_AreTheSameRefusal()
    {
        GivenSlots();
        _tenants.FindAsync(Arg.Is<TenantId>(t => t != _studio.Id), Arg.Any<CancellationToken>()).Returns((Tenant?)null);

        var unknownStudio = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Client().ForMonthAsync(TenantId.New(), _hall.Id.Value, Monday, null, CancellationToken.None));
        var unknownHall = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Client().ForMonthAsync(_studio.Id, Guid.NewGuid(), Monday, null, CancellationToken.None));

        Assert.Equal("schedule.hall_not_found", unknownStudio.Message);
        Assert.Equal("schedule.hall_not_found", unknownHall.Message);
    }

    // D52-X42: «Вечір» of the time picker begins at the host's «Вечір з» (D18-EV), as minutes from midnight.
    [Fact]
    public async Task TheEveningFrom_IsTheHostsOwn_InMinutesFromMidnight()
    {
        var terms = RentalTerms.Create(
            _studio.Id, _hall.Id.Value, 30_000, 40_000, new TimeOnly(18, 30), 22 * 60, false, ConfirmationMode.Manual, 48, [], RentalHours.AllDay, true, Now);
        _terms.ResolveAsync(_studio.Id, _hall.Id.Value, Arg.Any<CancellationToken>()).Returns(terms);

        Assert.Equal(18 * 60 + 30, await Client().EveningFromMinutesAsync(_studio.Id, _hall.Id.Value, CancellationToken.None));
    }

    // A studio that never set its terms has no «Вечір з»: null, so the picker says 17:00 rather than a number this client made up.
    [Fact]
    public async Task AStudioWithNoTerms_HasNoEveningFrom()
    {
        _terms.ResolveAsync(_studio.Id, _hall.Id.Value, Arg.Any<CancellationToken>()).Returns((RentalTerms?)null);

        Assert.Null(await Client().EveningFromMinutesAsync(_studio.Id, _hall.Id.Value, CancellationToken.None));
    }
}
