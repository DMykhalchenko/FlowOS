// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7376 (D17-O2) — «Відкрити»: the host and the instructor of an ONLINE class hold the JoinOnline item from 15 minutes before the start to the
// end. Through the real sweeper and the real repository; only the slot and instructor reads are doubles.
public sealed class JoinOnlineHostItemSweeperTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    private const string Room = "https://zoom.us/j/123456789";

    private readonly NotificationsDbContext _db = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose() => _db.Dispose();

    private JoinOnlineHostItemSweeper Sweeper(IReadOnlyList<ScheduleSlot> candidates, IReadOnlyList<StudioInstructor>? instructors = null, bool studioLessOn = false)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(candidates);
        var instructorRepository = Substitute.For<IStudioInstructorRepository>();
        instructorRepository.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
            .Returns(ci => (IReadOnlyList<StudioInstructor>)(instructors ?? [])
                .Where(i => ci.Arg<IReadOnlyList<StudioInstructorId>>().Contains(i.Id)).ToList());
        IReleaseFlagGate flags = studioLessOn ? new OnlyReleaseFlagGate(ReleaseFlags.AttendanceStudioLessOccurrence) : new OffReleaseFlagGate();
        return new JoinOnlineHostItemSweeper(slots, instructorRepository, new CreateActionItemHandler(new ActionItemRepository(_db)), flags,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JoinOnlineHostItemSweeper>.Instance);
    }

    private Task<List<ActionItem>> AllAsync() => _db.ActionItems.AsNoTracking().ToListAsync();

    private static ScheduleSlot StudioSlot(DateTimeOffset start, ClassFormat format = ClassFormat.Online, TenantId? tenant = null)
        => ScheduleSlot.CreateHistoricalFixture(
            tenant ?? TenantId.New(), "Yoga", new TimeRange(start, start.AddHours(1)), 12, "Hatha", null,
            format: format, meetingLink: format == ClassFormat.Online ? Room : null);

    private static ScheduleSlot StudioLessSlot(DateTimeOffset start, PlatformActorId teacher)
        => ScheduleSlot.CreateHistoricalFixture(
            null, "Online class", new TimeRange(start, start.AddHours(1)), 10, "Vinyasa", null,
            ownedBy: SlotOwner.Practitioner(teacher), format: ClassFormat.Online, meetingLink: Room);

    [Fact]
    public async Task AStudioClassWithNoInstructor_OpensTheSpacesItem_FromFifteenMinutesBeforeTheStart()
    {
        var slot = StudioSlot(Now.AddMinutes(10));

        Assert.Equal(1, await Sweeper([slot]).SweepAsync(Now, CancellationToken.None));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemRecipient.ForSpace(slot.TenantId!.Value).Value, item.RecipientRef);
        Assert.Equal(ActionItemType.JoinOnline, item.Type);
        Assert.Equal(slot.ScheduledRange.StartUtc.AddMinutes(-15), item.VisibleFromUtc);
        Assert.Equal(slot.ScheduledRange.EndUtc, item.DeadlineUtc);
    }

    [Fact]
    public async Task ALinkedInstructor_GetsTheirOwnItem_NotTheSpaces()
    {
        var teacher = PlatformActorId.New();
        var slot = StudioSlot(Now.AddMinutes(5));
        var instructor = StudioInstructor.Create(slot.TenantId!.Value, "Олена Марчук");
        instructor.LinkActor(teacher);
        slot.AssignInstructor(instructor.Id);

        await Sweeper([slot], [instructor]).SweepAsync(Now, CancellationToken.None);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(RecipientRef.ForActor(teacher.Value).ToString(), item.RecipientRef);
    }

    [Fact]
    public async Task AnInstructorWithNoLinkedAccount_LeavesTheItemToTheSpace()
    {
        var slot = StudioSlot(Now.AddMinutes(5));
        var instructor = StudioInstructor.Create(slot.TenantId!.Value, "Олена Марчук");
        slot.AssignInstructor(instructor.Id);

        await Sweeper([slot], [instructor]).SweepAsync(Now, CancellationToken.None);

        Assert.Equal(ActionItemRecipient.ForSpace(slot.TenantId!.Value).Value, Assert.Single(await AllAsync()).RecipientRef);
    }

    [Fact]
    public async Task ARunningClass_StillGetsItsItem_AfterALateOrRestartedSweeper()
    {
        var slot = StudioSlot(Now.AddMinutes(-20));

        Assert.Equal(1, await Sweeper([slot]).SweepAsync(Now, CancellationToken.None));
    }

    [Fact]
    public async Task AnEndedClass_OrAnInPersonClass_OpenNothing()
    {
        var ended = StudioSlot(Now.AddHours(-3));
        var inPerson = StudioSlot(Now.AddMinutes(5), ClassFormat.InPerson);

        Assert.Equal(0, await Sweeper([ended, inPerson]).SweepAsync(Now, CancellationToken.None));
        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ASecondSweep_CreatesNothing()
    {
        var sweeper = Sweeper([StudioSlot(Now.AddMinutes(5))]);

        await sweeper.SweepAsync(Now, CancellationToken.None);
        Assert.Equal(0, await sweeper.SweepAsync(Now.AddMinutes(1), CancellationToken.None));

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task AStudioLessClass_OpensTheOwnersItemWithNoTenant_OnlyWhileTheFlagIsOn()
    {
        var teacher = PlatformActorId.New();
        var slot = StudioLessSlot(Now.AddMinutes(5), teacher);

        Assert.Equal(0, await Sweeper([slot], studioLessOn: false).SweepAsync(Now, CancellationToken.None));
        Assert.Equal(1, await Sweeper([slot], studioLessOn: true).SweepAsync(Now, CancellationToken.None));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(RecipientRef.ForActor(teacher.Value).ToString(), item.RecipientRef);
        Assert.Null(item.TenantId);
    }

    // Hoteling (DEC-094): the practitioner's class held in a studio's hall carries the studio's TenantId as its VENUE. The item is the owner's, never the space's.
    [Fact]
    public async Task APractitionersClassInAStudiosHall_OpensTheOwnersItem_NotTheVenuesSpace()
    {
        var teacher = PlatformActorId.New();
        var venue = TenantId.New();
        var slot = ScheduleSlot.CreateHistoricalFixture(
            venue, "Online class", new TimeRange(Now.AddMinutes(5), Now.AddMinutes(65)), 10, "Vinyasa", null,
            ownedBy: SlotOwner.Practitioner(teacher), format: ClassFormat.Online, meetingLink: Room);

        await Sweeper([slot]).SweepAsync(Now, CancellationToken.None);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(RecipientRef.ForActor(teacher.Value).ToString(), item.RecipientRef);
    }

    [Fact]
    public async Task AFailingSlot_DoesNotStopTheSlotsBehindIt()
    {
        var broken = StudioSlot(Now.AddMinutes(5));
        var instructor = StudioInstructor.Create(broken.TenantId!.Value, "Олена Марчук");
        broken.AssignInstructor(instructor.Id);
        var fine = StudioSlot(Now.AddMinutes(6));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([broken, fine]);
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<StudioInstructor>>>(_ => throw new InvalidOperationException("boom"));
        var sweeper = new JoinOnlineHostItemSweeper(
            slots, instructors, new CreateActionItemHandler(new ActionItemRepository(_db)), new OffReleaseFlagGate(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JoinOnlineHostItemSweeper>.Instance);

        Assert.Equal(1, await sweeper.SweepAsync(Now, CancellationToken.None));

        Assert.Equal(ActionItemRecipient.ForSpace(fine.TenantId!.Value).Value, Assert.Single(await AllAsync()).RecipientRef);
    }

    [Fact]
    public async Task ACancelledClass_ClosesTheHostsItemAndTheParticipantsTogether()
    {
        var slot = StudioSlot(Now.AddMinutes(5));
        await Sweeper([slot]).SweepAsync(Now, CancellationToken.None);
        var participant = ActionItemRecipient.From(RecipientRef.ForClient(Guid.NewGuid()));
        await new CreateActionItemHandler(new ActionItemRepository(_db)).HandleAsync(
            new CreateActionItemCommand(
                slot.TenantId, participant, ActionItemType.JoinOnline, ActionItemSubjectKind.Slot, slot.Id.Value,
                VisibleFromUtc: Now, DeadlineUtc: slot.ScheduledRange.EndUtc, ClassStartsAtUtc: slot.ScheduledRange.StartUtc, Now: Now),
            CancellationToken.None);

        var cancelled = new ClassCancelled(slot.TenantId, slot.Id, Now, "host_cancelled", true);
        await new JoinOnlineOnClassCancelledActionItemHandler(new ResolveActionItemsHandler(new ActionItemRepository(_db)), TimeProvider.System).HandleAsync(
            OutboxMessage.For(slot.TenantId, typeof(ClassCancelled).FullName!, JsonSerializer.Serialize(cancelled), Now), CancellationToken.None);

        var items = await AllAsync();
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.False(i.IsOpen));
    }
}
