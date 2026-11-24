// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using FlowOS.Web.Offline;
using Xunit;

namespace FlowOS.Tests.Component;

// ADR-0031 / #11319 — what a booking becomes on the device: the narrow entry, never more. The script keeps its own whitelist of the same members;
// this pins the C# side (what is mapped, what is refused, what is never read).
public sealed class OfflineSnapshotEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AConfirmedClassAhead_BecomesAnEntryWithTheFactsTheScreenShows()
    {
        var entry = OfflineSnapshotEntry.From(Booking(Now.AddHours(5), "Confirmed", "InPerson", "вул. Хрещатик 22, Київ", "Катерина Л."), Now);

        Assert.NotNull(entry);
        Assert.Equal("Mat Pilates", entry.Title);
        Assert.Equal("вул. Хрещатик 22, Київ", entry.Place);
        Assert.Equal(OfflineSnapshotEntry.FormatInPerson, entry.Format);
        Assert.Equal("Катерина Л.", entry.Organizer);
        Assert.Equal(Now.AddHours(5).UtcDateTime.ToString("O"), entry.StartUtc);
    }

    [Fact]
    public void AnOnlineClass_KeepsNoPlace_AndNothingThatCouldBeAJoinLink()
    {
        var entry = OfflineSnapshotEntry.From(Booking(Now.AddHours(5), "Confirmed", "Online", "вул. Хрещатик 22", "Катерина Л."), Now);

        Assert.NotNull(entry);
        Assert.Equal(OfflineSnapshotEntry.FormatOnline, entry.Format);
        Assert.Equal(string.Empty, entry.Place);
        Assert.DoesNotContain(typeof(OfflineSnapshotEntry).GetProperties(), p => p.Name.Contains("Url", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Link", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void WithNoInstructor_TheStudioNamesTheClass()
    {
        var entry = OfflineSnapshotEntry.From(Booking(Now.AddHours(5), "Confirmed", "InPerson", null, string.Empty), Now);

        Assert.NotNull(entry);
        Assert.Equal("Простір Дихання", entry.Organizer);
    }

    [Theory]
    [InlineData("Cancelled", 5)]
    [InlineData("Pending", 5)]
    [InlineData("Confirmed", -1)]
    public void ACancelledOrUnconfirmedOrPastBooking_IsNotKept(string status, int hoursAhead) =>
        Assert.Null(OfflineSnapshotEntry.From(Booking(Now.AddHours(hoursAhead), status, "InPerson", null, "X"), Now));

    [Fact]
    public void AClassTheStudioCancelled_IsNotKept() =>
        Assert.Null(OfflineSnapshotEntry.From(Booking(Now.AddHours(5), "Confirmed", "InPerson", null, "X") with { SlotCancelled = true }, Now));

    [Fact]
    public void TheEntryNamesNoMoneyNoContactAndNoOtherPerson()
    {
        var members = typeof(OfflineSnapshotEntry).GetProperties().Select(p => p.Name).ToHashSet();

        Assert.Equal(new HashSet<string> { "Title", "StartUtc", "EndUtc", "Place", "Format", "Status", "Organizer", "TenantId" }, members);
    }

    private static EnrichedBookingDto Booking(DateTimeOffset start, string status, string format, string? address, string instructor) => new(
        BookingId: Guid.NewGuid(), TenantId: Guid.NewGuid(), TenantName: "Простір Дихання", SlotId: Guid.NewGuid(),
        SlotTitle: "Mat Pilates", StartUtc: start, EndUtc: start.AddHours(1), Status: status,
        ConfirmedAtUtc: start.AddDays(-3), CancelledAtUtc: null, CancellationReasonCode: null,
        InstructorDisplayName: instructor, Format: format, StudioAddress: address);
}
