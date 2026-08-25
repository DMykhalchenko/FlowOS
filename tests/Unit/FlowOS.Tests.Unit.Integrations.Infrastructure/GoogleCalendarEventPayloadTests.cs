// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — the payload record's own invariants. The
// data-minimization boundary itself (no booking/student/payment field reachable) is a compile-time
// property of the record's shape, not something a runtime test can exercise — verified instead at the
// wire level by GoogleCalendarAdapterTests.InsertEventAsync_OnlyCarriesTheFiveAllowedFields.
public sealed class GoogleCalendarEventPayloadTests
{
    [Fact]
    public void Create_WithBlankTitle_Throws()
    {
        Assert.Throws<ArgumentException>(() => new GoogleCalendarEventPayload(
            title: "   ",
            start: DateTimeOffset.UtcNow,
            end: DateTimeOffset.UtcNow.AddHours(1),
            location: null,
            publicDescription: null));
    }

    [Fact]
    public void Create_WithEndAtOrBeforeStart_Throws()
    {
        var start = DateTimeOffset.UtcNow;
        Assert.Throws<InvalidOperationException>(() => new GoogleCalendarEventPayload(
            title: "Class",
            start: start,
            end: start,
            location: null,
            publicDescription: null));
    }

    [Fact]
    public void Create_WithValidInputs_Succeeds()
    {
        var start = DateTimeOffset.UtcNow;
        var payload = new GoogleCalendarEventPayload(
            title: "Class",
            start: start,
            end: start.AddHours(1),
            location: "Studio A",
            publicDescription: "Description");

        Assert.Equal("Class", payload.Title);
        Assert.Equal("Studio A", payload.Location);
    }
}
