// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10378 / DEC-409 — the consumer of the alarm state: once a minute the classes of the spaces in an alarm go into it, and out of it. Decided by the owner 2026-11-14: a class is in the window
// when it is running now or starts within 60 minutes; a class that enters the window during an alarm goes into it that minute; a manual alarm is ended only by a manual all-clear.
public sealed class AlarmConsumerSweeperTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly List<ScheduleSlot> _slots = [];
    private readonly List<Tenant> _tenants = [];
    private readonly HashSet<TenantId> _manualSpaces = [];
    private ActiveAlarmState _state = ActiveAlarmState.None;
    private bool _flagOn = true;
    private (DateTimeOffset From, DateTimeOffset To)? _asked;
    private IReadOnlyCollection<TenantId>? _askedSpaces;
    private readonly List<ActionItem> _items = [];

    private Tenant Space(string name, string? locality)
    {
        var tenant = Tenant.Create(TenantId.New(), name, name.ToLowerInvariant().Replace(' ', '-'));
        tenant.ChangeAddress("owner", "вул. Тестова, 1", locality, null, null, Now);
        _tenants.Add(tenant);
        return tenant;
    }

    private ScheduleSlot Class(Tenant space, TimeSpan startsIn, bool open = true, bool inAlarm = false)
    {
        var slot = ScheduleSlot.Create(space.Id, "Yoga", new TimeRange(Now + startsIn, Now + startsIn + TimeSpan.FromHours(1)), 8, "Hatha", null);
        if (open)
            slot.OpenBooking();
        if (inAlarm)
            slot.EnterAlarm(Now.AddMinutes(-5));
        _slots.Add(slot);
        return slot;
    }

    private void RedRegions(params string[] uids) => _state = _state with { RedRegions = uids.ToHashSet() };

    private void YellowRegions(params string[] uids) => _state = _state with { YellowRegions = uids.ToHashSet() };

    private void ManualRed(Tenant space) => _state = _state with { ManualRedSpaces = new HashSet<Guid> { space.Id.Value } };

    private AlarmConsumerSweeper Sweeper()
    {
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.IntegrationsAirAlarmSource).Returns(_flagOn);

        var states = Substitute.For<IAlarmStateReader>();
        states.ReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_state));

        var spaceSources = Substitute.For<ISpaceAlarmSourceRepository>();
        spaceSources.ListManualAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlySet<TenantId>>(_manualSpaces));

        var tenants = Substitute.For<ITenantRepository>();
        tenants.ListActiveAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>(), Arg.Any<string?>())
            .Returns(_ => Task.FromResult<(IReadOnlyList<Tenant>, int)>((_tenants.ToList(), _tenants.Count)));

        var window = Substitute.For<IAlarmWindowSlotReader>();
        window.GetHoldableInWindowAsync(Arg.Any<IReadOnlyCollection<TenantId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var spaces = call.ArgAt<IReadOnlyCollection<TenantId>>(0);
                var from = call.ArgAt<DateTimeOffset>(1);
                var to = call.ArgAt<DateTimeOffset>(2);
                _asked = (from, to);
                _askedSpaces = spaces;
                // What the database does: open or paused, overlapping [from, to).
                return Task.FromResult<IReadOnlyList<ScheduleSlot>>([.. _slots.Where(s =>
                    s.TenantId is { } t && spaces.Contains(t)
                    && s.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Draft
                    && s.TimeRange!.Value.StartUtc < to && s.TimeRange!.Value.EndUtc > from)]);
            });

        var alarmed = Substitute.For<IAlarmedSlotReader>();
        alarmed.GetInAlarmAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<ScheduleSlot>>([.. _slots.Where(s => s.Status == ScheduleSlotStatus.Alarm)]));

        var repository = Substitute.For<IScheduleSlotRepository>();
        repository.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => _slots.FirstOrDefault(s => s.Id == call.ArgAt<ScheduleSlotId>(0)));
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);

        var itemRepository = Substitute.For<IActionItemRepository>();
        itemRepository.TryAddAsync(Arg.Any<ActionItem>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var item = call.Arg<ActionItem>();
            if (_items.Any(i => i.Type == item.Type && i.SubjectId == item.SubjectId && i.Status == ActionItemStatus.Open))
                return Task.FromResult(false);

            _items.Add(item);
            return Task.FromResult(true);
        });
        itemRepository.GetOpenSubjectIdsAsync(Arg.Any<ActionItemType>(), Arg.Any<ActionItemSubjectKind>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<Guid>>([.. _items.Where(i => i.Status == ActionItemStatus.Open).Select(i => i.SubjectId)]));
        itemRepository.GetOpenBySubjectAsync(Arg.Any<ActionItemType>(), Arg.Any<ActionItemSubjectKind>(), Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<ActionItem>>([.. _items.Where(i => i.Status == ActionItemStatus.Open && i.SubjectId == call.ArgAt<Guid>(2))]));

        return new AlarmConsumerSweeper(
            flags, Options.Create(new AirAlarmOptions()), states, spaceSources, tenants, ShippedCities(), window, alarmed,
            new EnterSlotAlarmHandler(repository, clock), new EndSlotAlarmHandler(repository, clock),
            new CreateActionItemHandler(itemRepository), new ResolveActionItemsHandler(itemRepository), itemRepository, NullLogger<AlarmConsumerSweeper>.Instance);
    }

    private static FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference ShippedCities()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "catalogues", "cities.json")))
            dir = Path.GetDirectoryName(dir);
        return FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(File.ReadAllText(Path.Combine(dir!, "config", "catalogues", "cities.json")));
    }

    [Fact]
    public async Task ARedRegion_HoldsTheClassesOfItsSpaces_RunningOrStartingWithinTheWindow()
    {
        var kyiv = Space("Prostir", "Київ");
        var soon = Class(kyiv, TimeSpan.FromMinutes(30));
        var running = Class(kyiv, TimeSpan.FromMinutes(-20));
        RedRegions("31");

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(2, 0), result);
        Assert.Equal([ScheduleSlotStatus.Alarm, ScheduleSlotStatus.Alarm], [soon.Status, running.Status]);
        Assert.Equal(Now, soon.AlarmSinceUtc);   // its OWN moment (DEC-273)
    }

    [Fact]
    public async Task TheWindowIsRunningNowOrStartingWithinSixtyMinutes()
    {
        var kyiv = Space("Prostir", "Київ");
        var inside = Class(kyiv, TimeSpan.FromMinutes(59));
        var outside = Class(kyiv, TimeSpan.FromMinutes(61));
        var over = Class(kyiv, TimeSpan.FromMinutes(-90));   // ended 30 minutes ago
        RedRegions("31");

        await Sweeper().SweepAsync(Now, default);

        Assert.Equal((Now, Now.AddMinutes(60)), _asked);
        Assert.Equal(ScheduleSlotStatus.Alarm, inside.Status);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, outside.Status);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, over.Status);
        Assert.Equal(AlarmConsumerSweeper.Window, TimeSpan.FromMinutes(60));
    }

    [Fact]
    public async Task AClassThatEntersTheWindowDuringAnActiveAlarm_GoesIntoItThatMinute()
    {
        var kyiv = Space("Prostir", "Київ");
        var later = Class(kyiv, TimeSpan.FromMinutes(90));
        RedRegions("31");
        var sweeper = Sweeper();

        await sweeper.SweepAsync(Now, default);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, later.Status);

        await sweeper.SweepAsync(Now.AddMinutes(31), default);   // now it starts in 59 minutes
        Assert.Equal(ScheduleSlotStatus.Alarm, later.Status);
        Assert.Equal(Now, later.AlarmSinceUtc);   // the fake clock is fixed; the entering minute is what the handler read
    }

    [Fact]
    public async Task AnotherRegionsAlarm_HoldsNothingOfThisSpace()
    {
        var kyiv = Space("Prostir", "Київ");
        var lviv = Space("Lviv Yoga", "Львів");
        var inKyiv = Class(kyiv, TimeSpan.FromMinutes(10));
        var inLviv = Class(lviv, TimeSpan.FromMinutes(10));
        RedRegions("27");   // Lviv oblast

        await Sweeper().SweepAsync(Now, default);

        Assert.Equal((ScheduleSlotStatus.BookingOpen, ScheduleSlotStatus.Alarm), (inKyiv.Status, inLviv.Status));
    }

    [Fact]
    public async Task KyivOblastIsNotKyivCity()
    {
        var kyiv = Space("Prostir", "Київ");
        var slot = Class(kyiv, TimeSpan.FromMinutes(10));
        RedRegions("14");   // Kyiv OBLAST

        await Sweeper().SweepAsync(Now, default);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task Yellow_NeverHoldsAClass()
    {
        var kyiv = Space("Prostir", "Київ");
        var slot = Class(kyiv, TimeSpan.FromMinutes(10));
        YellowRegions("31");

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(0, 0), result);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task ASpaceWhoseAddressNamesNoRegionOnTheMap_IsNeverHeldByTheMap()
    {
        var other = Space("Mukachevo Yoga", "Мукачево");
        var noLocality = Space("No City", null);
        var a = Class(other, TimeSpan.FromMinutes(10));
        var b = Class(noLocality, TimeSpan.FromMinutes(10));
        RedRegions("31", "27", "11", "14");

        await Sweeper().SweepAsync(Now, default);

        Assert.Equal([ScheduleSlotStatus.BookingOpen, ScheduleSlotStatus.BookingOpen], [a.Status, b.Status]);
    }

    [Fact]
    public async Task ASpaceOnTheHand_IsNotHeldByTheMap_AndItsMapAlarmClassComesOut()
    {
        var kyiv = Space("Prostir", "Київ");
        _manualSpaces.Add(kyiv.Id);
        var fresh = Class(kyiv, TimeSpan.FromMinutes(10));
        var held = Class(kyiv, TimeSpan.FromMinutes(20), inAlarm: true);
        RedRegions("31");

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(0, 1), result);
        Assert.Equal((ScheduleSlotStatus.BookingOpen, ScheduleSlotStatus.BookingOpen), (fresh.Status, held.Status));
    }

    [Fact]
    public async Task AnAlarmAnnouncedByHand_HoldsTheSpacesClasses_WhateverTheMapSays()
    {
        var kyiv = Space("Prostir", "Київ");
        _manualSpaces.Add(kyiv.Id);
        var slot = Class(kyiv, TimeSpan.FromMinutes(10));
        ManualRed(kyiv);

        await Sweeper().SweepAsync(Now, default);

        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }

    [Fact]
    public async Task AManualAlarm_IsNotEndedByTheMapsAllClear()
    {
        var kyiv = Space("Prostir", "Київ");
        var slot = Class(kyiv, TimeSpan.FromMinutes(10), inAlarm: true);
        ManualRed(kyiv);
        RedRegions();   // the map says clear

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(0, 0), result);
        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }

    [Fact]
    public async Task WhenTheMapClears_TheClassesOfThoseSpacesComeOut_AndOnlyThey()
    {
        var kyiv = Space("Prostir", "Київ");
        var lviv = Space("Lviv Yoga", "Львів");
        var inKyiv = Class(kyiv, TimeSpan.FromMinutes(10), inAlarm: true);
        var inLviv = Class(lviv, TimeSpan.FromMinutes(10), inAlarm: true);
        RedRegions("27");   // Kyiv cleared, Lviv still red

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(0, 1), result);
        Assert.Equal((ScheduleSlotStatus.BookingOpen, ScheduleSlotStatus.Alarm), (inKyiv.Status, inLviv.Status));
    }

    [Fact]
    public async Task AClassStillInAnAlarmWhoseSpaceIsStillInIt_StaysThere()
    {
        var kyiv = Space("Prostir", "Київ");
        var slot = Class(kyiv, TimeSpan.FromMinutes(10), inAlarm: true);
        RedRegions("31");

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(0, 0), result);
        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }

    [Fact]
    public async Task AClassTheAggregateRefuses_IsSkipped_AndTheOthersAreStillHeld()
    {
        var kyiv = Space("Prostir", "Київ");
        var draft = Class(kyiv, TimeSpan.FromMinutes(5), open: false);   // a draft: «schedule.slot_not_open_for_alarm»
        var good = Class(kyiv, TimeSpan.FromMinutes(15));
        RedRegions("31");

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(1, 0), result);
        Assert.Equal((ScheduleSlotStatus.Draft, ScheduleSlotStatus.Alarm), (draft.Status, good.Status));
    }

    [Fact]
    public async Task WithTheFlagOff_NothingHappens_AndNothingIsRead()
    {
        var kyiv = Space("Prostir", "Київ");
        var slot = Class(kyiv, TimeSpan.FromMinutes(10));
        var held = Class(kyiv, TimeSpan.FromMinutes(20), inAlarm: true);
        RedRegions("31");
        _flagOn = false;

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(0, 0), result);
        Assert.Equal((ScheduleSlotStatus.BookingOpen, ScheduleSlotStatus.Alarm), (slot.Status, held.Status));
        Assert.Null(_asked);
    }

    [Fact]
    public async Task NoAlarmAnywhere_AndNoClassInOne_IsAQuietSweep()
    {
        var kyiv = Space("Prostir", "Київ");
        var slot = Class(kyiv, TimeSpan.FromMinutes(10));

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(0, 0), result);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.Empty(_askedSpaces ?? []);
    }

    private void RedSince(string uid, DateTimeOffset at) => _state = _state with { RedSince = new Dictionary<string, DateTimeOffset> { [uid] = at } };

    private void HostEnded(Tenant space, DateTimeOffset at) => _state = _state with { HostEnded = new Dictionary<Guid, DateTimeOffset> { [space.Id.Value] = at } };

    [Fact]
    public async Task AnAlarmOlderThanThreeHours_RaisesTheItem_OnceForTheSpace_AndNotBefore()
    {
        var kyiv = Space("Prostir", "Київ");
        RedRegions("31");
        RedSince("31", Now.AddHours(-2).AddMinutes(-59));

        Assert.Equal(0, (await Sweeper().SweepAsync(Now, default)).ItemsOpened);

        RedSince("31", Now.AddHours(-3));
        var sweeper = Sweeper();
        Assert.Equal(1, (await sweeper.SweepAsync(Now, default)).ItemsOpened);
        Assert.Equal(0, (await sweeper.SweepAsync(Now.AddMinutes(1), default)).ItemsOpened);

        var item = Assert.Single(_items);
        Assert.Equal((ActionItemType.AlarmUnended, ActionItemSubjectKind.Space, kyiv.Id.Value, kyiv.Id), (item.Type, item.SubjectKind, item.SubjectId, item.TenantId));
    }

    [Fact]
    public async Task TheItem_ClosesWhenTheSpaceLeavesTheAlarm()
    {
        Space("Prostir", "Київ");
        RedRegions("31");
        RedSince("31", Now.AddHours(-4));
        var sweeper = Sweeper();
        await sweeper.SweepAsync(Now, default);

        RedRegions();

        Assert.Equal(1, (await sweeper.SweepAsync(Now.AddMinutes(1), default)).ItemsClosed);
        Assert.All(_items, i => Assert.NotEqual(ActionItemStatus.Open, i.Status));
    }

    [Fact]
    public async Task WhenTheHostEndedTheAlarm_AStaleRedNoLongerHoldsTheClasses_AndNoItemIsRaised()
    {
        var kyiv = Space("Prostir", "Київ");
        var held = Class(kyiv, TimeSpan.FromMinutes(10), inAlarm: true);
        RedRegions("31");
        RedSince("31", Now.AddHours(-5));
        HostEnded(kyiv, Now.AddMinutes(-1));

        var result = await Sweeper().SweepAsync(Now, default);

        Assert.Equal(new AlarmConsumerResult(0, 1), result);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, held.Status);
        Assert.Empty(_items);
    }

    [Fact]
    public async Task ARegionThatTurnsRedAfterTheHostEnded_IsANewAlarm()
    {
        var kyiv = Space("Prostir", "Київ");
        var soon = Class(kyiv, TimeSpan.FromMinutes(10));
        RedRegions("31");
        RedSince("31", Now.AddMinutes(-2));
        HostEnded(kyiv, Now.AddHours(-1));

        await Sweeper().SweepAsync(Now, default);

        Assert.Equal(ScheduleSlotStatus.Alarm, soon.Status);
    }
}
