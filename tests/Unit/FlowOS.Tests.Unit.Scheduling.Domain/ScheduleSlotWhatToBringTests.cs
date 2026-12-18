using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #7476 / DEC-274 item 5 — an optional text of at most 200 characters ; a class being created raises nothing, an edit raises SlotWhatToBringChanged (#13151).
public sealed class ScheduleSlotWhatToBringTests
{
    private static ScheduleSlot AnOpenSlot()
    {
        var start = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New());
        slot.OpenBooking();
        slot.ClearDomainEvents();
        return slot;
    }

    [Fact]
    public void ANewSlot_HasNothingToBring()
    {
        Assert.Null(AnOpenSlot().WhatToBring);
    }

    [Fact]
    public void TheText_IsTrimmed_AndCanBeReplaced()
    {
        var slot = AnOpenSlot();

        slot.SetWhatToBring("  a mat  ");
        Assert.Equal("a mat", slot.WhatToBring);

        slot.SetWhatToBring("a mat and a towel");
        Assert.Equal("a mat and a towel", slot.WhatToBring);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void ABlankText_ClearsIt(string? blank)
    {
        var slot = AnOpenSlot();
        slot.SetWhatToBring("a mat");

        slot.SetWhatToBring(blank);

        Assert.Null(slot.WhatToBring);
    }

    [Fact]
    public void TwoHundredCharacters_AreAccepted_AndTwoHundredAndOneAreRefused()
    {
        var slot = AnOpenSlot();

        slot.SetWhatToBring(new string('a', 200));
        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetWhatToBring(new string('a', 201)));

        Assert.Equal("schedule.what_to_bring_too_long", ex.Message);
        Assert.Equal(200, slot.WhatToBring!.Length);
    }

    [Fact]
    public void ChangingTheText_OfAnOpenSlot_RaisesNoEvent_SoNobodyBookedIsNotified()
    {
        var slot = AnOpenSlot();

        slot.SetWhatToBring("a mat");
        slot.SetWhatToBring("a towel");
        slot.SetWhatToBring(null);

        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void EditingTheText_RaisesItsOwnEvent_OnceForEachRealChange_AndNeverScheduleUpdated()
    {
        var slot = AnOpenSlot();
        var now = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

        slot.ChangeWhatToBring("a mat", now);
        slot.ChangeWhatToBring("  a mat ", now);
        slot.ChangeWhatToBring(null, now);

        Assert.Equal(2, slot.DomainEvents.Count);
        Assert.All(slot.DomainEvents, e => Assert.Equal(now, Assert.IsType<SlotWhatToBringChanged>(e).OccurredAtUtc));
    }
}
