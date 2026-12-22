// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.People;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// D52-E10 (#9904) — the leader of a class in a space they do not host adds people from their OWN list or by phone. The cases that matter are the
// refusals: the server decides who the caller is (the hidden control is not the gate), and a refusal always carries a reason.
public sealed class LeaderAddClientTests
{
    private const string Phone = "+380671234567";

    [Fact]
    public async Task ASomeoneWhoDoesNotLeadTheClass_IsRefused_AndNothingIsBooked()
    {
        var h = new Harness();

        var result = await h.Client.AddStudentsAsync(h.SlotId, PlatformActorId.New(), [h.Olena.Value], CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, result.RefusalCode);
        await h.AssertNothingBookedAsync();
    }

    [Fact]
    public async Task ASomeoneWhoDoesNotLeadTheClass_GetsNoOptions_AndNeverLearnsOfTheSpacesPeople()
    {
        var h = new Harness();

        var options = await h.Client.GetOptionsAsync(h.SlotId, PlatformActorId.New(), null, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, options.RefusalCode);
        Assert.Empty(options.StudentList);
        await h.People.DidNotReceive().GetTeacherPeopleAsync(Arg.Any<PlatformActorId>(), Arg.Any<PeopleQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ThePhoneDoor_IsRefusedToANonLeader_BeforeAnyClientIsCreated()
    {
        var h = new Harness();

        var result = await h.Client.AddByPhoneAsync(h.SlotId, PlatformActorId.New(), "Марта", Phone, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, result.RefusalCode);
        await h.Clients.DidNotReceive().AddAsync(Arg.Any<Client>(), Arg.Any<CancellationToken>());
        await h.AssertNothingBookedAsync();
    }

    [Fact]
    public async Task AClassThatHasStarted_GivesTheLeaderAReason()
    {
        var h = new Harness(startsIn: TimeSpan.FromMinutes(-5));

        var refusal = await h.Client.GetRefusalAsync(h.SlotId, h.Leader, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.ClassStarted, refusal);
    }

    [Fact]
    public async Task AFullClass_GivesTheLeaderAReason_NotAnEmptySheet()
    {
        var h = new Harness(booked: 10);

        var options = await h.Client.GetOptionsAsync(h.SlotId, h.Leader, null, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.Booking.ClassIsFull, options.RefusalCode);
    }

    // #11698 — a class a practitioner owns in a rented hall is theirs: every question goes to the own-class door, under their own id, and the studio's client base is not touched.
    [Fact]
    public async Task TheOwnerOfAClassInARentedHall_IsAnsweredByTheOwnClassDoor()
    {
        var h = new Harness(ownedByPractitioner: true);
        h.OwnDoor.GetRefusalAsync(h.SlotId, h.Leader, Arg.Any<CancellationToken>()).Returns(DomainErrorCodes.Booking.ClassIsFull);

        var refusal = await h.Client.GetRefusalAsync(h.SlotId, h.Leader, CancellationToken.None);
        var byPhone = await h.Client.AddByPhoneAsync(h.SlotId, h.Leader, "Марта", Phone, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.Booking.ClassIsFull, refusal);
        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, byPhone.RefusalCode);
        await h.AssertNothingBookedAsync();
        await h.Clients.DidNotReceive().AddAsync(Arg.Any<Client>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnotherPersonsClassOfThePractitionersRoute_IsNotThisDoor()
    {
        var h = new Harness(ownedByPractitioner: true);

        var refusal = await h.Client.GetRefusalAsync(h.SlotId, PlatformActorId.New(), CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, refusal);
        await h.OwnDoor.DidNotReceive().GetRefusalAsync(Arg.Any<Guid>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheLeader_SeesOnlyTheirOwnPeople_WithTheAlreadyBookedMarked_AndTheSpaceName()
    {
        var h = new Harness(alreadyBooked: true);

        var options = await h.Client.GetOptionsAsync(h.SlotId, h.Leader, null, CancellationToken.None);

        Assert.Null(options.RefusalCode);
        Assert.Equal("Простір Дихання", options.SpaceName);
        Assert.Equal(3, options.SeatsLeft);
        Assert.Equal(["Анна Мороз", "Дарина Савчук", "Олена Коваль"], options.StudentList.Select(s => s.Name));
        Assert.True(options.StudentList.Single(s => s.Name == "Анна Мороз").AlreadyBooked);
        Assert.False(options.StudentList.Single(s => s.Name == "Олена Коваль").AlreadyBooked);
        // The space's own client base is never read to build the list.
        await h.Clients.DidNotReceive().SearchAsync(Arg.Any<TenantId>(), Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheSearch_FiltersByName_WithinTheLeadersOwnList()
    {
        var h = new Harness();

        var options = await h.Client.GetOptionsAsync(h.SlotId, h.Leader, "олен", CancellationToken.None);

        Assert.Equal(["Олена Коваль"], options.StudentList.Select(s => s.Name));
    }

    [Fact]
    public async Task AddingOwnStudents_BooksEachIntoTheClassesSpace_ThroughTheOrdinaryBookingDoor()
    {
        var h = new Harness();

        var result = await h.Client.AddStudentsAsync(h.SlotId, h.Leader, [h.Olena.Value, h.Daryna.Value], CancellationToken.None);

        Assert.Null(result.RefusalCode);
        Assert.Equal(2, result.AddedCount);
        await h.Bookings.Received(2).CreateBookingAsync(h.Tenant, Arg.Any<Guid>(), h.SlotId, 10, Arg.Any<CancellationToken>());
        // The person becomes a client OF THE SPACE, tagged as a booking arrival.
        await h.Clients.Received(2).AddAsync(Arg.Is<Client>(c => c.TenantId == h.Tenant), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APersonOutsideTheLeadersList_IsRefused_ByTheServer_EvenIfTheControlSentThem()
    {
        var h = new Harness();
        var stranger = PlatformActorId.New();

        var result = await h.Client.AddStudentsAsync(h.SlotId, h.Leader, [stranger.Value], CancellationToken.None);

        var line = Assert.Single(result.Lines);
        Assert.False(line.Added);
        Assert.Equal(DomainErrorCodes.LeaderAdd.StudentNotInList, line.ErrorCode);
        await h.AssertNothingBookedAsync();
    }

    [Fact]
    public async Task AnAlreadyBookedStudent_IsNotBookedTwice_AndSaysWhy()
    {
        var h = new Harness(alreadyBooked: true);

        var result = await h.Client.AddStudentsAsync(h.SlotId, h.Leader, [h.Anna.Value], CancellationToken.None);

        var line = Assert.Single(result.Lines);
        Assert.True(line.AlreadyBooked);
        Assert.False(line.Added);
        await h.AssertNothingBookedAsync();
    }

    [Fact]
    public async Task ABookingTheDomainRefuses_ComesBackAsAReasonOnItsLine_AndTheRestStillGo()
    {
        var h = new Harness();
        h.Bookings.CreateBookingAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException(DomainErrorCodes.Booking.ClassIsFull), _ => Task.FromResult<BookingDto>(null!));

        var result = await h.Client.AddStudentsAsync(h.SlotId, h.Leader, [h.Olena.Value, h.Daryna.Value], CancellationToken.None);

        Assert.Equal(DomainErrorCodes.Booking.ClassIsFull, result.Lines[0].ErrorCode);
        Assert.True(result.Lines[1].Added);
    }

    // #13334 — the person who asked for the session is the one the leader may add without having them in their own list: the request names them.
    [Fact]
    public async Task ThePersonWhoAskedForTheSession_IsBooked_ThroughTheStudiosDoor_WithoutBeingInTheLeadersList()
    {
        var h = new Harness();
        var asker = PlatformActorId.New();
        var request = h.AddRequest(student: asker, practitioner: h.Leader);

        var line = await h.Client.AddRequesterAsync(h.SlotId, h.Leader, request.Value, asker, CancellationToken.None);

        Assert.True(line.Added);
        await h.Bookings.Received(1).CreateBookingAsync(h.Tenant, Arg.Any<Guid>(), h.SlotId, 10, Arg.Any<CancellationToken>());
        await h.Clients.Received(1).AddAsync(Arg.Is<Client>(c => c.TenantId == h.Tenant), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARequestOfAnotherTeacher_BooksNobody()
    {
        var h = new Harness();
        var asker = PlatformActorId.New();
        var request = h.AddRequest(student: asker, practitioner: PlatformActorId.New());

        var line = await h.Client.AddRequesterAsync(h.SlotId, h.Leader, request.Value, asker, CancellationToken.None);

        Assert.False(line.Added);
        Assert.Equal(DomainErrorCodes.LeaderAdd.StudentNotInList, line.ErrorCode);
        await h.AssertNothingBookedAsync();
    }

    [Fact]
    public async Task APersonTheRequestDoesNotName_IsNotBooked_EvenWithTheLeadersOwnRequest()
    {
        var h = new Harness();
        var request = h.AddRequest(student: PlatformActorId.New(), practitioner: h.Leader);

        var line = await h.Client.AddRequesterAsync(h.SlotId, h.Leader, request.Value, h.Olena, CancellationToken.None);

        Assert.False(line.Added);
        Assert.Equal(DomainErrorCodes.LeaderAdd.StudentNotInList, line.ErrorCode);
        await h.AssertNothingBookedAsync();
    }

    [Fact]
    public async Task TheRequester_IsRefusedToANonLeader()
    {
        var h = new Harness();
        var asker = PlatformActorId.New();
        var request = h.AddRequest(student: asker, practitioner: PlatformActorId.New());

        var line = await h.Client.AddRequesterAsync(h.SlotId, PlatformActorId.New(), request.Value, asker, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NotLeader, line.ErrorCode);
        await h.AssertNothingBookedAsync();
    }

    [Fact]
    public async Task NothingChosen_IsARefusal_NotASilentSuccess()
    {
        var h = new Harness();

        var result = await h.Client.AddStudentsAsync(h.SlotId, h.Leader, [], CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.NothingChosen, result.RefusalCode);
    }

    [Fact]
    public async Task ByPhone_ANewPerson_BecomesAClientOfTheSpace_AndIsBooked()
    {
        var h = new Harness();

        var result = await h.Client.AddByPhoneAsync(h.SlotId, h.Leader, "Марта Іванюк", Phone, CancellationToken.None);

        Assert.Equal(1, result.AddedCount);
        await h.Clients.Received(1).AddAsync(
            Arg.Is<Client>(c => c.TenantId == h.Tenant && c.FirstName == "Марта" && c.LastName == "Іванюк" && c.Origin == ClientOrigin.ConductorPhone),
            Arg.Any<CancellationToken>());
        await h.Bookings.Received(1).CreateBookingAsync(h.Tenant, Arg.Any<Guid>(), h.SlotId, 10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ByPhone_ANumberTheSpaceAlreadyKnows_IsFoundNotDuplicated()
    {
        var h = new Harness();
        var known = Client.Create(h.Tenant, "Марта", "Іванюк", phone: Phone, gdprConsentGiven: true);
        h.Clients.FindByPhoneAsync(h.Tenant, Phone, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>([known]));

        var result = await h.Client.AddByPhoneAsync(h.SlotId, h.Leader, "Марта", Phone, CancellationToken.None);

        Assert.Equal(1, result.AddedCount);
        await h.Clients.DidNotReceive().AddAsync(Arg.Any<Client>(), Arg.Any<CancellationToken>());
        await h.Bookings.Received(1).CreateBookingAsync(h.Tenant, known.Id.Value, h.SlotId, 10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ByPhone_SeveralClientsOnOneNumber_IsRefusedWithAReason_NotGuessed()
    {
        var h = new Harness();
        h.Clients.FindByPhoneAsync(h.Tenant, Phone, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>([
            Client.Create(h.Tenant, "А", "Б", phone: Phone, gdprConsentGiven: true), Client.Create(h.Tenant, "В", "Г", phone: Phone, gdprConsentGiven: true)]));

        var result = await h.Client.AddByPhoneAsync(h.SlotId, h.Leader, "Марта", Phone, CancellationToken.None);

        Assert.Equal(DomainErrorCodes.LeaderAdd.PhoneAmbiguous, result.RefusalCode);
        await h.AssertNothingBookedAsync();
    }

    [Theory]
    [InlineData("", Phone, DomainErrorCodes.LeaderAdd.NameRequired)]
    [InlineData("Марта", "12", DomainErrorCodes.LeaderAdd.PhoneInvalid)]
    [InlineData("Марта", "", DomainErrorCodes.LeaderAdd.PhoneInvalid)]
    public async Task ByPhone_AMissingNameOrBadNumber_IsRefusedWithAReason(string name, string phone, string expected)
    {
        var h = new Harness();

        var result = await h.Client.AddByPhoneAsync(h.SlotId, h.Leader, name, phone, CancellationToken.None);

        Assert.Equal(expected, result.RefusalCode);
        await h.AssertNothingBookedAsync();
    }

    [Fact]
    public async Task ByPhone_IsRateLimited_PerNumber()
    {
        var h = new Harness(perPhone: 1);

        var first = await h.Client.AddByPhoneAsync(h.SlotId, h.Leader, "Марта", Phone, CancellationToken.None);
        var second = await h.Client.AddByPhoneAsync(h.SlotId, h.Leader, "Марта", Phone, CancellationToken.None);

        Assert.Null(first.RefusalCode);
        Assert.Equal(DomainErrorCodes.LeaderAdd.RateLimited, second.RefusalCode);
    }

    private sealed class Harness
    {
        public TenantId Tenant { get; } = TenantId.New();
        public Guid SlotId { get; }
        public PlatformActorId Leader { get; } = PlatformActorId.New();
        public PlatformActorId Olena { get; } = PlatformActorId.New();
        public PlatformActorId Daryna { get; } = PlatformActorId.New();
        public PlatformActorId Anna { get; } = PlatformActorId.New();
        public IBookingAdminClient Bookings { get; } = Substitute.For<IBookingAdminClient>();
        public IClientRepository Clients { get; } = Substitute.For<IClientRepository>();
        public IPeopleClient People { get; } = Substitute.For<IPeopleClient>();
        public IOwnClassAddClient OwnDoor { get; } = Substitute.For<IOwnClassAddClient>();
        public ISessionInterestRequestRepository Requests { get; } = Substitute.For<ISessionInterestRequestRepository>();

        public SessionInterestRequestId AddRequest(PlatformActorId student, PlatformActorId practitioner)
        {
            var request = SessionInterestRequest.Request(
                student, practitioner, new RequestedWindow(TimeProvider.System.GetUtcNow().AddDays(2)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)),
                SessionInterestRequest.DefaultFormat, null, null, TimeProvider.System.GetUtcNow());
            Requests.FindAsync(request.Id, Arg.Any<CancellationToken>()).Returns(request);
            return request.Id;
        }
        public LeaderAddClient Client { get; }

        public Harness(TimeSpan? startsIn = null, int booked = 0, bool alreadyBooked = false, bool ownedByPractitioner = false, int perPhone = 100)
        {
            var clock = new FixedClock(new DateTimeOffset(2026, 11, 10, 9, 0, 0, TimeSpan.Zero));
            var start = clock.GetUtcNow() + (startsIn ?? TimeSpan.FromHours(3));
            var instructor = StudioInstructor.Create(Tenant, "Ведуча");
            instructor.LinkActor(Leader);
            var slot = ScheduleSlot.CreateHistoricalFixture(
                Tenant, "Вечірня віньяса", new TimeRange(start, start.AddHours(1)), 10, "Vinyasa", HallId.New(), instructorId: instructor.Id,
                ownedBy: ownedByPractitioner ? SlotOwner.Practitioner(Leader) : null);
            slot.OpenBooking(nowUtc: clock.GetUtcNow());
            SlotId = slot.Id.Value;

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns((IReadOnlyList<StudioInstructor>)[instructor]);

            Bookings.GetSlotAvailabilityAsync(Tenant, SlotId, Arg.Any<CancellationToken>())
                .Returns(new ClassAvailabilityDto(SlotId, start, start.AddHours(1), 10, booked == 0 ? 7 : booked, true, true));
            Bookings.CreateBookingAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<BookingDto>(null!));

            var annaClient = Client_.Linked(Tenant, Anna);
            Clients.FindByLinkedActorAsync(Tenant, Anna, Arg.Any<CancellationToken>()).Returns(annaClient);
            Clients.GetByIdsAsync(Tenant, Arg.Any<IReadOnlyCollection<CrmClientId>>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<Client>>([annaClient]));
            Clients.FindByPhoneAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>([]));
            Clients.AddAsync(Arg.Any<Client>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

            Bookings.GetSlotBookingsAsync(Tenant, SlotId, Arg.Any<CancellationToken>()).Returns(alreadyBooked
                ? [new BookingDto(Guid.NewGuid(), BookingSubjectKind.Client, annaClient.Id.Value, SlotId, "Confirmed", clock.GetUtcNow(), clock.GetUtcNow(), null, null, null, null, null, false)]
                : (IReadOnlyList<BookingDto>)[]);

            People.GetTeacherPeopleAsync(Leader, Arg.Any<PeopleQuery>(), Arg.Any<CancellationToken>()).Returns(new PeoplePageDto(
                [Row(Olena, "Олена Коваль"), Row(Daryna, "Дарина Савчук"), Row(Anna, "Анна Мороз")], 3, new PeopleCountsDto(3, 3, 0, 0, 0)));

            var linked = Substitute.For<ILinkedClientCommandLookup>();
            linked.ForAsync(Tenant, Arg.Any<PlatformActorId>(), Arg.Any<ClientOrigin>(), Arg.Any<CancellationToken>())
                .Returns(call => new ResolveOrCreateLinkedClientCommand(Tenant, call.ArgAt<PlatformActorId>(1), null, "Учень", "+380509998877", ClientOrigin.Booking));

            var tenants = Substitute.For<ITenantRepository>();
            tenants.FindAsync(Tenant, Arg.Any<CancellationToken>()).Returns(Tenant_.Named(Tenant, "Простір Дихання"));

            var services = new ServiceCollection()
                .AddSingleton(slots)
                .AddSingleton(instructors)
                .AddSingleton(Substitute.For<IHallRepository>())
                .AddScoped<GetEventDetailHandler>()
                .AddScoped<IsActorSlotInstructorHandler>()
                .AddSingleton(Clients)
                .AddScoped<CreateClientHandler>()
                .AddScoped<ResolveOrCreateLinkedClientHandler>()
                .AddSingleton(linked)
                .AddSingleton(People)
                .AddSingleton(tenants)
                .AddSingleton(Requests)
                .BuildServiceProvider();

            var limiter = new ConductorPhoneAddRateLimiter(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:ConductorPhoneAdd:PerPhonePermitLimit"] = perPhone.ToString(),
            }).Build());

            Client = new LeaderAddClient(
                services.GetRequiredService<IServiceScopeFactory>(), OwnDoor, Bookings, limiter, clock, NullLogger<LeaderAddClient>.Instance);
        }

        public async Task AssertNothingBookedAsync()
            => await Bookings.DidNotReceive().CreateBookingAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>());

        private static PersonRowDto Row(PlatformActorId actor, string name) => new(
            actor, name, null, PersonRelation.Client | PersonRelation.Student, false, false, false, new DateTimeOffset(2026, 8, 10, 9, 0, 0, TimeSpan.Zero), null, 4, []);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static class Client_
    {
        public static Client Linked(TenantId tenant, PlatformActorId actor) => Client.CreateLinked(tenant, actor, null, "Анна Мороз", "+380501112233", ClientOrigin.Booking);
    }

    private static class Tenant_
    {
        public static Tenant Named(TenantId id, string name) => Tenant.Create(id, name, "prostir-dykhannia");
    }
}
