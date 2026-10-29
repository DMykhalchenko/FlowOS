// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #8147 — the student's own «у черзі · N» rows: every queue the person is in, as a class row carrying their real place, inside the feed's window, earliest first.
public sealed class StudentQueuedFeedSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 9, 0, 0, TimeSpan.Zero);

    private static StudentQueuedEntryDto Entry(string title, TimeSpan startsIn, int place, string teacher = "Марія Бондар") => new(
        EntryId: Guid.NewGuid(), TenantId: Guid.NewGuid(), TenantName: "Студія", SlotId: Guid.NewGuid(), SlotTitle: title,
        StartUtc: Now + startsIn, EndUtc: Now + startsIn + TimeSpan.FromHours(1), Place: place, InstructorDisplayName: teacher);

    [Fact]
    public async Task EachEntry_BecomesAClassRowWithThePersonsPlace_AndNoBooking_EarliestFirst()
    {
        var later = Entry("Інь-йога", TimeSpan.FromDays(2), place: 2);
        var sooner = Entry("Хатха", TimeSpan.FromDays(1), place: 1, teacher: "Олена К.");
        var source = new StudentQueuedFeedSource(new FakeWaitlist([later, sooner]));

        var items = await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now, Now.AddDays(7));

        Assert.Equal(["Хатха", "Інь-йога"], items.Select(i => i.Title));
        var first = items[0];
        Assert.Equal(1, first.ViewerQueuePlace);
        Assert.Equal(sooner.SlotId, first.Id);
        Assert.Equal("Студія", first.StudioName);
        Assert.Equal("Олена К.", first.InstructorName);
        Assert.Null(first.BookingId);
        Assert.Equal(2, items[1].ViewerQueuePlace);
    }

    [Fact]
    public async Task AnEntryOutsideTheWindow_IsNotListed()
    {
        var source = new StudentQueuedFeedSource(new FakeWaitlist([Entry("Далеко", TimeSpan.FromDays(30), place: 1), Entry("Минуле", TimeSpan.FromDays(-1), place: 1)]));

        Assert.Empty(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now, Now.AddDays(7)));
    }

    [Fact]
    public async Task NobodyWaiting_IsNoRows()
    {
        var source = new StudentQueuedFeedSource(new FakeWaitlist([]));

        Assert.Empty(await source.GetAsync(new PlatformActorId(Guid.NewGuid()), Now, Now.AddDays(7)));
    }

    private sealed class FakeWaitlist(IReadOnlyList<StudentQueuedEntryDto> entries) : IStudentWaitlistClient
    {
        public Task<IReadOnlyList<StudentQueuedEntryDto>> GetQueuedAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(entries);

        public Task<bool> LeaveAsync(PlatformActorId actorId, Guid entryId, CancellationToken cancellationToken) => Task.FromResult(entries.Any(e => e.EntryId == entryId));
    }
}
