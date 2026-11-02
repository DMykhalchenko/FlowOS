// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// DEC-394 (#9279) — the invitation through the real handlers, repository and migration: it is stored with its two facts, holds a seat, is answered by the student
// alone and lapses at its deadline. The aggregate's own rules have unit coverage (BookingInvitationTests); this is what only a database can say — the columns,
// the held count and the sweep query.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class TeacherInvitesAStudentToAClassScenario
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset T0 = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = T0.AddDays(5);
    private static readonly DateTimeOffset Deadline = T0.AddDays(4);

    private readonly ScenarioWorld _world;

    public TeacherInvitesAStudentToAClassScenario(ScenarioWorld world) => _world = world;

    private BookingRepository Repo(BookingDbContext db) => new(db);

    private static InviteStudentToClassCommand Invite(PlatformActorId teacher, PlatformActorId student, SlotId slot, int capacity) =>
        new(teacher, student, TenantOfPlace: null, slot, capacity, SlotOwnerIsTeacher: true, StudentIsSlotInstructor: false, SlotStatusIsBookingOpen: true, Start, Deadline);

    [Fact]
    public async Task AnInvitationIsStoredWithItsFacts_HoldsASeat_AndIsAcceptedByTheStudentAlone()
    {
        var clock = new Clock(T0);
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var slot = SlotId.New();

        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var repo = Repo(db);
        var dto = await new InviteStudentToClassHandler(repo, clock).HandleAsync(Invite(teacher, student, slot, capacity: 1), CancellationToken.None);

        await using (var read = new BookingDbContext(_world.OptionsFor<BookingDbContext>()))
        {
            var stored = await read.Bookings.SingleAsync(b => b.Id == new BookingId(dto.BookingId));
            Assert.Equal(BookingStatus.Requested, stored.Status);
            Assert.Equal(teacher.Value, stored.InvitedByActorId);
            Assert.Equal(Deadline, stored.InviteExpiresAtUtc);
            var held = await Repo(read).CountHeldInvitationsForSlotsAsync([slot], clock.Now, CancellationToken.None);
            Assert.Equal(1, held[slot]);
            var listed = await Repo(read).GetOpenInvitationsForStudentAsync(student, clock.Now, CancellationToken.None);
            Assert.Equal(dto.BookingId, Assert.Single(listed).Id.Value);
        }

        var other = await Assert.ThrowsAsync<InvalidOperationException>(() => new AcceptBookingInvitationHandler(repo, clock)
            .HandleAsync(new AcceptBookingInvitationCommand(PlatformActorId.New(), new BookingId(dto.BookingId), 1), CancellationToken.None));
        Assert.Equal("booking.invitation_not_found", other.Message);

        clock.Now = T0.AddHours(3);
        await new AcceptBookingInvitationHandler(repo, clock).HandleAsync(new AcceptBookingInvitationCommand(student, new BookingId(dto.BookingId), 1), CancellationToken.None);

        await using var after = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var accepted = await after.Bookings.SingleAsync(b => b.Id == new BookingId(dto.BookingId));
        Assert.Equal(BookingStatus.Confirmed, accepted.Status);
        Assert.Equal(BookingSource.TeacherInvitation, accepted.Source);
    }

    [Fact]
    public async Task AnUnansweredInvitationLapsesAtItsDeadline_AndTheSeatIsFreeAgain()
    {
        var clock = new Clock(T0);
        var teacher = PlatformActorId.New();
        var slot = SlotId.New();

        await using var db = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var repo = Repo(db);
        var dto = await new InviteStudentToClassHandler(repo, clock).HandleAsync(Invite(teacher, PlatformActorId.New(), slot, capacity: 1), CancellationToken.None);

        Assert.DoesNotContain(await repo.GetDueInvitationsAsync(clock.Now, 100, CancellationToken.None), b => b.Id.Value == dto.BookingId);

        clock.Now = Deadline.AddMinutes(1);
        Assert.Contains(await repo.GetDueInvitationsAsync(clock.Now, 100, CancellationToken.None), b => b.Id.Value == dto.BookingId);
        await new ExpireBookingInvitationsHandler(repo, clock).HandleAsync(new ExpireBookingInvitationsCommand(), CancellationToken.None);

        await using var read = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        Assert.Equal(BookingStatus.Cancelled, (await read.Bookings.SingleAsync(b => b.Id == new BookingId(dto.BookingId))).Status);
        Assert.False((await Repo(read).CountHeldInvitationsForSlotsAsync([slot], clock.Now, CancellationToken.None)).ContainsKey(slot));
    }
}
