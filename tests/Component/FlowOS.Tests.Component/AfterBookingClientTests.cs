// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using FlowOS.Web.Booking;
using FlowOS.Web.Notifications;
using FlowOS.Web.Student;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FlowOS.Tests.Component;

// #13771 — the real client: whose class it is, what counts as booked before, and what one press writes.
public sealed class AfterBookingClientTests
{
    private static readonly PlatformActorId Person = new(Guid.NewGuid());
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly TenantId Hall = TenantId.New();
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 18, 0, 0, TimeSpan.Zero);

    private readonly IStudentClient _students = Substitute.For<IStudentClient>();
    private readonly IStudentBookingClient _bookings = Substitute.For<IStudentBookingClient>();
    private readonly IFollowClient _follows = Substitute.For<IFollowClient>();
    private readonly IHiddenBannerClient _prompts = Substitute.For<IHiddenBannerClient>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly List<string> _studied = [];
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly IAccountIdentityReader _identities = Substitute.For<IAccountIdentityReader>();

    public AfterBookingClientTests()
    {
        _students.GetOwnProfileAsync(Person, Arg.Any<CancellationToken>()).Returns(_ => new StudentProfileDto(Guid.NewGuid(), Person.Value, "Оля", "Active", [.. _studied], false, null, Start));
        _bookings.GetUpcomingBookingsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        _prompts.GetAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        Named("Оля Коваль");
    }

    private void Named(string? name) =>
        _identities.ReadAsync(Person, Arg.Any<CancellationToken>()).Returns(new AccountIdentity(Modules.Platform.Domain.Identity.AccountKeyKind.Email, null, "olia@example.test", name));

    [Fact]
    public async Task FlagOff_ReadsNothing()
    {
        var rows = await Client(on: false).GetMissingAsync(Person, Guid.NewGuid(), CancellationToken.None);

        Assert.Empty(rows);
        await _slots.DidNotReceiveWithAnyArgs().FindByIdAsync(default, default);
    }

    [Fact]
    public async Task ARentersClassInAHall_OffersTheTeacher_AndNotTheSpace()
    {
        var slot = Given(SlotOwner.Practitioner(Teacher));

        var rows = await Client().GetMissingAsync(Person, slot, CancellationToken.None);

        Assert.Equal([AfterBookingRowKind.Discipline, AfterBookingRowKind.Teacher], rows.Select(r => r.Kind));
        Assert.Equal("Марія Бондар", rows[1].Name);
    }

    [Fact]
    public async Task AStudiosClass_OffersTheSpace()
    {
        var slot = Given(SlotOwner.Studio(Hall));

        var rows = await Client().GetMissingAsync(Person, slot, CancellationToken.None);

        var space = Assert.Single(rows, r => r.Kind == AfterBookingRowKind.Space);
        Assert.Equal(Hall.Value, space.Id);
        Assert.Equal("Простір Дихання", space.Name);
    }

    [Fact]
    public async Task APromptAlreadyAnswered_IsNotListed()
    {
        var slot = Given(SlotOwner.Practitioner(Teacher));
        _prompts.GetAsync(Person, Arg.Any<CancellationToken>())
            .Returns([new Modules.Notifications.Application.Queries.HiddenBannerDto(HiddenBannerKind.AfterBookingTeacher, Teacher.Value, null)]);

        var rows = await Client().GetMissingAsync(Person, slot, CancellationToken.None);

        Assert.Equal([AfterBookingRowKind.Discipline], rows.Select(r => r.Kind));
    }

    [Fact]
    public async Task Saving_KeepsWhatIsStudiedAlready_AndFollows()
    {
        _studied.Add("Pilates");

        var failed = await Client().SaveAsync(Person, Rows(), CancellationToken.None);

        Assert.Empty(failed);
        await _students.Received(1).SetDisciplinePreferencesAsync(
            Person, "Оля Коваль", Arg.Is<IReadOnlyList<string>>(l => l.SequenceEqual(new[] { "Pilates", "Hatha" })), Arg.Any<CancellationToken>());
        await _follows.Received(1).SetFollowingActorAsync(Person, Teacher, true, Arg.Any<CancellationToken>());
        await _follows.Received(1).SetFollowingStudioAsync(Person, Hall, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ADisciplineAlreadyStudied_IsNotWrittenAgain()
    {
        _studied.Add("Hatha");

        await Client().SaveAsync(Person, Rows(), CancellationToken.None);

        await _students.DidNotReceiveWithAnyArgs().SetDisciplinePreferencesAsync(default!, default!, default!, default);
    }

    // A profile is made on the first write, and it refuses an empty name.
    [Fact]
    public async Task APersonWithNoNameYet_CanStillKeepTheDiscipline()
    {
        Named(null);
        _students.GetOwnProfileAsync(Person, Arg.Any<CancellationToken>()).Returns((StudentProfileDto?)null);

        var failed = await Client().SaveAsync(Person, Rows(), CancellationToken.None);

        Assert.Empty(failed);
        await _students.Received(1).SetDisciplinePreferencesAsync(Person, "Учень", Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    // A renter's class booked under the hall's client card is not a class of the space (D52-X109 (5)).
    [Theory]
    [InlineData(SlotOwnerKind.Practitioner, true)]
    [InlineData(SlotOwnerKind.Studio, false)]
    public async Task OnlyTheSpacesOwnClassBefore_CountsAsBeenInTheSpace(SlotOwnerKind earlierOwner, bool offered)
    {
        var slot = Given(SlotOwner.Studio(Hall));
        var earlier = ScheduleSlot.CreateHistoricalFixture(
            Hall, "Йога", new TimeRange(Start.AddDays(-7), Start.AddDays(-7).AddHours(1)), 10, "Hatha", HallId.New(),
            ownedBy: earlierOwner == SlotOwnerKind.Studio ? SlotOwner.Studio(Hall) : SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
        _slots.FindByIdAsync(earlier.Id, Arg.Any<CancellationToken>()).Returns(earlier);
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([Booked(earlier.Id.Value) with { InstructorActorId = Teacher.Value }]);

        var rows = await Client().GetMissingAsync(Person, slot, CancellationToken.None);

        Assert.Equal(offered, rows.Any(r => r.Kind == AfterBookingRowKind.Space));
    }

    [Fact]
    public async Task ARowThatCannotBeSaved_IsReturned_AndTheOthersAreSaved()
    {
        _follows.SetFollowingActorAsync(Person, Teacher, true, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("follow.failed"));

        var failed = await Client().SaveAsync(Person, Rows(), CancellationToken.None);

        Assert.Equal(AfterBookingRowKind.Teacher, Assert.Single(failed).Kind);
        await _follows.Received(1).SetFollowingStudioAsync(Person, Hall, true, Arg.Any<CancellationToken>());
    }

    private static List<AfterBookingRow> Rows() =>
    [
        new(AfterBookingRowKind.Discipline, "Hatha", AfterBookingRules.DisciplineId("Hatha"), "Хатха"),
        new(AfterBookingRowKind.Teacher, Teacher.Value.ToString("N"), Teacher.Value, "Марія Бондар"),
        new(AfterBookingRowKind.Space, Hall.Value.ToString("N"), Hall.Value, "Простір Дихання"),
    ];

    private static EnrichedBookingDto Booked(Guid slotId) => new(
        Guid.NewGuid(), Hall.Value, "Простір Дихання", slotId, "Йога", Start.AddDays(-7), Start.AddDays(-7).AddHours(1), "Confirmed", Start.AddDays(-8), null, null);

    private Guid Given(SlotOwner owner)
    {
        var instructor = StudioInstructor.Create(Hall, "Марія Бондар");
        instructor.LinkActor(Teacher);
        var slot = ScheduleSlot.CreateHistoricalFixture(
            Hall, "Хатха", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), instructorId: instructor.Id, ownedBy: owner);
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        _instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>()).Returns([instructor]);
        return slot.Id.Value;
    }

    private AfterBookingClient Client(bool on = true)
    {
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Hall, Arg.Any<CancellationToken>()).Returns(Tenant.Create(Hall, "Простір Дихання", "dyhannia"));
        var own = Substitute.For<IBookingRepository>();
        own.FindByActorSubjectAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var services = new ServiceCollection()
            .AddSingleton(_slots).AddSingleton(tenants).AddSingleton(_instructors).AddSingleton(own)
            .AddSingleton(Substitute.For<IPractitionerProfileRepository>())
            .BuildServiceProvider();
        var shared = Substitute.For<IStringLocalizer<SharedResource>>();
        shared["Facet.Student"].Returns(new LocalizedString("Facet.Student", "Учень"));

        return new AfterBookingClient(
            services.GetRequiredService<IServiceScopeFactory>(),
            on ? new OnlyReleaseFlagGate(ReleaseFlags.BookingSaveForNextTime) : new OffReleaseFlagGate(),
            Catalogue, _students, _bookings, _follows, _prompts, _identities, shared, NullLogger<AfterBookingClient>.Instance);
    }

    private static ICatalogueReader Catalogue
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "config", "disciplines", "taxonomy.json")))
                dir = dir.Parent;
            return Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson(
                [File.ReadAllText(Path.Combine(dir!.FullName, "config", "disciplines", "taxonomy.json"))]);
        }
    }
}
