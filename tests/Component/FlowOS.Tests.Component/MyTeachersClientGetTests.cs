// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.People;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11443 (the hotspot «MyTeachersClient.GetAsync», complexity 26, 0 % of it ran): «Мої викладачі» (DEC-283, DEC-391) — the student's own view of who sees what. A teacher is listed only
// while their channel is open; the phone and the e-mail are the student's OWN account values, shown only while the student shares that channel, and «visible» only where the edge's override does
// not switch it off; a space is listed where a CRM client is linked to this person. The real client runs over real handlers; only the stores are doubles.
public sealed class MyTeachersClientGetTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Student = PlatformActorId.New();

    private readonly IEdgeRepository _edges = Substitute.For<IEdgeRepository>();
    private readonly IStudentProfileRepository _profiles = Substitute.For<IStudentProfileRepository>();
    private readonly IPractitionerProfileRepository _teacherPages = Substitute.For<IPractitionerProfileRepository>();
    private readonly IPractitionerHiddenActors _hidden = Substitute.For<IPractitionerHiddenActors>();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private readonly IPersonAvatarClient _faces = Substitute.For<IPersonAvatarClient>();
    private readonly IPeopleClient _people = Substitute.For<IPeopleClient>();
    private readonly ITeacherClientRepository _acts = Substitute.For<ITeacherClientRepository>();
    private readonly ITeacherMembershipPlansClient _plans = Substitute.For<ITeacherMembershipPlansClient>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly UserManager<FlowOSUser> _users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
    private readonly Dictionary<Guid, string> _faceRefs = [];
    private readonly Dictionary<Guid, TeacherStudentEdge> _edgeByTeacher = [];
    private readonly List<PlatformActorId> _teachers = [];
    private readonly List<Client> _linked = [];
    private readonly IReleaseFlagGate _release = Substitute.For<IReleaseFlagGate>();
    private readonly ICityReference _cities = Substitute.For<ICityReference>();
    private readonly IStudentBookingClient _bookings = Substitute.For<IStudentBookingClient>();
    private readonly ISlotAttendanceProjectionClient _attendance = Substitute.For<ISlotAttendanceProjectionClient>();
    private readonly List<EnrichedBookingDto> _history = [];
    private readonly Dictionary<Guid, SlotAttendanceOutcome> _marks = [];

    private MyTeachersClient Sut()
    {
        _edges.GetTeachersWithOpenChannelForStudentAsync(Student, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<PlatformActorId>>(_teachers));
        // Both actor arguments are matched with Arg.Any (NSubstitute cannot tell two PlatformActorId apart when one is a raw value); the teacher is read back by position.
        _edges.FindTeacherEdgeAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(call.ArgAt<PlatformActorId>(1) == Student ? _edgeByTeacher.GetValueOrDefault(call.ArgAt<PlatformActorId>(0).Value) : null));
        _faces.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(_ => (IReadOnlyDictionary<Guid, string>)_faceRefs);
        _clients.GetByLinkedActorAcrossTenantsAsync(Student, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<Client>>(_linked));

        _bookings.GetBookingHistoryAsync(Student, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<EnrichedBookingDto>>(_history));
        _attendance.ForSlotsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyDictionary<Guid, SlotAttendanceOutcome>>(_marks));

        var services = new ServiceCollection();
        services.AddSingleton(_bookings).AddSingleton(_attendance);
        services.AddSingleton(_release);
        services.AddSingleton(_cities);
        services.AddSingleton(_teacherPages).AddSingleton(_hidden);
        services.AddSingleton(_edges).AddSingleton(_profiles).AddSingleton(_practitioners).AddSingleton(_faces)
            .AddSingleton(_clients).AddSingleton(_tenants).AddSingleton(_users).AddSingleton(_people).AddSingleton(_acts).AddSingleton(_plans)
            .AddSingleton<TimeProvider>(new FixedClock(Anchor));
        services.AddScoped<GetStudentActsWithTeacherHandler>();
        services.AddScoped<GetTeachersWithOpenChannelForStudentHandler>();
        services.AddScoped<GetStudentProfileHandler>();
        services.AddScoped<GetStudentContactForTeacherHandler>();
        services.AddScoped<GetStudentContactForSpaceHandler>();
        return new MyTeachersClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private PlatformActorId Teacher(string? name, bool openEdge = true)
    {
        var id = PlatformActorId.New();
        _teachers.Add(id);
        if (openEdge)
            _edgeByTeacher[id.Value] = TeacherStudentEdge.Open(id, Student);
        _practitioners.GetOwnProfileAsync(id, Arg.Any<CancellationToken>()).Returns(
            name is null ? null : new PractitionerProfileDto(Guid.NewGuid(), id.Value, name, "slug", "Active", [], [], null, null, Anchor));
        return id;
    }

    private PlatformActorId TaughtInASpace(string? rosterName, string? profileName, bool attended = true)
    {
        var teacher = PlatformActorId.New();
        var slot = Guid.NewGuid();
        _history.Add(new EnrichedBookingDto(Guid.NewGuid(), Guid.NewGuid(), "Простір Дихання", slot, "Хатха", Anchor.AddDays(-30), Anchor.AddDays(-30).AddHours(1),
            "Confirmed", Anchor.AddDays(-31), null, null, InstructorDisplayName: rosterName ?? string.Empty, InstructorActorId: teacher.Value));
        _marks[slot] = new SlotAttendanceOutcome(true, new Dictionary<Guid, PartFulfilment>
        {
            [TrustSubjectRef.From(Student).Opaque] = attended ? PartFulfilment.Present : PartFulfilment.NotFulfilled,
        });
        if (profileName is not null)
            Page(teacher, profileName);
        _hidden.GetAsync(HidingLevels.Everywhere, Arg.Any<CancellationToken>()).Returns(Task.FromResult(new HiddenActorSet(true, [])));
        _release.IsEnabled(ReleaseFlags.FeedNextClass).Returns(true);
        return teacher;
    }

    private void Page(PlatformActorId teacher, string name, bool published = true, string slug = "taught")
    {
        var profile = PractitionerProfile.Create(teacher, name);
        profile.SetSlug(PractitionerSlug.FromStored(slug));
        profile.SetDisciplines([new PractitionerDiscipline("Хатха", "yoga", DisciplineElement.Fire)]);
        if (published)
            profile.Activate();
        _teacherPages.FindByActorAsync(teacher, Arg.Any<CancellationToken>()).Returns(profile);
    }

    // D52-X108 (#13701): a class attended through a space lists its teacher, with no contact.
    [Fact]
    public async Task ATeacherOfAClassAttendedInASpace_IsARow_WithTheSpaceAndNoContact()
    {
        StudentSharing(phone: true, email: true);
        Account("+380671234567", "nina@example.com");
        var teacher = TaughtInASpace("Ірина", "Ірина Вербицька");
        _people.GetTeacherStudentNextClassAsync(teacher, Student, Anchor, Arg.Any<CancellationToken>()).Returns(new StudentNextClass(Anchor.AddDays(2), "Хатха"));

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Equal(teacher, row.ActorId);
        Assert.Equal("Ірина Вербицька", row.DisplayName);
        Assert.Equal("Простір Дихання", row.ViaSpace);
        Assert.Equal("taught", row.Slug);
        Assert.Null(row.DisclosedPhone);
        Assert.Null(row.DisclosedEmail);
        Assert.False(row.PhoneVisible);
        Assert.False(row.EmailVisible);
        Assert.Equal((Anchor.AddDays(2), "Хатха"), (row.NextClassUtc, row.NextClassTitle));
        Assert.Equal("Хатха", Assert.Single(row.Disciplines!));
    }

    // #13728 — the row shows what a stranger may see: with no page to link to, only the name the space's roster carries.
    [Theory]
    [InlineData(false, "taught", false)]
    [InlineData(true, "380501112233", false)]
    [InlineData(true, "taught", true)]
    public async Task WithNoPublicPage_TheRowCarriesTheRosterNameAlone(bool published, string slug, bool hidden)
    {
        var teacher = TaughtInASpace("Ірина", profileName: null);
        Page(teacher, "Ірина Вербицька", published, slug);
        if (hidden)
            _hidden.GetAsync(HidingLevels.Everywhere, Arg.Any<CancellationToken>()).Returns(Task.FromResult(new HiddenActorSet(true, [teacher])));

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Equal("Ірина", row.DisplayName);
        Assert.Null(row.Slug);
        Assert.Empty(row.Disciplines!);
    }

    [Fact]
    public async Task WithNoProfile_TheRosterNameIsRead()
    {
        TaughtInASpace("Ірина", profileName: null);

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Equal("Ірина", row.DisplayName);
        Assert.Null(row.Slug);
    }

    [Fact]
    public async Task AMissedClass_ListsNobody()
    {
        TaughtInASpace("Ірина", "Ірина Вербицька", attended: false);

        Assert.Empty((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);
    }

    [Fact]
    public async Task ATeacherTheStudentTookOffTheList_DoesNotComeBackThroughAttendance()
    {
        var teacher = TaughtInASpace("Ірина", "Ірина Вербицька");
        var edge = TeacherStudentEdge.Open(teacher, Student);
        edge.RevokeChannel();
        _edgeByTeacher[teacher.Value] = edge;

        Assert.Empty((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);
    }

    [Fact]
    public async Task OffTheRelease_NobodyIsListedThroughASpace()
    {
        TaughtInASpace("Ірина", "Ірина Вербицька");
        _release.IsEnabled(ReleaseFlags.FeedNextClass).Returns(false);

        Assert.Empty((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);
    }

    private StudentProfile StudentSharing(bool phone, bool email)
    {
        var profile = StudentProfile.Provision(Student, "Ніна");
        if (!phone) profile.SetContactShared(TeacherContactDisclosureKind.Phone, shared: false, Anchor);
        if (!email) profile.SetContactShared(TeacherContactDisclosureKind.Email, shared: false, Anchor);
        _profiles.FindByActorAsync(Student, Arg.Any<CancellationToken>()).Returns(profile);
        return profile;
    }

    private void Account(string? phone, string? email)
    {
        var account = FlowOSUser.CreatePlatformUser(AccountPhoneKey.TryCreate(phone ?? "+380671234567", out var key) ? key : throw new InvalidOperationException());
        account.Email = email;
        if (phone is null) account.PhoneNumber = null;
        _users.FindByIdAsync(Student.Value.ToString()).Returns(account);
    }

    // D52-V1: what a space is shown is the spaces' own switch over the account's contacts; off the release nothing is claimed.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSpaces_AreShownWhatTheirSwitchShares_AndNothingIsSaidOffTheRelease(bool released)
    {
        StudentSharing(phone: true, email: true);
        Account("+380501112233", "nina@example.com");
        _release.IsEnabled(ReleaseFlags.AccountSpaceContactSharing).Returns(released);

        var data = await Sut().GetAsync(Student, CancellationToken.None);

        Assert.Equal(released ? new SpacesSeeDto(Phone: true, Email: true) : null, data.SpacesSee);
    }

    [Fact]
    public async Task ANobodyWithNoTeachersAndNoSpace_HasTwoEmptyLists()
    {
        var view = await Sut().GetAsync(Student, CancellationToken.None);

        Assert.Empty(view.Teachers);
        Assert.Empty(view.Spaces);
    }

    [Fact]
    public async Task ATeacherWithAnOpenChannel_IsARow_WithTheirNameTheirFaceAndTheStudentsOwnContact()
    {
        StudentSharing(phone: true, email: true);
        Account("+380671234567", "nina@example.com");
        var teacher = Teacher("Марія Бондар");
        _faceRefs[teacher.Value] = "face-1";

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Equal(teacher, row.ActorId);
        Assert.Equal("Марія Бондар", row.DisplayName);
        Assert.Equal("/media/face-1", row.AvatarUrl);
        Assert.Equal("+380671234567", row.DisclosedPhone);
        Assert.Equal("nina@example.com", row.DisclosedEmail);
        Assert.True(row.PhoneVisible);
        Assert.True(row.EmailVisible);
    }

    [Fact]
    public async Task ARow_CarriesTheTeachersDisciplines_AndTheStudentsNextClassWithThem()
    {
        StudentSharing(phone: true, email: true);
        Account("+380671234567", "nina@example.com");
        var teacher = Teacher("Олена Коваль");
        _practitioners.GetOwnProfileAsync(teacher, Arg.Any<CancellationToken>()).Returns(
            new PractitionerProfileDto(Guid.NewGuid(), teacher.Value, "Олена Коваль", "slug", "Active", [new DisciplineDto("Хатха", "Movement", "wood"), new DisciplineDto("Віньяса", "Movement", "wood")], [], null, null, Anchor));
        _people.GetTeacherStudentNextClassAsync(teacher, Student, Anchor, Arg.Any<CancellationToken>()).Returns(new StudentNextClass(Anchor.AddDays(2), "Хатха"));

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Equal(["Хатха", "Віньяса"], row.Disciplines);
        Assert.Equal(Anchor.AddDays(2), row.NextClassUtc);
        Assert.Equal("Хатха", row.NextClassTitle);
    }

    [Fact]
    public async Task ATeacherWithNoClassBooked_HasNoNextClass()
    {
        StudentSharing(phone: true, email: true);
        Account("+380671234567", "nina@example.com");
        Teacher("Олена Коваль");

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Null(row.NextClassUtc);
        Assert.Null(row.NextClassTitle);
    }

    [Fact]
    public async Task TheCard_CountsTheClassesAttended_AndNamesTheLastOne()
    {
        var teacher = PlatformActorId.New();
        _acts.GetActSummaryAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns((12, (DateTimeOffset?)Anchor.AddDays(-6)));
        _plans.GetSoldToAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns([]);

        var card = await Sut().GetCardAsync(Student, teacher, CancellationToken.None);

        Assert.Equal(12, card.AttendedCount);
        Assert.Equal(Anchor.AddDays(-6), card.LastAttendedAt);
        Assert.Null(card.Abonement);
    }

    // #13728 — «Сторінка», «Запит» and «Поділитися» of the card go through the public page; a draft has none.
    [Theory]
    [InlineData(true, "taught")]
    [InlineData(false, null)]
    public async Task TheCard_NamesAPublicPageOnlyWhenThereIsOne(bool published, string? slug)
    {
        var teacher = PlatformActorId.New();
        Page(teacher, "Ірина Вербицька", published);
        _hidden.GetAsync(HidingLevels.Everywhere, Arg.Any<CancellationToken>()).Returns(Task.FromResult(new HiddenActorSet(true, [])));
        _acts.GetActSummaryAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns((0, (DateTimeOffset?)null));
        _plans.GetSoldToAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns([]);

        Assert.Equal(slug, (await Sut().GetCardAsync(Student, teacher, CancellationToken.None)).Slug);
    }

    [Fact]
    public async Task TheCard_ShowsTheAbonementRunningNow_NotAnEndedOneNorAnEmptyOne()
    {
        var teacher = PlatformActorId.New();
        _acts.GetActSummaryAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns((0, (DateTimeOffset?)null));
        _plans.GetSoldToAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns(
        [
            Sold("Закінчений", remaining: 4, until: Anchor.AddDays(-1)),
            Sold("Порожній", remaining: 0, until: Anchor.AddDays(30)),
            Sold("Дві з восьми", remaining: 3, until: Anchor.AddDays(36)),
        ]);

        var card = await Sut().GetCardAsync(Student, teacher, CancellationToken.None);

        var abonement = Assert.IsType<MyTeacherAbonementDto>(card.Abonement);
        Assert.Equal("Дві з восьми", abonement.PlanName);
        Assert.Equal(3, abonement.RemainingVisits);
    }

    [Fact]
    public async Task TheCard_ShowsAnUnlimitedAbonement_EvenWithNoVisitsCounted()
    {
        var teacher = PlatformActorId.New();
        _acts.GetActSummaryAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns((0, (DateTimeOffset?)null));
        _plans.GetSoldToAsync(teacher, Student, Arg.Any<CancellationToken>()).Returns([Sold("Безліміт", remaining: 0, until: Anchor.AddDays(10), unlimited: true)]);

        var card = await Sut().GetCardAsync(Student, teacher, CancellationToken.None);

        Assert.True(Assert.IsType<MyTeacherAbonementDto>(card.Abonement).IsUnlimited);
    }

    private static FlowOS.Modules.Memberships.Application.Queries.TeacherMembershipDto Sold(string plan, int remaining, DateTimeOffset until, bool unlimited = false) =>
        new(Guid.NewGuid(), Student.Value, plan, remaining, unlimited, nameof(MembershipStatus.Active), Anchor.AddDays(-30), until, FlowOS.Modules.Memberships.Domain.ValueObjects.PlanScope.Group);

    [Fact]
    public async Task AChannelTheStudentDoesNotShare_HasNoValueAndIsNotVisible()
    {
        StudentSharing(phone: false, email: true);
        Account("+380671234567", "nina@example.com");
        Teacher("Марія Бондар");

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Null(row.DisclosedPhone);
        Assert.False(row.PhoneVisible);
        Assert.Equal("nina@example.com", row.DisclosedEmail);
        Assert.True(row.EmailVisible);
    }

    [Fact]
    public async Task AnOverrideThatSwitchesAChannelOffForOneTeacher_NarrowsItThere_AndNowhereElse()
    {
        StudentSharing(phone: true, email: true);
        Account("+380671234567", "nina@example.com");
        var narrowed = Teacher("Марія Бондар");
        var open = Teacher("Олена Коваль");
        _edgeByTeacher[narrowed.Value].SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, show: false, Anchor);

        var teachers = (await Sut().GetAsync(Student, CancellationToken.None)).Teachers;

        var narrowedRow = teachers.Single(t => t.ActorId == narrowed);
        var openRow = teachers.Single(t => t.ActorId == open);
        Assert.False(narrowedRow.PhoneVisible);
        Assert.Equal("+380671234567", narrowedRow.DisclosedPhone);
        Assert.True(narrowedRow.EmailVisible);
        Assert.True(openRow.PhoneVisible);
    }

    [Fact]
    public async Task AChannelTheAccountHasNoValueFor_IsNeverVisible_EvenWhenSharedAndNotOverridden()
    {
        StudentSharing(phone: true, email: true);
        Account(phone: null, email: null);
        Teacher("Марія Бондар");

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Null(row.DisclosedPhone);
        Assert.Null(row.DisclosedEmail);
        Assert.False(row.PhoneVisible);
        Assert.False(row.EmailVisible);
    }

    [Fact]
    public async Task ATeacherListedTwice_IsOneRow_AndOneWithNoProfileHasNoName()
    {
        StudentSharing(phone: true, email: true);
        Account("+380671234567", "nina@example.com");
        var teacher = Teacher(name: null);
        _teachers.Add(teacher);

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Equal(string.Empty, row.DisplayName);
        Assert.Null(row.AvatarUrl);
    }

    [Fact]
    public async Task ATeacherWhoseEdgeIsNoLongerOpen_IsStillARowButSeesNothing()
    {
        StudentSharing(phone: true, email: true);
        Account("+380671234567", "nina@example.com");
        var teacher = Teacher("Марія Бондар", openEdge: false);

        var row = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Teachers);

        Assert.Equal(teacher, row.ActorId);
        Assert.False(row.PhoneVisible);
        Assert.False(row.EmailVisible);
    }

    [Fact]
    public async Task ASpace_IsListedWhereACrmClientIsLinkedToThePerson_OncePerTenant_AndNotWhenItCannotBeRead()
    {
        var studioA = TenantId.New();
        var studioB = TenantId.New();
        var gone = TenantId.New();
        _linked.Add(Client.Create(studioB, "Ніна", "Клієнт", "nina@example.com", gdprConsentGiven: true));
        _linked.Add(Client.Create(studioA, "Ніна", "Клієнт", "nina@example.com", gdprConsentGiven: true));
        _linked.Add(Client.Create(studioA, "Ніна", "Клієнт", "nina2@example.com", gdprConsentGiven: true));
        _linked.Add(Client.Create(gone, "Ніна", "Клієнт", "nina@example.com", gdprConsentGiven: true));
        _tenants.FindAsync(studioA, Arg.Any<CancellationToken>()).Returns(Tenant.Create(studioA, "Простір А", "prostir-a"));
        _tenants.FindAsync(studioB, Arg.Any<CancellationToken>()).Returns(Tenant.Create(studioB, "Простір Б", "prostir-b"));
        _tenants.FindAsync(gone, Arg.Any<CancellationToken>()).Returns((Tenant?)null);

        var spaces = (await Sut().GetAsync(Student, CancellationToken.None)).Spaces;

        // #11449 — the clients were added B first: the order is the client's own, by name, not the repository's (the old assertion sorted the
        // result itself and so could not see that nothing did).
        Assert.Equal(["Простір А", "Простір Б"], spaces.Select(s => s.Name));
        await _tenants.Received(1).FindAsync(studioA, Arg.Any<CancellationToken>());
    }

    // #13605 (board DeskMyTeachers, «Де»): the district the space names while it is on its city's list, else the city.
    [Theory]
    [InlineData("podil", "Поділ")]
    [InlineData(null, "Київ")]
    public async Task ASpace_SaysItsDistrict_ElseItsCity(string? district, string expected)
    {
        var studio = TenantId.New();
        var tenant = Tenant.Create(studio, "Простір А", "prostir-a");
        tenant.ChangeAddress("owner", null, "Київ", null, null, Anchor);
        tenant.ChangeDistrict("owner", district, Anchor);
        tenant.SetLogo("logo.abc");
        _tenants.FindAsync(studio, Arg.Any<CancellationToken>()).Returns(tenant);
        _linked.Add(Client.Create(studio, "Ніна", "Клієнт", "nina@example.com", gdprConsentGiven: true));
        _cities.TryResolveLocality("Київ", out Arg.Any<City>()).Returns(call =>
        {
            call[1] = new City("kyiv", "Київ", "у Києві", []) { Districts = [new District("podil", "Поділ", "на Подолі")] };
            return true;
        });
        var culture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("uk");

        try
        {
            var space = Assert.Single((await Sut().GetAsync(Student, CancellationToken.None)).Spaces);
            Assert.Equal(expected, space.Place);
            Assert.Equal("logo.abc", space.LogoRef);
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    [Fact]
    public async Task TheTeachers_ReadByName_WhateverOrderTheEdgesCameIn_ANamelessTeacherLast()
    {
        StudentSharing(phone: true, email: true);
        Account("+380671234567", "nina@example.com");
        Teacher("Ярослав Мудрий");
        Teacher(null);
        Teacher("олена Яр");
        Teacher("Анна Бондар");

        var teachers = (await Sut().GetAsync(Student, CancellationToken.None)).Teachers;

        Assert.Equal(["Анна Бондар", "олена Яр", "Ярослав Мудрий", string.Empty], teachers.Select(t => t.DisplayName));
    }
}
