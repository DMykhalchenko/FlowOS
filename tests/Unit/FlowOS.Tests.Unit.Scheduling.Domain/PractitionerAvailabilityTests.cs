// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// TRC-TBD-SCHEDULING-AVAILABILITY (#4479).
public sealed class PractitionerAvailabilityTests
{
    private static readonly DateTimeOffset WindowStart = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WindowEnd = WindowStart.AddDays(7);

    [Fact]
    public void Create_HasNoRanges()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());

        var availability = PractitionerAvailability.Create(actorId);

        Assert.Equal(actorId, availability.ActorId);
        Assert.Empty(availability.Ranges);
        Assert.NotEqual(Guid.Empty, availability.Id.Value);
    }

    [Fact]
    public void ReplaceRangesInWindow_RecordsEachRangeAndRaisesOneEventPerRange()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);

        var ranges = new[]
        {
            new TimeRange(WindowStart, WindowStart.AddHours(1)),
            new TimeRange(WindowStart.AddDays(1), WindowStart.AddDays(1).AddHours(2)),
        };

        availability.ReplaceRangesInWindow(WindowStart, WindowEnd, ranges, WindowStart);

        Assert.Equal(2, availability.Ranges.Count);
        Assert.Equal(ranges, availability.Ranges);

        var events = availability.DomainEvents.Cast<AvailabilityBlockRecorded>().ToList();
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal(actorId, e.PractitionerId));
    }

    [Fact]
    public void ReplaceRangesInWindow_IsIdempotentUnderARepeatedPullSyncOfTheSameWindow()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);
        var range = new TimeRange(WindowStart, WindowStart.AddHours(1));

        availability.ReplaceRangesInWindow(WindowStart, WindowEnd, [range], WindowStart);
        availability.ReplaceRangesInWindow(WindowStart, WindowEnd, [range], WindowStart);

        Assert.Single(availability.Ranges);
    }

    [Fact]
    public void ReplaceRangesInWindow_DropsStaleRangesInsideTheWindowNotReturnedByTheFreshSet()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);
        var stale = new TimeRange(WindowStart, WindowStart.AddHours(1));
        availability.ReplaceRangesInWindow(WindowStart, WindowEnd, [stale], WindowStart);

        var fresh = new TimeRange(WindowStart.AddDays(2), WindowStart.AddDays(2).AddHours(1));
        availability.ReplaceRangesInWindow(WindowStart, WindowEnd, [fresh], WindowStart);

        Assert.Single(availability.Ranges);
        Assert.Equal(fresh, availability.Ranges.Single());
    }

    [Fact]
    public void ReplaceRangesInWindow_RetainsRangesOutsideTheWindow()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);
        var outsideWindow = new TimeRange(WindowEnd.AddDays(1), WindowEnd.AddDays(1).AddHours(1));
        availability.ReplaceRangesInWindow(WindowEnd, WindowEnd.AddDays(30), [outsideWindow], WindowStart);

        var fresh = new TimeRange(WindowStart, WindowStart.AddHours(1));
        availability.ReplaceRangesInWindow(WindowStart, WindowEnd, [fresh], WindowStart);

        Assert.Equal(2, availability.Ranges.Count);
        Assert.Contains(outsideWindow, availability.Ranges);
        Assert.Contains(fresh, availability.Ranges);
    }

    [Fact]
    public void ReplaceRangesInWindow_WhenFreshRangesOverlapEachOther_Throws()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);

        var overlapping = new[]
        {
            new TimeRange(WindowStart, WindowStart.AddHours(2)),
            new TimeRange(WindowStart.AddHours(1), WindowStart.AddHours(3)),
        };

        var ex = Assert.Throws<InvalidOperationException>(
            () => availability.ReplaceRangesInWindow(WindowStart, WindowEnd, overlapping, WindowStart));

        Assert.Equal("scheduling.availability_range_overlap", ex.Message);
    }

    [Fact]
    public void ReplaceRangesInWindow_WhenAFreshRangeOverlapsARetainedOne_Throws()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);

        // Recorded against a wide first window, straddling where the second, narrower window will end —
        // so it is NOT fully contained by that second window and is retained rather than superseded
        // (mirrors IPractitionerCalendarBusyBlockRepository.ReplaceWindowAsync's fully-contained delete
        // condition).
        var straddling = new TimeRange(WindowStart.AddHours(8), WindowStart.AddHours(12));
        availability.ReplaceRangesInWindow(WindowStart, WindowStart.AddHours(20), [straddling], WindowStart);

        var narrowerWindowEnd = WindowStart.AddHours(10);
        var fresh = new TimeRange(WindowStart.AddHours(9), WindowStart.AddHours(9).AddMinutes(30));

        var ex = Assert.Throws<InvalidOperationException>(
            () => availability.ReplaceRangesInWindow(WindowStart, narrowerWindowEnd, [fresh], WindowStart));

        Assert.Equal("scheduling.availability_range_overlap", ex.Message);
    }

    [Fact]
    public void ReplaceRangesInWindow_WhenARangeIsInvalid_Throws()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);
        var invalid = new TimeRange(WindowStart.AddHours(1), WindowStart);

        var ex = Assert.Throws<InvalidOperationException>(
            () => availability.ReplaceRangesInWindow(WindowStart, WindowEnd, [invalid], WindowStart));

        Assert.Equal("scheduling.availability_invalid_range", ex.Message);
    }

    [Fact]
    public void ReplaceRangesInWindow_WhenARangeFallsOutsideTheWindow_Throws()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);
        var outside = new TimeRange(WindowEnd.AddHours(1), WindowEnd.AddHours(2));

        var ex = Assert.Throws<InvalidOperationException>(
            () => availability.ReplaceRangesInWindow(WindowStart, WindowEnd, [outside], WindowStart));

        Assert.Equal("scheduling.availability_range_outside_window", ex.Message);
    }

    [Fact]
    public void ReplaceRangesInWindow_WhenWindowEndIsNotAfterStart_Throws()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var availability = PractitionerAvailability.Create(actorId);

        var ex = Assert.Throws<InvalidOperationException>(
            () => availability.ReplaceRangesInWindow(WindowEnd, WindowStart, [], WindowStart));

        Assert.Equal("scheduling.availability_invalid_window", ex.Message);
    }

    // Epic #4431 acceptance criterion 4 — an Unavailable range must never leak which studio session or
    // personal-calendar event caused it. Enforced structurally (no such field exists to leak), mirroring
    // PractitionerCalendarBusyBlockTests.CarriesNoCalendarContentFields.
    [Fact]
    public void RangesCarryNoAttributionField()
    {
        var forbiddenNameFragments = new[]
        {
            "title", "description", "attendee", "location", "subject", "summary", "notes", "studio", "session", "reason", "source",
        };

        var members = typeof(TimeRange)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(p => p.Name)
            .Concat(typeof(TimeRange)
                .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Select(f => f.Name));

        var violations = members
            .Where(name => forbiddenNameFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.True(violations.Count == 0,
            "TimeRange, as used for a practitioner's Unavailable ranges, must carry no attribution field: "
            + string.Join(", ", violations));
    }

    // Same structural proof for the event that leaves the aggregate.
    [Fact]
    public void AvailabilityBlockRecorded_CarriesNoAttributionFieldOrTenantId()
    {
        var forbiddenNameFragments = new[]
        {
            "title", "description", "attendee", "location", "subject", "summary", "notes", "studio", "session", "reason", "source", "tenant",
        };

        var members = typeof(AvailabilityBlockRecorded)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(p => p.Name);

        var violations = members
            .Where(name => forbiddenNameFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.True(violations.Count == 0,
            "AvailabilityBlockRecorded must carry no attribution field and no TenantId (platform-scoped): "
            + string.Join(", ", violations));
    }
}
