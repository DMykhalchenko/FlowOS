// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using ScheduleSlotId = FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId;

namespace FlowOS.Tests.Component;

// #11443 (the hotspot «StudentWaitlistClient.GetQueuedAsync», complexity 26, 0 % of it ran): the student's own «у черзі · N» rows — every queue the person is in across
// the studios they belong to, as the CRM client they are or as the actor they stand in a practitioner's hall as, each one only while the class is still worth waiting for,
// earliest first, with the studio's name, the place counted over the entries still queued, and the leader's name. The real client runs over real handlers; only the stores are doubles.
public sealed class StudentWaitlistClientQueuedTests
{
    private static readonly DateTimeOffset Joined = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FirstClass = new(2099, 1, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId StudioA = TenantId.New();
    private static readonly TenantId StudioB = TenantId.New();
    private static readonly PlatformActorId Person = PlatformActorId.New();

    private readonly IWaitlistRepository _waitlist = Substitute.For<IWaitlistRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly List<WaitlistEntry> _entries = [];

    private StudentWaitlistClient Sut()
    {
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Client>>(_linked));
        _waitlist.GetQueuedByClientsAcrossTenantsAsync(Arg.Any<IReadOnlyCollection<ClientId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WaitlistEntry>>(
                _entries.Where(e => call.Arg<IReadOnlyCollection<ClientId>>().Any(c => c.Value == e.SubjectId)).ToList()));
        _waitlist.GetQueuedByActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WaitlistEntry>>(_entries.Where(e => e.SubjectId == Person.Value).ToList()));
        _waitlist.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WaitlistEntry>>(
                _entries.Where(e => call.Arg<IReadOnlyCollection<BookingSlotId>>().Contains(e.SlotId)).ToList()));

        var services = new ServiceCollection();
        services.AddScoped(_ => _clients);
        services.AddScoped(_ => new GetClientWaitlistPlacesAcrossTenantsQueryHandler(_waitlist));
        services.AddScoped(_ => _slots);
        services.AddScoped(_ => _tenants);
        services.AddScoped(_ => _instructors);
        return new StudentWaitlistClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private readonly List<Client> _linked = [];

    private ScheduleSlot OpenClass(TenantId studio, string title, DateTimeOffset start)
    {
        var slot = ScheduleSlot.Create(studio, title, new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New());
        slot.OpenBooking();
        _slots.FindAsync(slot.Id, studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));
        return slot;
    }

    // The entry is joined while the class is still ahead (the domain refuses otherwise); `entryStart` lets a test then judge a class that has begun since.
    private WaitlistEntry Queue(TenantId studio, BookingSubject who, ScheduleSlot slot, int position, DateTimeOffset? entryStart = null)
    {
        var entry = WaitlistEntry.Join(
            studio, who, new BookingSlotId(slot.Id.Value), bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: entryStart ?? slot.ScheduledRange.StartUtc, nowUtc: Joined, bookerHasActiveBooking: false);
        _entries.Add(entry);
        return entry;
    }

    private void StudioIs(TenantId studio, string name) =>
        _tenants.FindAsync(studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Tenant?>(Tenant.Create(studio, name, name.ToLowerInvariant().Replace(' ', '-'))));

    private Client LinkedClient(TenantId studio)
    {
        var client = Client.Create(studio, "Ніна", "Клієнт", "nina@example.com", gdprConsentGiven: true);
        _linked.Add(client);
        return client;
    }

    [Fact]
    public async Task ANobodyWhoWaitsForAnything_HasNoRows_AndNoClassIsRead()
    {
        var rows = await Sut().GetQueuedAsync(Person, CancellationToken.None);

        Assert.Empty(rows);
        await _slots.DidNotReceiveWithAnyArgs().FindAsync(default, default, default);
    }

    [Fact]
    public async Task AnActorsQueueInAPractitionersHall_IsARow_WithTheStudioTheClassAndTheLeader()
    {
        var slot = OpenClass(StudioA, "Хатха", FirstClass);
        var leader = StudioInstructor.Create(StudioA, "Іванна");
        slot.AssignInstructor(leader.Id);
        _instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([leader]));
        StudioIs(StudioA, "Простір Дихання");
        var entry = Queue(StudioA, BookingSubject.OfActor(Person), slot, position: 1);

        var row = Assert.Single(await Sut().GetQueuedAsync(Person, CancellationToken.None));

        Assert.Equal(entry.Id.Value, row.EntryId);
        Assert.Equal(StudioA.Value, row.TenantId);
        Assert.Equal("Простір Дихання", row.TenantName);
        Assert.Equal(slot.Id.Value, row.SlotId);
        Assert.Equal("Хатха", row.SlotTitle);
        Assert.Equal(FirstClass, row.StartUtc);
        Assert.Equal(FirstClass.AddHours(1), row.EndUtc);
        Assert.Equal(1, row.Place);
        Assert.Equal("Іванна", row.InstructorDisplayName);
    }

    [Fact]
    public async Task ACrmClientsQueues_AcrossTwoStudios_AreRows_EarliestClassFirst_EachWithItsOwnStudioName()
    {
        var later = OpenClass(StudioA, "Вечірня", FirstClass.AddDays(2));
        var earlier = OpenClass(StudioB, "Ранкова", FirstClass);
        StudioIs(StudioA, "Простір А");
        StudioIs(StudioB, "Простір Б");
        var inA = LinkedClient(StudioA);
        var inB = LinkedClient(StudioB);
        Queue(StudioA, BookingSubject.OfClient(new ClientId(inA.Id.Value)), later, position: 1);
        Queue(StudioB, BookingSubject.OfClient(new ClientId(inB.Id.Value)), earlier, position: 1);

        var rows = await Sut().GetQueuedAsync(Person, CancellationToken.None);

        Assert.Equal(["Ранкова", "Вечірня"], rows.Select(r => r.SlotTitle));
        Assert.Equal(["Простір Б", "Простір А"], rows.Select(r => r.TenantName));
        Assert.All(rows, r => Assert.Equal(string.Empty, r.InstructorDisplayName));
    }

    [Fact]
    public async Task ThePlace_IsCountedOverTheEntriesStillQueued_NotTheNumberTheEntryWasStampedWith()
    {
        var slot = OpenClass(StudioA, "Хатха", FirstClass);
        StudioIs(StudioA, "Простір А");
        Queue(StudioA, BookingSubject.OfActor(PlatformActorId.New()), slot, position: 1);
        Queue(StudioA, BookingSubject.OfActor(Person), slot, position: 2);

        var row = Assert.Single(await Sut().GetQueuedAsync(Person, CancellationToken.None));

        Assert.Equal(2, row.Place);
    }

    [Fact]
    public async Task ACancelledClass_IsNotARow_ThereIsNothingLeftToWaitFor()
    {
        var slot = OpenClass(StudioA, "Хатха", FirstClass);
        slot.Cancel("host.cancelled", Joined);
        StudioIs(StudioA, "Простір А");
        Queue(StudioA, BookingSubject.OfActor(Person), slot, position: 1);

        Assert.Empty(await Sut().GetQueuedAsync(Person, CancellationToken.None));
    }

    [Fact]
    public async Task AClassThatHasBegun_IsNotARow()
    {
        var begun = ScheduleSlot.CreateHistoricalFixture(StudioA, "Хатха", new TimeRange(Joined.AddYears(-80), Joined.AddYears(-80).AddHours(1)), 12, "Yin", hallId: null);
        begun.OpenBooking();
        _slots.FindAsync(begun.Id, StudioA, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(begun));
        StudioIs(StudioA, "Простір А");
        Queue(StudioA, BookingSubject.OfActor(Person), begun, position: 1, entryStart: FirstClass);

        Assert.Empty(await Sut().GetQueuedAsync(Person, CancellationToken.None));
    }

    [Fact]
    public async Task AClassThatCannotBeRead_IsNotARow_AndTheOthersStillAre()
    {
        var gone = OpenClass(StudioA, "Зникла", FirstClass);
        _slots.FindAsync(gone.Id, StudioA, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(null));
        var kept = OpenClass(StudioA, "Лишилась", FirstClass.AddDays(1));
        StudioIs(StudioA, "Простір А");
        Queue(StudioA, BookingSubject.OfActor(Person), gone, position: 1);
        Queue(StudioA, BookingSubject.OfActor(Person), kept, position: 1);

        var row = Assert.Single(await Sut().GetQueuedAsync(Person, CancellationToken.None));

        Assert.Equal("Лишилась", row.SlotTitle);
    }

    [Fact]
    public async Task TwoClassesOfOneStudio_ReadTheStudiosNameOnce()
    {
        StudioIs(StudioA, "Простір А");
        Queue(StudioA, BookingSubject.OfActor(Person), OpenClass(StudioA, "Перша", FirstClass), position: 1);
        Queue(StudioA, BookingSubject.OfActor(Person), OpenClass(StudioA, "Друга", FirstClass.AddDays(1)), position: 1);

        var rows = await Sut().GetQueuedAsync(Person, CancellationToken.None);

        Assert.Equal(2, rows.Count);
        await _tenants.Received(1).FindAsync(StudioA, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AStudioThatCannotBeRead_IsARowWithNoName_NotAMissingRow()
    {
        _tenants.FindAsync(StudioA, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Tenant?>(null));
        Queue(StudioA, BookingSubject.OfActor(Person), OpenClass(StudioA, "Хатха", FirstClass), position: 1);

        var row = Assert.Single(await Sut().GetQueuedAsync(Person, CancellationToken.None));

        Assert.Equal(string.Empty, row.TenantName);
    }
}
