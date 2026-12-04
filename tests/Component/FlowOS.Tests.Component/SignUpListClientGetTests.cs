// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Compliance.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #11443 (the hotspot «SignUpListClient.GetAsync», complexity 26, 0 % of it ran): a class's sign-up list — two sections that share one row grammar and one gate. A viewer without standing, a class that
// cannot be read and a venue-less class get null (a refusal, never an empty view); a class nobody booked gets two empty lists and NO disclosure record; only CONFIRMED bookings are signed up, the queue
// keeps its order, an erased or missing client is skipped without reordering the rest, a person's face comes from one batched read, and one disclosure is recorded when a row is shown.
// The real client runs over the real event-detail, waitlist and disclosure handlers; the stores and the two admin clients are doubles.
public sealed class SignUpListClientGetTests
{
    private static readonly DateTimeOffset Joined = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Joined.AddDays(2);
    private static readonly TenantId Studio = TenantId.New();
    private static readonly Guid ViewerActor = Guid.NewGuid();

    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly IHallRepository _halls = Substitute.For<IHallRepository>();
    private readonly IWaitlistRepository _waitlist = Substitute.For<IWaitlistRepository>();
    private readonly ICrmAdminClient _crm = Substitute.For<ICrmAdminClient>();
    private readonly IBookingAdminClient _bookingsAdmin = Substitute.For<IBookingAdminClient>();
    private readonly IPersonAvatarClient _faces = Substitute.For<IPersonAvatarClient>();
    private readonly IContactDisclosureRepository _disclosures = Substitute.For<IContactDisclosureRepository>();
    private readonly List<BookingDto> _bookings = [];
    private readonly List<WaitlistEntry> _queue = [];
    private readonly Dictionary<Guid, string> _faceRefs = [];
    private readonly IStudentProfileRepository _profiles = Substitute.For<IStudentProfileRepository>();
    private readonly IEdgeRepository _edges = Substitute.For<IEdgeRepository>();
    private readonly UserManager<FlowOSUser> _users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
    private IReleaseFlagGate _release = new OffReleaseFlagGate();

    private ScheduleSlot _slot = null!;

    private SignUpListClient Sut()
    {
        _bookingsAdmin.GetSlotBookingsAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<BookingDto>>(_bookings));
        _waitlist.GetQueuedBySlotAsync(Arg.Any<TenantId>(), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<WaitlistEntry>>(_queue));
        _faces.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(_ => (IReadOnlyDictionary<Guid, string>)_faceRefs);

        var services = new ServiceCollection();
        services.AddSingleton(_slots).AddSingleton(_instructors).AddSingleton(_halls).AddSingleton(_waitlist)
            .AddSingleton(_crm).AddSingleton(_bookingsAdmin).AddSingleton(_faces).AddSingleton(_disclosures);
        services.AddScoped<GetEventDetailHandler>();
        services.AddScoped<GetSlotWaitlistQueryHandler>();
        services.AddScoped<RecordContactDisclosureHandler>();
        var authority = Substitute.For<ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<PlatformActorId>(0).Value == ViewerActor && call.ArgAt<TenantId>(1) == Studio);
        services.AddSingleton(authority).AddSingleton(_profiles).AddSingleton(_edges).AddSingleton(_users).AddSingleton(_release);
        services.AddScoped<GetStudentContactForSpaceHandler>();
        services.AddScoped<GetStudentContactForTeacherHandler>();
        return new SignUpListClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private ScheduleSlot StudioClass()
    {
        _slot = ScheduleSlot.Create(Studio, "Хатха", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New());
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(_slot));
        return _slot;
    }

    private static ClaimsPrincipal Host() => new(new ClaimsIdentity(
        [
            new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, ViewerActor.ToString()),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", Studio.Value.ToString()),
        ], "test"));

    private static ClaimsPrincipal Stranger() => new(new ClaimsIdentity(
        [new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));

    private Guid Person(
        string first, string last, string? phone = "+380671112233", string? email = "x@example.com", bool erased = false, Guid? actor = null, bool known = true, bool phoneFromAccount = false)
    {
        var id = Guid.NewGuid();
        if (known)
            _crm.GetClientAsync(Studio, id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ClientDto?>(
                new ClientDto(id, first, last, email, phone, "Active", true, erased, LinkedActorId: actor, PhoneFromAccount: phoneFromAccount)));
        else
            _crm.GetClientAsync(Studio, id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ClientDto?>(null));
        return id;
    }

    private void Booked(Guid client, string status = "Confirmed") =>
        _bookings.Add(new BookingDto(Guid.NewGuid(), BookingSubjectKind.Client, client, _slot.Id.Value, status, Joined, Joined, null, null));

    private void Queued(Guid client, int position) =>
        _queue.Add(WaitlistEntry.Join(
            Studio, BookingSubject.OfClient(new ClientId(client)), new BookingSlotId(_slot.Id.Value), bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: Start, nowUtc: Joined, bookerHasActiveBooking: false));

    [Fact]
    public async Task AClassThatCannotBeRead_IsAnAnswerOfNull()
    {
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(null));

        Assert.Null(await Sut().GetAsync(Guid.NewGuid(), Host(), CancellationToken.None));
    }

    [Fact]
    public async Task AViewerWithoutStanding_GetsNull_AndNothingIsRead()
    {
        var slot = StudioClass();

        Assert.Null(await Sut().GetAsync(slot.Id.Value, Stranger(), CancellationToken.None));
        await _bookingsAdmin.DidNotReceiveWithAnyArgs().GetSlotBookingsAsync(default, default, default);
    }

    [Fact]
    public async Task AVenuelessClass_HasNoRosterToRead_AndIsNull()
    {
        var venueless = ScheduleSlot.Create(null, "Подія", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", hallId: null, location: "Маріїнський парк", ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(venueless));

        Assert.Null(await Sut().GetAsync(venueless.Id.Value, Host(), CancellationToken.None));
        await _bookingsAdmin.DidNotReceiveWithAnyArgs().GetSlotBookingsAsync(default, default, default);
    }

    [Fact]
    public async Task AClassNobodyBooked_IsTwoEmptyLists_AndRecordsNoDisclosure()
    {
        var slot = StudioClass();

        var view = await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None);

        Assert.NotNull(view);
        Assert.Empty(view.SignedUp);
        Assert.Empty(view.Waitlisted);
        await _disclosures.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task OnlyConfirmedBookings_AreSignedUp_WithNameContactAndTheBookingId()
    {
        var slot = StudioClass();
        var nina = Person("Ніна", "Клієнт", phone: "+380671112233", email: "nina@example.com");
        var cancelled = Person("Інна", "Скасована");
        var requested = Person("Оля", "Очікує");
        Booked(nina);
        Booked(cancelled, status: "Cancelled");
        Booked(requested, status: "Requested");

        var view = await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None);

        var row = Assert.Single(view!.SignedUp);
        Assert.Equal(nina, row.ClientId);
        Assert.Equal("Ніна Клієнт", row.DisplayName);
        Assert.Equal("+380671112233", row.Phone);
        Assert.Equal("nina@example.com", row.Email);
        Assert.False(row.HasPlatformAccount);
        Assert.Equal(_bookings[0].Id, row.BookingId);
    }

    [Fact]
    public async Task ABlankPhoneOrEmail_IsNull_NotAnEmptyString()
    {
        var slot = StudioClass();
        Booked(Person("Ніна", "Клієнт", phone: "  ", email: ""));

        var row = Assert.Single((await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None))!.SignedUp);

        Assert.Null(row.Phone);
        Assert.Null(row.Email);
    }

    // #11449 — the repository answers in booking order and a booking's id is a random Guid, so a list in that order read as no order at
    // all. The signed-up section is by the name read on the row, a nameless row last, and two people of one name keep one order.
    [Fact]
    public async Task TheSignedUpList_ReadsByName_WhateverOrderTheBookingsCameIn_ANamelessRowLast()
    {
        var slot = StudioClass();
        Booked(Person("Ярослав", "Мудрий"));
        Booked(Person("", ""));
        Booked(Person("Олена", "Яр"));
        Booked(Person("анна", "Бондар"));
        Booked(Person("Олена", "Бойко"));

        var view = await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None);

        Assert.Equal(["анна Бондар", "Олена Бойко", "Олена Яр", "Ярослав Мудрий", ""], view!.SignedUp.Select(e => e.DisplayName));
    }

    [Fact]
    public async Task TwoPeopleOfOneName_KeepOneOrder_WhateverOrderTheBookingsCameIn()
    {
        var slot = StudioClass();
        var one = Person("Олена", "Яр");
        var two = Person("Олена", "Яр");
        Booked(one);
        Booked(two);
        var sut = Sut();
        var first = (await sut.GetAsync(slot.Id.Value, Host(), CancellationToken.None))!.SignedUp.Select(e => e.BookingId).ToList();

        _bookings.Reverse();
        var reversed = (await sut.GetAsync(slot.Id.Value, Host(), CancellationToken.None))!.SignedUp.Select(e => e.BookingId).ToList();

        Assert.Equal(first, reversed);
    }

    [Fact]
    public async Task TheQueue_KeepsItsOrder_AndAnErasedOrMissingClient_IsSkippedWithoutReorderingTheRest()
    {
        var slot = StudioClass();
        var first = Person("Перша", "Черга");
        var erased = Person("Стерта", "Особа", erased: true);
        var missing = Person("Немає", "Особи", known: false);
        var last = Person("Остання", "Черга");
        Queued(first, 1);
        Queued(erased, 2);
        Queued(missing, 3);
        Queued(last, 4);

        var view = await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None);

        Assert.Equal(["Перша Черга", "Остання Черга"], view!.Waitlisted.Select(e => e.DisplayName));
        Assert.All(view.Waitlisted, e => Assert.Null(e.BookingId));
    }

    [Fact]
    public async Task APersonWithAnAccountAndAFace_HasBothOnTheirRow_InBothSections_FromOneBatchedRead()
    {
        var slot = StudioClass();
        var actorA = Guid.NewGuid();
        var actorB = Guid.NewGuid();
        var signed = Person("Ніна", "Клієнт", actor: actorA);
        var queued = Person("Оля", "Черга", actor: actorB);
        Booked(signed);
        Queued(queued, 1);
        _faceRefs[actorA] = "face-a";
        _faceRefs[actorB] = "face-b";

        var view = await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None);

        var signedRow = Assert.Single(view!.SignedUp);
        var queuedRow = Assert.Single(view.Waitlisted);
        Assert.True(signedRow.HasPlatformAccount);
        Assert.Equal("face-a", signedRow.AvatarRef);
        Assert.Equal("face-b", queuedRow.AvatarRef);
        await _faces.ReceivedWithAnyArgs(1).GetManyAsync(default!, default);
    }

    [Fact]
    public async Task APersonWithNoAccount_AsksNoFace()
    {
        var slot = StudioClass();
        Booked(Person("Ніна", "Клієнт", actor: null));

        await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None);

        await _faces.DidNotReceiveWithAnyArgs().GetManyAsync(default!, default);
    }

    [Fact]
    public async Task ARowShown_RecordsOneDisclosure_NotOnePerRow()
    {
        var slot = StudioClass();
        Booked(Person("Ніна", "Клієнт"));
        Booked(Person("Оля", "Клієнт"));
        Queued(Person("Ліля", "Черга"), 1);

        await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None);

        await _disclosures.ReceivedWithAnyArgs(1).AddAsync(default!, default);
        await _disclosures.ReceivedWithAnyArgs(1).SaveChangesAsync(default);
    }

    // #12097 (D52-V2, D52-X59a) — «Хто записався» follows the client card's rule, not the CRM record as such. With Release.Account.SpaceContactSharing on, a number that came from the
    // student's account shows to the space only while the student shares it with spaces; a number the space typed itself always shows (DEC-032); with the flag off nothing changes.
    [Theory]
    [InlineData(true, false, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, true, true)]
    public async Task TheHost_SeesTheLinkedStudentsPhone_ByTheStudentsSwitch_WhenTheFlagIsOn(bool flagOn, bool sharesWithSpaces, bool phoneFromAccount, bool shown)
    {
        if (flagOn)
            _release = new OnlyReleaseFlagGate(ReleaseFlags.AccountSpaceContactSharing);
        var slot = StudioClass();
        var student = Student(sharesWithSpaces);
        Booked(Person("Софія", "Лінк", phone: "+380671112233", actor: student, phoneFromAccount: phoneFromAccount));

        var row = Assert.Single((await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None))!.SignedUp);

        Assert.Equal(shown ? "+380671112233" : null, row.Phone);
        Assert.Equal(!shown, row.PhoneHidden);
    }

    // #12097 layer 2 — «номер приховано» is said only of a number that exists: a record with no phone is not «hidden», whoever looks.
    [Fact]
    public async Task ARecordWithNoPhone_IsNotHidden_EvenWhenTheRuleWouldWithholdOne()
    {
        _release = new OnlyReleaseFlagGate(ReleaseFlags.AccountSpaceContactSharing);
        var slot = StudioClass();
        Booked(Person("Софія", "Безномера", phone: null, actor: Student(sharesWithSpaces: false), phoneFromAccount: false));

        var row = Assert.Single((await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None))!.SignedUp);

        Assert.Null(row.Phone);
        Assert.False(row.PhoneHidden);
    }

    [Fact]
    public async Task AWithheldPhone_IsWithheldInTheQueueToo()
    {
        _release = new OnlyReleaseFlagGate(ReleaseFlags.AccountSpaceContactSharing);
        var slot = StudioClass();
        Queued(Person("Софія", "Черга", actor: Student(sharesWithSpaces: false), phoneFromAccount: true), 1);

        var row = Assert.Single((await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None))!.Waitlisted);

        Assert.Null(row.Phone);
    }

    // DEC-153 rule #4 — a view whose every phone was withheld and which carries no e-mail returns no contact, so nothing is recorded as disclosed.
    [Fact]
    public async Task AViewWhoseOnlyPhoneIsWithheld_AndNoEmail_RecordsNoDisclosure()
    {
        _release = new OnlyReleaseFlagGate(ReleaseFlags.AccountSpaceContactSharing);
        var slot = StudioClass();
        Booked(Person("Софія", "Лінк", email: null, actor: Student(sharesWithSpaces: false), phoneFromAccount: true));

        var row = Assert.Single((await Sut().GetAsync(slot.Id.Value, Host(), CancellationToken.None))!.SignedUp);

        Assert.Null(row.Phone);
        await _disclosures.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    // DEC-391 / DEC-032 — the class's teacher who does not run the space reads the teacher's rule, as on the client card and the roster's namesake tail: the space's own record of a person
    // with no account is not hers, and a linked student's number reaches her only over an open edge the student shares it on.
    [Fact]
    public async Task TheClassTeacher_WhoIsNotTheHost_SeesNoSpaceRecordedPhone_AndNoUnsharedOne()
    {
        var teacher = Guid.NewGuid();
        var slot = StudioClass();
        var instructor = StudioInstructor.Create(Studio, "Олена Викладачка");
        instructor.LinkActor(new PlatformActorId(teacher));
        slot.AssignInstructor(instructor.Id);
        _instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([instructor]));
        Booked(Person("Ніна", "Безакаунта", phone: "+380671112233", actor: null));
        Booked(Person("Софія", "Лінк", phone: "+380509998877", actor: Student(sharesWithSpaces: true)));
        var teacherViewer = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, teacher.ToString())], "test"));

        var view = await Sut().GetAsync(slot.Id.Value, teacherViewer, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(2, view.SignedUp.Count);
        Assert.All(view.SignedUp, e => Assert.Null(e.Phone));
        Assert.All(view.SignedUp, e => Assert.True(e.PhoneHidden));
    }

    private Guid Student(bool sharesWithSpaces)
    {
        var actor = PlatformActorId.New();
        var profile = StudentProfile.Provision(actor, "Софія");
        if (!sharesWithSpaces)
            profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, Joined, withSpaces: true);
        _profiles.FindByActorAsync(actor, Arg.Any<CancellationToken>()).Returns(profile);
        Assert.True(AccountPhoneKey.TryCreate("+380671112233", out var key));
        _users.FindByIdAsync(actor.Value.ToString()).Returns(FlowOSUser.CreatePlatformUser(key));
        return actor.Value;
    }
}
