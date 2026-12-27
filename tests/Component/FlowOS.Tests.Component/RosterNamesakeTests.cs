// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Compliance.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// D52-X59/X59a (#12101, boards EventOwnerNamesakes, EventOwnerSoloNamesakes, EventDeskNamesakes) — two people with one name in «Записані» are told apart by the phone tail, and only they are:
// the tail follows the SAME rule as the full number (HostPhoneRule), so a viewer who may not see the phone here gets «номер приховано» and no digit at all.
public sealed class RosterNamesakeTests : FlowOSTestContext
{
    private static readonly TenantId Studio = TenantId.New();
    // One fixed anchor, far ahead: ScheduleSlot.Create refuses a start in the past by the real clock.
    private static readonly DateTimeOffset Start = new(2099, 5, 20, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-2);

    [Theory]
    [InlineData("+380501234567", "•• 45 67")]
    [InlineData("050 123 45 67", "•• 45 67")]
    [InlineData("+1 (415) 555-0123", "•• 01 23")]
    [InlineData("4567", "•• 45 67")]
    public void TheTail_IsTheLastFourDigitsInPairs_AndNothingBefore(string phone, string expected)
    {
        var tail = PhoneClaimMasks.Tail(phone);

        Assert.Equal(expected, tail);
        Assert.Equal(4, tail!.Count(char.IsAsciiDigit));
    }

    [Theory]
    [InlineData("123")]
    [InlineData("немає")]
    [InlineData("")]
    public void ANumberWithFewerThanFourDigits_HasNoTail(string phone) => Assert.Null(PhoneClaimMasks.Tail(phone));

    [Fact]
    public void Namesakes_AreTheNamesARosterRepeats_AsAPersonReadsThem()
    {
        var found = Namesakes.Find(["Софія", "Анна Коваль", " софія ", "Олег  Петренко", "Олег Петренко", "Ірина"]);

        Assert.Equal([0, 2, 3, 4], found.Order());
    }

    // A name typed with a tab or a no-break space between its words is the same name to the eye, so it is the same name here (review of #12106).
    [Fact]
    public void ANameWithATabOrANoBreakSpace_IsTheSameNameAsWithASpace()
    {
        var found = Namesakes.Find(["Марія\tКоваль", "Марія\u00A0Коваль", "Марія Коваль", "Марія Ковальчук"]);

        Assert.Equal([0, 1, 2], found.Order());
    }

    // «Хто прийшов» (board AttendNamesakes): the tail after a repeated name, «number hidden» for the other, and the switch names the person WITH the difference, so a screen reader can
    // tell the two «Марія» apart as well; a unique name keeps its plain label. The same in a class that is over (AttendSealed: the list in correction).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhoCame_DrawsTheTailOrHidden_AfterARepeatedName_AndPutsItInTheSwitchName(bool correctingAClassThatIsOver)
    {
        RosterRowDto Student(string name, NamesakeMark? mark) =>
            new(FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole.Student, Guid.NewGuid(), name, FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.Present, Namesake: mark);
        var rows = new[] { Student("Марія", new NamesakeMark("•• 45 67")), Student("Марія", new NamesakeMark(null)), Student("Анна Шевчук", null) };

        var cut = Render<WhoCameList>(p => p.Add(c => c.Rows, rows).Add(c => c.NameOf, r => r.DisplayName).Add(c => c.Correcting, correctingAClassThatIsOver));

        var marks = cut.FindAll("[data-testid=wcl-namesake]");
        Assert.Equal(["•• 45 67", "number hidden"], marks.Select(m => m.TextContent));
        var labels = cut.FindAll(".wcl-row [role=switch]").Select(s => s.GetAttribute("aria-label")).ToList();
        Assert.Equal(["Марія, •• 45 67: present", "Марія, number hidden: present", "Анна Шевчук: present"], labels);
    }

    [Fact]
    public void AnEmptyName_IsNoOnesNamesake()
    {
        Assert.Empty(Namesakes.Find(["", "  ", null, "Анна"]));
    }

    [Fact]
    public async Task TheSpacesHost_SeesTheTailOfTheNamesakeWhoseRecordHasAPhone_AndHiddenForTheOther_AndNothingOnAUniqueRow()
    {
        var f = Setup();

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal("•• 45 67", Row(view, f.SofiaWithPhone).Namesake!.PhoneTail);
        Assert.NotNull(Row(view, f.SofiaWithoutPhone).Namesake);
        Assert.Null(Row(view, f.SofiaWithoutPhone).Namesake!.PhoneTail);
        Assert.Null(Row(view, f.Anna).Namesake);
    }

    // The record's number is the space's (DEC-032): the leader who is not its host has no edge to the person, so both namesakes read «номер приховано».
    [Fact]
    public async Task TheLeaderWhoIsNotTheHost_WithNoOpenEdge_SeesNoDigits()
    {
        var f = Setup();

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.NotNull(view);
        Assert.All(view.Rows.Where(r => r.Name.StartsWith("Софія", StringComparison.Ordinal)), r => Assert.Null(r.Namesake!.PhoneTail));
        Assert.Null(Row(view, f.Anna).Namesake);
    }

    [Fact]
    public async Task TheLeader_WithAnOpenEdgeToAStudentWhoSharesThePhone_SeesTheTailOfTheAccountsNumber()
    {
        var f = Setup(teacherHasEdgeToSofia: true);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal("•• 88 77", Row(view, f.SofiaWithPhone).Namesake!.PhoneTail);
        Assert.Null(Row(view, f.SofiaWithoutPhone).Namesake!.PhoneTail);
    }

    // D52-V1 (flag on): a student who switched the share with spaces off takes the account's number away from the space — the tail goes with it.
    [Fact]
    public async Task SpaceSharingOn_AStudentWhoSwitchedTheShareOff_ShowsTheHostNoDigits()
    {
        var f = Setup(spaceSharing: true, sofiaSharesWithSpaces: false, sofiasPhoneFromAccount: true);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Null(Row(view, f.SofiaWithPhone).Namesake!.PhoneTail);
    }

    [Fact]
    public async Task ARosterWithNoRepeatedName_ReadsNoPhoneAtAll()
    {
        var f = Setup(secondSofia: false);

        var view = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);

        Assert.NotNull(view);
        Assert.All(view.Rows, r => Assert.Null(r.Namesake));
        await f.Authority.DidNotReceiveWithAnyArgs().IsOwnerOrAdminAsync(default, default, default);
    }

    [Fact]
    public void TheView_SaysOnSpot_OnlyForAnUnpaidSeatThatChoseTheStudio()
    {
        var rows = new[]
        {
            new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Софія", false, "Confirmed", null, BookingPaymentMark.AwaitingPayment, null, PayAtStudio: true),
            new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Ірина Шевчук", false, "Confirmed", null, BookingPaymentMark.AwaitingPayment, null),
            new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Катерина Лис", false, "Confirmed", null, BookingPaymentMark.Paid, null, PaidKopecks: 30000, PayAtStudio: true),
        };
        var roster = new ClassRosterView(ClassRosterRole.LeaderAndSpace, 12, 3, 0, 1, 1, 1, 30000, rows, []);

        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.HallName, "Світлий зал")
            .Add(c => c.LeaderName, "Марія Бондар")
            .Add(c => c.Roster, roster)
            .Add(c => c.OnAdd, EventCallback.Empty));

        var marks = cut.FindAll(".eov-pay").Select(m => m.TextContent.Trim()).ToArray();
        Assert.Equal(1, marks.Count(m => m == "on the spot"));
    }

    [Fact]
    public void TheView_DrawsTheMembershipCount_OnlyWhenItIsKnown()
    {
        var rows = new[]
        {
            new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Софія", false, "Confirmed", null, BookingPaymentMark.Membership, null, MembershipUsed: 3, MembershipTotal: 8),
            new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Ірина Шевчук", false, "Confirmed", null, BookingPaymentMark.Membership, null),
        };
        var roster = new ClassRosterView(ClassRosterRole.LeaderAndSpace, 12, 2, 0, 0, 2, 0, 0, rows, []);

        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.HallName, "Світлий зал")
            .Add(c => c.LeaderName, "Марія Бондар")
            .Add(c => c.Roster, roster)
            .Add(c => c.OnAdd, EventCallback.Empty));

        var marks = cut.FindAll(".eov-pay").Select(m => m.TextContent.Trim()).ToArray();
        Assert.Contains("membership 3 of 8", marks);
        Assert.Contains("membership", marks);
        Assert.Equal(1, marks.Count(m => m.Contains(" of ")));
    }

    [Fact]
    public void TheView_DrawsTheTailOrHidden_AfterARepeatedName_AndLeavesAUniqueRowUnchanged()
    {
        var rows = new[]
        {
            new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Софія", false, "Confirmed", null, BookingPaymentMark.Membership, null, Namesake: new NamesakeMark("•• 45 67")),
            new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Софія", false, "Confirmed", null, BookingPaymentMark.AwaitingPayment, null, Namesake: new NamesakeMark(null)),
            new ClassRosterRow(Guid.NewGuid(), Guid.NewGuid(), "Ірина Шевчук", true, "Confirmed", null, BookingPaymentMark.Paid, null, 30000),
        };
        var roster = new ClassRosterView(ClassRosterRole.LeaderAndSpace, 12, 3, 0, 1, 1, 1, 30000, rows, []);

        var cut = Render<EventOwnerView>(p => p
            .Add(c => c.Title, "Вечірня віньяса")
            .Add(c => c.StartUtc, Start).Add(c => c.EndUtc, Start.AddHours(1))
            .Add(c => c.SpaceName, "Простір Дихання").Add(c => c.HallName, "Світлий зал")
            .Add(c => c.LeaderName, "Марія Бондар")
            .Add(c => c.Roster, roster)
            .Add(c => c.OnAdd, EventCallback.Empty));

        var marks = cut.FindAll("[data-testid=eov-namesake]");
        Assert.Equal(2, marks.Count);
        Assert.Equal("•• 45 67", marks[0].TextContent);
        Assert.Equal("number hidden", marks[1].TextContent);
        Assert.Contains("Софія", marks[0].ParentElement!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(cut.FindAll(".eov-name"), n => n.TextContent.Contains("Ірина", StringComparison.Ordinal) && n.QuerySelector("[data-testid=eov-namesake]") is not null);
    }

    // Her own class (no studio): a row is a person, so the teacher's rule decides — an open edge and a shared phone give the tail, anyone else «номер приховано».
    [Fact]
    public async Task OnHerOwnClass_TheTeacherSeesTheTailOfTheNamesakeSheHasAnOpenEdgeTo_AndHiddenForTheOther()
    {
        var teacher = PlatformActorId.New();
        var slot = ScheduleSlot.Create(null, "Йога в парку", new TimeRange(Start, Start.AddHours(1)), 10, "Yoga", hallId: null, location: "Парк Шевченка", ownedBy: SlotOwner.Practitioner(teacher));
        var slotId = new BookingSlotId(slot.Id.Value);
        var sofia = PlatformActorId.New();
        var otherSofia = PlatformActorId.New();
        var anna = PlatformActorId.New();

        BookingAggregate Booked(PlatformActorId person)
        {
            var booking = BookingAggregate.CreateForVenuelessEvent(person, slotId, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            return booking;
        }

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([Booked(sofia), Booked(otherSofia), Booked(anna)]));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => new StudentProfileDto(Guid.NewGuid(), call.ArgAt<PlatformActorId>(0).Value, call.ArgAt<PlatformActorId>(0) == anna ? "Анна" : "Софія", "Active", [], false, null, Now));
        var faces = Substitute.For<IPersonAvatarClient>();
        faces.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, string>());
        var edges = Substitute.For<IEdgeRepository>();
        edges.FindTeacherEdgeAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<PlatformActorId>(0) == teacher && call.ArgAt<PlatformActorId>(1) == sofia ? TeacherStudentEdge.Open(teacher, sofia) : null);
        var profiles = Substitute.For<IStudentProfileRepository>();
        profiles.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(call => StudentProfile.Provision(call.ArgAt<PlatformActorId>(0), "Софія"));
        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(Arg.Any<string>()).Returns(Account("+380631112244"));

        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddSingleton(slots);
        services.AddSingleton(students);
        services.AddSingleton(faces);
        services.AddSingleton(edges);
        services.AddSingleton(profiles);
        services.AddSingleton(users);
        services.AddScoped<GetStudentContactForTeacherHandler>();
        services.AddSingleton<IReleaseFlagGate>(new OffReleaseFlagGate());
        services.AddScoped<GetVenuelessClassRosterHandler>();
        var client = new OwnClassRosterClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());

        var view = await client.GetAsync(slot.Id.Value, teacher, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal("•• 22 44", view.Rows.Single(r => r.ClientId == sofia.Value).Namesake!.PhoneTail);
        Assert.Null(view.Rows.Single(r => r.ClientId == otherSofia.Value).Namesake!.PhoneTail);
        Assert.Null(view.Rows.Single(r => r.ClientId == anna.Value).Namesake);
    }

    // #12188 layer 3 (board EventDesk «Написати») — the row carries the account the space writes to, for the space's roster only: the leader who is not the host gets none.
    [Fact]
    public async Task TheSpacesRows_CarryTheAccountToWriteTo_AndTheLeadersDoNot()
    {
        var f = Setup();

        var host = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Host, CancellationToken.None);
        var leader = await f.Client.GetAsync(Studio.Value, f.Slot.Id.Value, f.Teacher, CancellationToken.None);

        Assert.Equal(f.SofiaWithPhone.LinkedActorId!.Value.Value, Row(host!, f.SofiaWithPhone).ActorId);
        Assert.All(leader!.Rows, r => Assert.Null(r.ActorId));
    }

    // #12188 (board EventStudentActions, EventStudentActionsPhoneHidden) — an opened «Записані» row reads one person's contact, for the space's host only, by the same rule as the full number.
    [Fact]
    public async Task AnOpenedRow_GivesTheHostTheRecordsNumber_AndTheAccountToWriteTo_AndAuditsTheDisclosure()
    {
        var f = Setup();

        var contact = await f.Client.GetContactAsync(Studio.Value, f.Slot.Id.Value, f.BookingOf[f.SofiaWithPhone.Id.Value], f.Host, asTeacher: false, CancellationToken.None);

        Assert.NotNull(contact);
        Assert.Equal("+380501234567", contact.Phone);
        Assert.False(contact.PhoneHidden);
        Assert.Equal(f.SofiaWithPhone.LinkedActorId!.Value.Value, contact.ActorId);
        await f.Disclosures.ReceivedWithAnyArgs(1).AddAsync(default!, default);
    }

    [Fact]
    public async Task AnOpenedRow_WhoseNumberTheStudentWithheld_IsHidden_AndAuditsNothing()
    {
        var f = Setup(spaceSharing: true, sofiaSharesWithSpaces: false, sofiasPhoneFromAccount: true);

        var contact = await f.Client.GetContactAsync(Studio.Value, f.Slot.Id.Value, f.BookingOf[f.SofiaWithPhone.Id.Value], f.Host, asTeacher: false, CancellationToken.None);

        Assert.NotNull(contact);
        Assert.Null(contact.Phone);
        Assert.True(contact.PhoneHidden);
        await f.Disclosures.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AnOpenedRow_WithNoNumberAtAll_IsNotCalledHidden()
    {
        var f = Setup();

        var contact = await f.Client.GetContactAsync(Studio.Value, f.Slot.Id.Value, f.BookingOf[f.SofiaWithoutPhone.Id.Value], f.Host, asTeacher: false, CancellationToken.None);

        Assert.NotNull(contact);
        Assert.Null(contact.Phone);
        Assert.False(contact.PhoneHidden);
    }

    // The row actions are the space's: a leader who is not its host (board EventTeacher) is answered nothing, and nothing is audited.
    [Fact]
    public async Task TheLeaderWhoIsNotTheHost_GetsNoContact()
    {
        var f = Setup(teacherHasEdgeToSofia: true);

        var contact = await f.Client.GetContactAsync(Studio.Value, f.Slot.Id.Value, f.BookingOf[f.SofiaWithPhone.Id.Value], f.Teacher, asTeacher: false, CancellationToken.None);

        Assert.Null(contact);
        await f.Disclosures.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ABookingThatIsNotOnThisClass_GetsNoContact()
    {
        var f = Setup();

        Assert.Null(await f.Client.GetContactAsync(Studio.Value, f.Slot.Id.Value, Guid.NewGuid(), f.Host, asTeacher: false, CancellationToken.None));
        Assert.Null(await f.Client.GetContactAsync(TenantId.New().Value, f.Slot.Id.Value, f.BookingOf[f.Anna.Id.Value], f.Host, asTeacher: false, CancellationToken.None));
    }

    // #12188 / D52-X65 item 2 — «Скасувати її запис»: only the space's host cancels, only a booking of this class, and the booking carries the space's code.
    [Fact]
    public async Task TheHost_CancelsOneBookingOfThisClass_WithTheSpacesCode()
    {
        var f = Setup();
        var id = f.BookingOf[f.Anna.Id.Value];

        Assert.True(await f.Client.CancelBySpaceAsync(Studio.Value, f.Slot.Id.Value, id, f.Host, CancellationToken.None));

        var anna = f.Booked.Single(b => b.Id.Value == id);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Cancelled, anna.Status);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.CancelledBySpace, anna.CancellationReasonCode);
        Assert.All(f.Booked.Where(b => b.Id.Value != id), b => Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, b.Status));
    }

    [Fact]
    public async Task TheLeaderWhoIsNotTheHost_CannotCancelABooking()
    {
        var f = Setup();
        var id = f.BookingOf[f.Anna.Id.Value];

        Assert.False(await f.Client.CancelBySpaceAsync(Studio.Value, f.Slot.Id.Value, id, f.Teacher, CancellationToken.None));
        Assert.All(f.Booked, b => Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, b.Status));
    }

    [Fact]
    public async Task ABookingIdThatIsNotOnThisClass_CancelsNothing()
    {
        var f = Setup();

        Assert.False(await f.Client.CancelBySpaceAsync(Studio.Value, f.Slot.Id.Value, Guid.NewGuid(), f.Host, CancellationToken.None));
        Assert.All(f.Booked, b => Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, b.Status));
    }

    // D52-X65 item 3 — the host who leads with her Host facet off reads the phone by the teacher's rule: with no open edge to the student she sees no number,
    // though the same viewer as the space's host would.
    [Fact]
    public async Task AsTeacher_TheHostReadsTheTeachersRule_NotTheSpaces()
    {
        var f = Setup();
        var id = f.BookingOf[f.Anna.Id.Value];

        var asHost = await f.Client.GetContactAsync(Studio.Value, f.Slot.Id.Value, id, f.Host, asTeacher: false, CancellationToken.None);
        var asTeacher = await f.Client.GetContactAsync(Studio.Value, f.Slot.Id.Value, id, f.Host, asTeacher: true, CancellationToken.None);

        Assert.Equal("+380671112233", asHost!.Phone);
        Assert.Null(asTeacher!.Phone);
    }

    private static ClassRosterRow Row(ClassRosterView view, Client client) => view.Rows.Single(r => r.ClientId == client.Id.Value);

    private sealed class Fixture
    {
        public required ClassRosterClient Client { get; init; }
        public required ScheduleSlot Slot { get; init; }
        public required PlatformActorId Teacher { get; init; }
        public required PlatformActorId Host { get; init; }
        public required ISpaceAuthority Authority { get; init; }
        public required Client SofiaWithPhone { get; init; }
        public required Client SofiaWithoutPhone { get; init; }
        public required Client Anna { get; init; }
        public required IContactDisclosureRepository Disclosures { get; init; }
        public required IReadOnlyDictionary<Guid, Guid> BookingOf { get; init; }
        public required IReadOnlyList<BookingAggregate> Booked { get; init; }
    }

    private static Fixture Setup(
        bool secondSofia = true, bool teacherHasEdgeToSofia = false, bool spaceSharing = false, bool sofiaSharesWithSpaces = true, bool sofiasPhoneFromAccount = false)
    {
        var teacher = PlatformActorId.New();
        var host = PlatformActorId.New();
        var slot = ScheduleSlot.Create(Studio, "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), 12, "Yoga", hallId: null, ownedBy: SlotOwner.Practitioner(teacher));
        var slotId = new BookingSlotId(slot.Id.Value);

        var sofiaActor = PlatformActorId.New();
        var sofiaWithPhone = sofiasPhoneFromAccount
            ? Client.Create(Studio, "Софія", "Мельник", gdprConsentGiven: true)
            : Client.Create(Studio, "Софія", "Мельник", phone: "+380501234567", gdprConsentGiven: true);
        sofiaWithPhone.Link(sofiaActor, sofiasPhoneFromAccount ? "+380501234567" : null);
        var sofiaWithoutPhone = Client.Create(Studio, "Софія", secondSofia ? "Мельник" : "Гончар", gdprConsentGiven: true);
        sofiaWithoutPhone.Link(PlatformActorId.New());
        var anna = Client.Create(Studio, "Анна", "Коваль", phone: "+380671112233", gdprConsentGiven: true);
        var clients = new[] { sofiaWithPhone, sofiaWithoutPhone, anna };

        BookingAggregate Book(Client c)
        {
            var b = BookingAggregate.Create(
                Studio, new BookingClientId(c.Id.Value), slotId, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
            b.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            return b;
        }

        IReadOnlyList<BookingAggregate> booked = [.. clients.Select(Book)];
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotAsync(Arg.Any<TenantId>(), slotId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>(booked));
        bookings.GetActiveSlotIdsByClientsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<BookingClientId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<BookingClientId, IReadOnlyList<BookingSlotId>>>(new Dictionary<BookingClientId, IReadOnlyList<BookingSlotId>>()));
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetQueuedBySlotAsync(Arg.Any<TenantId>(), slotId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<WaitlistEntry>>([]));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));
        var crm = Substitute.For<IClientRepository>();
        crm.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<CrmClientId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>(clients));
        var hosts = Substitute.For<ITenantHostResolver>();
        hosts.IsHostOfTenantAsync(Studio, host, Arg.Any<CancellationToken>()).Returns(true);

        var authority = Substitute.For<ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<PlatformActorId>(0) == host && call.ArgAt<TenantId>(1) == Studio);
        var edges = Substitute.For<IEdgeRepository>();
        edges.FindTeacherEdgeAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => teacherHasEdgeToSofia && call.ArgAt<PlatformActorId>(0) == teacher && call.ArgAt<PlatformActorId>(1) == sofiaActor
                ? TeacherStudentEdge.Open(teacher, sofiaActor)
                : null);
        var profile = StudentProfile.Provision(sofiaActor, "Софія");
        if (!sofiaSharesWithSpaces)
            profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, Now, withSpaces: true);
        var profiles = Substitute.For<IStudentProfileRepository>();
        profiles.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<PlatformActorId>(0) == sofiaActor ? profile : null);
        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(sofiaActor.Value.ToString()).Returns(Account("+380509998877"));

        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<IOrderRepository>());
        services.AddSingleton(Substitute.For<IPaymentRepository>());
        services.AddScoped<GetPaymentStatusByOrderIdQueryHandler>();
        services.AddSingleton(bookings);
        services.AddSingleton(waitlist);
        services.AddSingleton(slots);
        services.AddSingleton(Substitute.For<IStudioInstructorRepository>());
        services.AddSingleton(Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>());
        services.AddSingleton(crm);
        services.AddSingleton(hosts);
        services.AddScoped<GetClassRosterHandler>();
        services.AddScoped<GetSlotStudentNotesHandler>();
        services.AddScoped<IsActorSlotInstructorHandler>();
        services.AddSingleton(Substitute.For<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>());
        services.AddScoped<FlowOS.Modules.Attendance.Application.Queries.GetStudentVisitsInTenantQueryHandler>();
        services.AddSingleton(authority);
        services.AddSingleton(edges);
        services.AddSingleton(profiles);
        services.AddSingleton(users);
        services.AddScoped<GetStudentContactForTeacherHandler>();
        services.AddScoped<GetStudentContactForSpaceHandler>();
        services.AddSingleton<IReleaseFlagGate>(spaceSharing ? new OnlyReleaseFlagGate(ReleaseFlags.AccountSpaceContactSharing) : new OffReleaseFlagGate());
        var disclosures = Substitute.For<IContactDisclosureRepository>();
        services.AddSingleton(disclosures);
        services.AddScoped<RecordContactDisclosureHandler>();
        bookings.FindAsync(Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => booked.FirstOrDefault(b => b.Id == call.ArgAt<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>(0) && b.TenantId == call.ArgAt<TenantId>(1)));
        services.AddScoped<FlowOS.Modules.Booking.Application.Commands.CancelBookingBySpaceHandler>();

        return new Fixture
        {
            Client = new ClassRosterClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new RosterClock(Now)),
            Slot = slot,
            Teacher = teacher,
            Host = host,
            Authority = authority,
            SofiaWithPhone = sofiaWithPhone,
            SofiaWithoutPhone = sofiaWithoutPhone,
            Anna = anna,
            Disclosures = disclosures,
            BookingOf = booked.ToDictionary(b => b.ClientId.Value, b => b.Id.Value),
            Booked = booked,
        };
    }

    private static FlowOSUser Account(string phone)
    {
        Assert.True(AccountPhoneKey.TryCreate(phone, out var key));
        return FlowOSUser.CreatePlatformUser(key);
    }

    private sealed class RosterClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
