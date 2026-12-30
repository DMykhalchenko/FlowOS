// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.CRM;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #8286 layer 7b — the three rows the student card draws beside «Абонемент» and «Відвідування». Each is one module's read joined by the client, and each is
// ABSENT (null) when the person has nothing for it: no zero, no placeholder.
public sealed class ClientCardFactsClientTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    // «Наступне»: the soonest class AFTER NOW; a class that already started and a cancelled one are not «next».
    [Fact]
    public async Task Next_IsTheSoonestClassAhead_WithItsHall()
    {
        var client = Client(null);
        var hall = Guid.NewGuid();
        var past = Slot(Now.AddDays(-1));
        var later = Slot(Now.AddDays(5));
        var soonest = Slot(Now.AddDays(2), hall);
        var cancelled = Slot(Now.AddHours(1));
        cancelled.Cancel("host", Now);

        var facts = await Reader(client, bookedSlots: [past, later, soonest, cancelled], halls: new() { [hall] = "Камерний зал" })
            .GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.Equal(soonest.ScheduledRange.StartUtc, facts.Next!.StartUtc);
        Assert.Equal(soonest.Id.Value, facts.Next.SlotId);
        Assert.Equal("Камерний зал", facts.Next.HallName);
    }

    [Fact]
    public async Task Next_IsAbsent_WhenThereIsNoBookingAhead()
    {
        var client = Client(null);

        var facts = await Reader(client, bookedSlots: [Slot(Now.AddDays(-3))]).GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.Null(facts.Next);
    }

    // «Оплати»: money RECEIVED in THIS studio. A refund, a pending row and another studio's payment are not it; the person's account rows are read too (#4638).
    [Fact]
    public async Task LastPayment_IsTheLatestReceived_OfThisStudio_UnderEitherIdentity()
    {
        var actor = PlatformActorId.New();
        var client = Client(actor);
        var older = Accepted(Tenant, PaymentClientId.ForCrmClient(client.Id), 80_000, Now.AddDays(-30));
        var latest = Accepted(Tenant, PaymentClientId.ForPlatformActor(actor), 120_000, Now.AddDays(-4));
        var elsewhere = Accepted(TenantId.New(), PaymentClientId.ForPlatformActor(actor), 999_000, Now.AddDays(-1));
        var pending = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(client.Id), "p-pending", 50_000, "x");

        var facts = await Reader(client, crmPayments: [older, pending], actorPayments: [latest, elsewhere])
            .GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.Equal(120_000, facts.LastPayment!.Kopecks);
        Assert.Equal(Now.AddDays(-4), facts.LastPayment.AtUtc);
    }

    [Fact]
    public async Task LastPayment_IsAbsent_WhenNothingWasReceived()
    {
        var client = Client(null);
        var pending = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(client.Id), "p-pending", 50_000, "x");

        var facts = await Reader(client, crmPayments: [pending]).GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.Null(facts.LastPayment);
    }

    // «Навчання»: the step the person is ON (completed + 1); hidden for a person with no account (D25-K6); a withdrawn plan is not «Навчання».
    [Fact]
    public async Task Learning_NamesThePlanAndTheStepTheyAreOn()
    {
        var client = Client(PlatformActorId.New());
        var path = Path(steps: 6);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(client.Id), Now.AddDays(-20));
        foreach (var step in path.Steps.Take(3))
            enrollment.MarkStepComplete(step.Id, Now.AddDays(-10));

        var facts = await Reader(client, path: path, enrollments: [enrollment]).GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.Equal("Основи віньяси", facts.Learning!.PlanTitle);
        Assert.Equal(path.Id.Value, facts.Learning.PlanId);
        Assert.Equal(4, facts.Learning.Step);
        Assert.Equal(6, facts.Learning.Total);
        Assert.False(facts.Learning.IsCompleted);
    }

    [Fact]
    public async Task Learning_IsAbsent_ForAPersonWithNoAccount()
    {
        var client = Client(null);
        var path = Path(steps: 2);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(client.Id), Now.AddDays(-20));

        var facts = await Reader(client, path: path, enrollments: [enrollment]).GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.Null(facts.Learning);
    }

    [Fact]
    public async Task Learning_IsAbsent_ForAWithdrawnEnrolment()
    {
        var client = Client(PlatformActorId.New());
        var path = Path(steps: 2);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(client.Id), Now.AddDays(-20));
        enrollment.Withdraw(Now.AddDays(-5));

        var facts = await Reader(client, path: path, enrollments: [enrollment]).GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.Null(facts.Learning);
    }

    // A read that throws leaves its OWN row off the card; the others stand.
    [Fact]
    public async Task AFailingRead_DropsItsRowOnly()
    {
        var client = Client(null);
        var reader = Reader(client, crmPayments: [Accepted(Tenant, PaymentClientId.ForCrmClient(client.Id), 45_000, Now.AddDays(-2))], bookingsThrow: true);

        var facts = await reader.GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.Null(facts.Next);
        Assert.Equal(45_000, facts.LastPayment!.Kopecks);
    }

    // The head's contact status (D25-S1, DEC-153): «телефон розкрито» needs the viewer's OPEN edge, the student sharing the phone, and a phone on the account.
    [Fact]
    public async Task PhoneDisclosed_IsTrue_WhenTheViewerHoldsAnOpenEdge_TheStudentSharesAndHasAPhone()
    {
        var student = PlatformActorId.New();
        var viewer = PlatformActorId.New();
        var client = Client(student);

        var facts = await Reader(client, edge: TeacherStudentEdge.Open(viewer, student), profile: StudentProfile.Provision(student, "Анна"), accountPhone: "+380501112233")
            .GetAsync(Tenant, client, viewer, CancellationToken.None);

        Assert.True(facts.PhoneDisclosed);
    }

    [Fact]
    public async Task PhoneDisclosed_IsFalse_WhenTheViewerHasNoEdgeToThePerson()
    {
        var student = PlatformActorId.New();
        var client = Client(student);

        var facts = await Reader(client, profile: StudentProfile.Provision(student, "Анна"), accountPhone: "+380501112233")
            .GetAsync(Tenant, client, PlatformActorId.New(), CancellationToken.None);

        Assert.False(facts.PhoneDisclosed);
    }

    [Fact]
    public async Task PhoneDisclosed_IsFalse_WhenTheStudentStoppedSharingThePhone()
    {
        var student = PlatformActorId.New();
        var viewer = PlatformActorId.New();
        var client = Client(student);
        var profile = StudentProfile.Provision(student, "Анна");
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, Now);

        var facts = await Reader(client, edge: TeacherStudentEdge.Open(viewer, student), profile: profile, accountPhone: "+380501112233")
            .GetAsync(Tenant, client, viewer, CancellationToken.None);

        Assert.False(facts.PhoneDisclosed);
    }

    [Fact]
    public async Task PhoneDisclosed_IsFalse_WhenTheAccountHasNoPhone()
    {
        var student = PlatformActorId.New();
        var viewer = PlatformActorId.New();
        var client = Client(student);

        var facts = await Reader(client, edge: TeacherStudentEdge.Open(viewer, student), profile: StudentProfile.Provision(student, "Анна"), accountPhone: null)
            .GetAsync(Tenant, client, viewer, CancellationToken.None);

        Assert.False(facts.PhoneDisclosed);
    }

    // #11044, DEC-032: the space sees the phone from its own record — the owner or an administrator has no teacher-student edge and needs none.
    [Fact]
    public async Task PhoneDisclosed_IsTrue_ForTheSpaceHost_WhenTheRecordHoldsAPhone_WithoutAnyTeacherEdge()
    {
        var student = PlatformActorId.New();
        var host = PlatformActorId.New();
        var client = Client(student, phone: "+380501112233");

        var facts = await Reader(client, hostViewer: host).GetAsync(Tenant, client, host, CancellationToken.None);

        Assert.True(facts.PhoneDisclosed);
    }

    [Fact]
    public async Task PhoneDisclosed_IsFalse_ForTheSpaceHost_WhenTheRecordHoldsNoPhone()
    {
        var student = PlatformActorId.New();
        var host = PlatformActorId.New();
        var client = Client(student);

        var facts = await Reader(client, profile: StudentProfile.Provision(student, "Анна"), accountPhone: "+380501112233", hostViewer: host)
            .GetAsync(Tenant, client, host, CancellationToken.None);

        Assert.False(facts.PhoneDisclosed);
    }

    // D52-V1 (#11042, flag on): a space reads what the student shares with spaces; the number it typed itself stays its own.
    [Fact]
    public async Task SpaceSharingOn_TheHostSeesTheAccountsPhone_WhenTheStudentSharesIt_EvenWithNoPhoneOnTheRecord()
    {
        var student = PlatformActorId.New();
        var host = PlatformActorId.New();
        var client = Client(student);

        var facts = await Reader(client, profile: StudentProfile.Provision(student, "Анна"), accountPhone: "+380501112233", hostViewer: host, spaceSharing: true)
            .GetAsync(Tenant, client, host, CancellationToken.None);

        Assert.True(facts.PhoneDisclosed);
    }

    [Fact]
    public async Task SpaceSharingOn_AStudentWhoSwitchedTheShareOff_TakesAwayThePhoneCopiedFromTheAccount()
    {
        var student = PlatformActorId.New();
        var host = PlatformActorId.New();
        var client = Client(student, phone: "+380501112233") with { PhoneFromAccount = true };
        var profile = StudentProfile.Provision(student, "Анна");
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, Now, withSpaces: true);

        var facts = await Reader(client, profile: profile, accountPhone: "+380501112233", hostViewer: host, spaceSharing: true)
            .GetAsync(Tenant, client, host, CancellationToken.None);

        Assert.False(facts.PhoneDisclosed);
    }

    [Fact]
    public async Task SpaceSharingOn_AStudentWhoSwitchedTheShareOff_DoesNotTakeAwayANumberTheSpaceTypedItself()
    {
        var student = PlatformActorId.New();
        var host = PlatformActorId.New();
        var client = Client(student, phone: "+380501112233");
        var profile = StudentProfile.Provision(student, "Анна");
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, Now, withSpaces: true);

        var facts = await Reader(client, profile: profile, accountPhone: null, hostViewer: host, spaceSharing: true)
            .GetAsync(Tenant, client, host, CancellationToken.None);

        Assert.True(facts.PhoneDisclosed);
    }

    [Fact]
    public async Task SpaceSharingOn_ASwitchedOffShare_IsNotReadByAViewerWhoIsNotTheSpaceHost()
    {
        var student = PlatformActorId.New();
        var stranger = PlatformActorId.New();
        var client = Client(student, phone: "+380501112233");

        var facts = await Reader(client, profile: StudentProfile.Provision(student, "Анна"), accountPhone: "+380501112233", spaceSharing: true)
            .GetAsync(Tenant, client, stranger, CancellationToken.None);

        Assert.False(facts.PhoneDisclosed);
    }

    [Fact]
    public async Task SpaceSharingOff_TheSwitchAndTheAccountMeanNothingToTheSpace_TheRecordsPhoneDecides()
    {
        var student = PlatformActorId.New();
        var host = PlatformActorId.New();
        var client = Client(student, phone: "+380501112233") with { PhoneFromAccount = true };
        var profile = StudentProfile.Provision(student, "Анна");
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, false, Now, withSpaces: true);

        var facts = await Reader(client, profile: profile, accountPhone: "+380501112233", hostViewer: host, spaceSharing: false)
            .GetAsync(Tenant, client, host, CancellationToken.None);

        Assert.True(facts.PhoneDisclosed);
    }

    // The same student on a teacher's card: the record's phone is the space's, not the teacher's — without an open channel there is nothing to show.
    [Fact]
    public async Task PhoneDisclosed_IsFalse_ForATeacherWhoIsNotTheSpaceHost_WithoutAnOpenChannel()
    {
        var student = PlatformActorId.New();
        var client = Client(student, phone: "+380501112233");

        var facts = await Reader(client, profile: StudentProfile.Provision(student, "Анна"), accountPhone: "+380501112233")
            .GetAsync(Tenant, client, PlatformActorId.New(), CancellationToken.None);

        Assert.False(facts.PhoneDisclosed);
    }

    // A person with no account has no disclosure to speak of: no status at all, not «не розкрито».
    [Fact]
    public async Task PhoneDisclosed_IsAbsent_ForAPersonWithNoAccount()
    {
        var client = Client(null);

        var facts = await Reader(client).GetAsync(Tenant, client, PlatformActorId.New(), CancellationToken.None);

        Assert.Null(facts.PhoneDisclosed);
    }

    // A signed-out or actor-less viewer cannot hold an edge.
    [Fact]
    public async Task PhoneDisclosed_IsFalse_WhenThereIsNoViewer()
    {
        var client = Client(PlatformActorId.New());

        var facts = await Reader(client).GetAsync(Tenant, client, null, CancellationToken.None);

        Assert.False(facts.PhoneDisclosed);
    }

    private static ClientDto Client(PlatformActorId? linkedActor, string? phone = null) =>
        new(Guid.NewGuid(), "Анна", "Шевчук", null, phone, "Active", GdprConsentGiven: true, IsErased: false,
            LinkedActorId: linkedActor?.Value, RelationshipStartedAt: Now.AddDays(-90));

    private static ScheduleSlot Slot(DateTimeOffset start, Guid? hallId = null)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Tenant, "Mat Pilates", new TimeRange(start, start.AddHours(1)), 10, "Pilates", hallId: hallId is { } h ? new HallId(h) : null);
        slot.OpenBooking(silent: true);
        return slot;
    }

    private static Payment Accepted(TenantId tenant, PaymentClientId payer, long kopecks, DateTimeOffset at)
    {
        var payment = Payment.Create(tenant, OrderId.New(), payer, $"p-{Guid.NewGuid():N}", kopecks, "абонемент", SettlementKind.Cash);
        payment.Accept("cash", at);
        return payment;
    }

    private static LearningPath Path(int steps)
    {
        var path = LearningPath.Create(PlanOwner.Studio(Tenant), "vinyasa", "Основи віньяси", Now.AddDays(-60));
        for (var i = 0; i < steps; i++)
            path.AddStep($"Крок {i + 1}", null, isRequired: true, Now.AddDays(-60));
        path.Publish(Now.AddDays(-59));
        return path;
    }

    private static ClientCardFactsClient Reader(
        ClientDto client,
        IReadOnlyList<ScheduleSlot>? bookedSlots = null,
        Dictionary<Guid, string>? halls = null,
        IReadOnlyList<Payment>? crmPayments = null,
        IReadOnlyList<Payment>? actorPayments = null,
        LearningPath? path = null,
        IReadOnlyList<Enrollment>? enrollments = null,
        bool bookingsThrow = false,
        TeacherStudentEdge? edge = null,
        StudentProfile? profile = null,
        string? accountPhone = null,
        PlatformActorId? hostViewer = null,
        bool spaceSharing = false)
    {
        var bookings = Substitute.For<IBookingRepository>();
        var booked = bookedSlots ?? [];
        if (bookingsThrow)
            bookings.GetActiveSlotIdsByClientsAsync(Tenant, Arg.Any<IReadOnlyCollection<BookingClientId>>(), Arg.Any<CancellationToken>())
                .Returns<IReadOnlyDictionary<BookingClientId, IReadOnlyList<BookingSlotId>>>(_ => throw new InvalidOperationException("boom"));
        else
            bookings.GetActiveSlotIdsByClientsAsync(Tenant, Arg.Any<IReadOnlyCollection<BookingClientId>>(), Arg.Any<CancellationToken>())
                .Returns(booked.Count == 0
                    ? new Dictionary<BookingClientId, IReadOnlyList<BookingSlotId>>()
                    : new Dictionary<BookingClientId, IReadOnlyList<BookingSlotId>> { [new BookingClientId(client.Id)] = [.. booked.Select(s => new BookingSlotId(s.Id.Value))] });

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<ScheduleSlot>)[.. booked.Where(s => call.Arg<IReadOnlyCollection<ScheduleSlotId>>().Contains(s.Id))]);

        var hallNames = Substitute.For<IHallNameLookup>();
        hallNames.GetNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(halls ?? new Dictionary<Guid, string>());

        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByClientAsync(PaymentClientId.ForCrmClient(client.Id), Arg.Any<CancellationToken>()).Returns(crmPayments ?? []);
        if (client.LinkedActorId is { } actor)
            payments.GetByClientAsync(PaymentClientId.ForPlatformActor(new PlatformActorId(actor)), Arg.Any<CancellationToken>()).Returns(actorPayments ?? []);

        var enrollmentRepo = Substitute.For<IEnrollmentRepository>();
        enrollmentRepo.GetBySubjectAsync(PlanOwner.Studio(Tenant), EnrollmentSubject.OfClient(client.Id), Arg.Any<CancellationToken>()).Returns(enrollments ?? []);
        var pathRepo = Substitute.For<ILearningPathRepository>();
        pathRepo.FindAsync(Arg.Any<LearningPathId>(), PlanOwner.Studio(Tenant), Arg.Any<CancellationToken>()).Returns(path);

        var edges = Substitute.For<IEdgeRepository>();
        edges.FindTeacherEdgeAsync(Arg.Any<PlatformActorId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(edge);
        var profiles = Substitute.For<IStudentProfileRepository>();
        profiles.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(profile);
        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(Arg.Any<string>()).Returns(Account(accountPhone));

        var authority = Substitute.For<ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => hostViewer is { } host && call.ArgAt<PlatformActorId>(0) == host && call.ArgAt<TenantId>(1) == Tenant);

        var services = new ServiceCollection();
        services.AddSingleton(authority);
        services.AddSingleton(edges);
        services.AddSingleton(profiles);
        services.AddSingleton(users);
        services.AddScoped<GetStudentContactForTeacherHandler>();
        services.AddScoped<GetStudentContactForSpaceHandler>();
        services.AddSingleton(bookings);
        services.AddSingleton(slots);
        services.AddSingleton(hallNames);
        services.AddSingleton(payments);
        services.AddSingleton(enrollmentRepo);
        services.AddSingleton(pathRepo);
        services.AddScoped<GetSlotsByIdsQueryHandler>();
        services.AddScoped<GetStudentEnrollmentsQueryHandler>();

        return new ClientCardFactsClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FixedTime(Now), spaceSharing ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.AccountSpaceContactSharing) : new OffReleaseFlagGate());
    }

    // An account's phone is a validated AccountPhoneKey; «no phone» is the same account after the number was released (#7378).
    private static FlowOSUser Account(string? phone)
    {
        Assert.True(AccountPhoneKey.TryCreate("+380501112233", out var key));
        var user = FlowOSUser.CreatePlatformUser(key);
        if (phone is null)
            user.ReleaseClaimedPhone(key);
        return user;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
