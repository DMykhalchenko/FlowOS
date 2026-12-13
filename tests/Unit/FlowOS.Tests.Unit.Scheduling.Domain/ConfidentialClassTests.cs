// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-354 / D52-X10 (#7673) — the leader's confidentiality switch (R2: only where the leader owns the data; R5: no switching off once anyone has booked) and the one function every surface reads.
public sealed class ConfidentialClassTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot ASlot() =>
        ScheduleSlot.Create(TenantId.New(), "Group", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New());

    // «Для кого» on a class (#7671): the catalogue's keys only, in its order, and no sensitive one until it is allowed.
    [Fact]
    public void Audiences_AreKeptOnce_InTheCataloguesOrder()
    {
        var slot = ASlot();

        slot.SetAudiences(["audience.seniors", " audience.beginners ", "audience.seniors"]);

        Assert.Equal(["audience.beginners", "audience.seniors"], slot.Audiences);
        slot.SetAudiences([]);
        Assert.Empty(slot.Audiences);
    }

    [Theory]
    [InlineData("audience.veterans", "schedule.audience_not_yet_available")]
    [InlineData("audience.everyone", "schedule.audience_unknown")]
    public void Audiences_TheSensitiveAndTheUnknown_AreRefused(string audience, string key)
    {
        var slot = ASlot();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetAudiences([audience]));

        Assert.Equal(key, ex.Message);
        Assert.Empty(slot.Audiences);
    }

    [Fact]
    public void ANewSlot_IsNotConfidential() => Assert.False(ASlot().Confidential);

    [Fact]
    public void TurningOn_WhereTheLeaderOwnsTheData_Sets()
    {
        var slot = ASlot();

        slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);

        Assert.True(slot.Confidential);
    }

    [Fact]
    public void TurningOn_WhereTheLeaderDoesNotOwnTheData_IsRefused()
    {
        var slot = ASlot();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetConfidential(true, leaderOwnsTheData: false, hasBookings: false));

        Assert.Equal("schedule.confidential_requires_leader_owned", ex.Message);
        Assert.False(slot.Confidential);
    }

    [Fact]
    public void TurningOn_AfterBookings_IsAllowed_ItHidesRetroactively()
    {
        var slot = ASlot();

        slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: true);

        Assert.True(slot.Confidential);
    }

    [Fact]
    public void TurningOff_BeforeAnyBooking_Clears()
    {
        var slot = ASlot();
        slot.SetConfidential(true, true, false);

        slot.SetConfidential(false, leaderOwnsTheData: true, hasBookings: false);

        Assert.False(slot.Confidential);
    }

    [Fact]
    public void TurningOff_AfterTheFirstBooking_IsRefused()
    {
        var slot = ASlot();
        slot.SetConfidential(true, true, false);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetConfidential(false, true, hasBookings: true));

        Assert.Equal("schedule.confidential_locked", ex.Message);
        Assert.True(slot.Confidential);
    }

    // The edit form resubmits every field: an unchanged value stays silent on a booked class and on a class the leader no longer owns the data of.
    [Fact]
    public void ARepeatOfTheCurrentValue_IsSilent()
    {
        var slot = ASlot();
        slot.SetConfidential(true, true, false);

        slot.SetConfidential(true, leaderOwnsTheData: false, hasBookings: true);
        Assert.True(slot.Confidential);

        var plain = ASlot();
        plain.SetConfidential(false, leaderOwnsTheData: false, hasBookings: true);
        Assert.False(plain.Confidential);
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(true, true, true, true)]
    public void IsConfidential_IsTheOrOfTheThreeInputs(bool discipline, bool audience, bool leaderSwitch, bool expected)
        => Assert.Equal(expected, ClassConfidentiality.IsConfidential(discipline, audience, leaderSwitch));

    // D52-X10 Q3 — what a public surface may say: for a confidential class the seats are the whole capacity while any is left and none when full, so «capacity − seats» is 0 or everyone, never a count.
    [Theory]
    [InlineData(true, 10, 7, 10)]
    [InlineData(true, 10, 1, 10)]
    [InlineData(true, 10, 0, 0)]
    [InlineData(false, 10, 7, 7)]
    [InlineData(false, 10, 0, 0)]
    public void SeatsToShow_CollapsesAConfidentialClassToOneBit(bool confidential, int capacity, int left, int expected)
        => Assert.Equal(expected, ClassConfidentiality.SeatsToShow(confidential, capacity, left));

    // D52-X10b (#7673, layer 8) — the one answer every reader asks is the default OR the leader's switch, and the leader cannot take the default off.
    [Fact]
    public void IsConfidential_IsTheDefaultOrTheLeadersSwitch()
    {
        var neither = ASlot();
        var bySwitch = ASlot();
        bySwitch.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        var byDefault = ASlot();
        byDefault.SetConfidentialByDefault(true);

        Assert.False(neither.IsConfidential);
        Assert.True(bySwitch.IsConfidential);
        Assert.True(byDefault.IsConfidential);
        Assert.False(byDefault.Confidential);
    }

    [Fact]
    public void TheDefault_IsNotTheLeadersSwitch_SoSwitchingOffLeavesItStanding()
    {
        var slot = ASlot();
        slot.SetConfidentialByDefault(true);
        slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);

        slot.SetConfidential(false, leaderOwnsTheData: true, hasBookings: false);

        Assert.False(slot.Confidential);
        Assert.True(slot.IsConfidential);
    }

    [Fact]
    public void SetConfidentialByDefault_IsIdempotent()
    {
        var slot = ASlot();

        slot.SetConfidentialByDefault(true);
        var sequence = slot.Sequence;
        slot.SetConfidentialByDefault(true);

        Assert.Equal(sequence, slot.Sequence);
    }
}
