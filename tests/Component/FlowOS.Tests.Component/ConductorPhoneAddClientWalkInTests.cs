// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using CrmClient = FlowOS.Modules.CRM.Domain.Aggregates.Client;

namespace FlowOS.Tests.Component;

// #11443 (the hotspot «ConductorPhoneAddClient.AttachAsWalkInAsync», complexity 22, 0 % of it ran): after the start, a person whose code was
// confirmed is attached to the class as a walk-in (DEC-148 rule 1). The real client and the real handlers run over the REAL occurrence
// aggregate; only the stores and the attendance client are doubles. What matters as much as the attach: nothing is saved when it is
// refused, a re-add is not a second part, a booked person stays a booking, and a sealed class goes through the correction path.
public sealed class ConductorPhoneAddClientWalkInTests : IDisposable
{
    // Every instant is fixed and far from today, so the clock decides nothing here.
    private static readonly DateTimeOffset Start = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ConfirmedAt = Start.AddMinutes(12);

    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly PlatformActorId Person = PlatformActorId.New();

    private readonly Guid _slot = Guid.NewGuid();
    private readonly IAttendanceAdminClient _attendance = Substitute.For<IAttendanceAdminClient>();
    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly ITenantHostResolver _hosts = Substitute.For<ITenantHostResolver>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly ConductorPhoneAddRateLimiter _limiter = new(new ConfigurationBuilder().Build());
    private ActOccurrence? _occurrence;
    private int _saves;

    public ConductorPhoneAddClientWalkInTests()
    {
        _attendance.OpenOccurrenceForSlotAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(OpenOccurrenceResult.Opened(Guid.NewGuid())));
        _occurrences.FindBySlotAsync(Arg.Any<AttSlotId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(_occurrence));
        _occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(_occurrence));
        _occurrences.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _saves++;
            return Task.CompletedTask;
        });
    }

    public void Dispose() => _limiter.Dispose();

    private ActOccurrence Opened(PlatformActorId? host = null, PlatformActorId? conductor = null)
    {
        var occurrence = ActOccurrence.Open(
            Studio, new AttSlotId(_slot), TrustSubjectRef.From(host ?? PlatformActorId.New()), Start.AddHours(1),
            conductor: conductor is { } who ? TrustSubjectRef.From(who) : null);
        occurrence.ClearDomainEvents();
        return _occurrence = occurrence;
    }

    private ActOccurrence Sealed()
    {
        var occurrence = Opened(conductor: Teacher);
        occurrence.RecordTeacherPresent(TrustSubjectRef.From(Teacher), TrustSubjectRef.From(Teacher));
        occurrence.Seal(TrustSubjectRef.From(Teacher), Substitute.For<IPresenceProof>());
        occurrence.ClearDomainEvents();
        return occurrence;
    }

    private EventDetailDto Detail() =>
        new(_slot, "Вечірня Виньяса", Start, Start.AddHours(1), Studio.Value, SlotOwner.Studio(Studio), string.Empty, null, 10, "BookingOpen", null);

    private IServiceProvider Services() => new ServiceCollection()
        .AddSingleton(_occurrences)
        .AddSingleton(_clients)
        .AddSingleton(_hosts)
        .AddScoped<FindOccurrenceBySlotQueryHandler>()
        .AddScoped<GetActOccurrenceQueryHandler>()
        .AddScoped<AttachConfirmedWalkInHandler>()
        .AddSingleton(new UsableMembershipLookup(
            new GetUsableMembershipQueryHandler(new GetUsableMembershipsQueryHandler(_memberships)),
            new StudioTime(new ConfigurationBuilder().Build(), TimeProvider.System), FixedSlotFormat.Group))
        .BuildServiceProvider();

    private Task<PhoneAddConfirmResult> AttachAsync(PlatformActorId? actor = null)
    {
        var client = new ConductorPhoneAddClient(
            Substitute.For<IServiceScopeFactory>(), _attendance, Substitute.For<IBookingAdminClient>(), _limiter, TimeProvider.System,
            NullLogger<ConductorPhoneAddClient>.Instance);
        return client.AttachAsWalkInAsync(Services(), Studio, Detail(), actor ?? Teacher, Person, "Олена", ConfirmedAt, CancellationToken.None);
    }

    private ParticipantPart PersonsPart() =>
        Assert.Single(_occurrence!.Parts, p => p.Role == ActRole.Student && p.Subject == TrustSubjectRef.From(Person));

    [Theory]
    [InlineData(null, "act.not_conductor")]
    [InlineData("act.occurrence_not_open", "act.occurrence_not_open")]
    public async Task AClassTheConductorCannotOpen_IsRefusedWithThatCode_AndNothingIsRead(string? code, string expected)
    {
        Opened(conductor: Teacher);
        _attendance.OpenOccurrenceForSlotAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new OpenOccurrenceResult(OpenOccurrenceResultKind.Refused, ErrorCode: code)));

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Refused, result.Kind);
        Assert.Equal(expected, result.ErrorCode);
        await _occurrences.DidNotReceiveWithAnyArgs().FindBySlotAsync(default, default, default);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task AClassWithNoOccurrenceAfterTheOpen_IsRefused()
    {
        _occurrence = null;

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Refused, result.Kind);
        Assert.Equal("act.occurrence_not_found", result.ErrorCode);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task ANewPerson_IsLaidAsAWalkIn_ByTheConductor_AndTheOrderIsKeyedByThatPart()
    {
        Opened(conductor: Teacher);

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.Equal("Олена", result.DisplayName);
        Assert.False(result.AsBooking);
        Assert.False(result.AlreadyOnClass);
        var part = PersonsPart();
        Assert.Equal(CommitKind.WalkIn, part.CommitKind);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(part.Id.Value, result.WalkInPartId);
        Assert.Equal(1, _saves);
        await _attendance.Received(1).OpenOccurrenceForSlotAsync(Studio.Value, _slot, Teacher.Value, Arg.Any<CancellationToken>());
        await _attendance.DidNotReceiveWithAnyArgs().AddWalkInAfterSealAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task AddingThePersonAgain_IsNotAnError_AndLaysNoSecondPart()
    {
        var occurrence = Opened(conductor: Teacher);
        occurrence.AttachConfirmedWalkIn(TrustSubjectRef.From(Person), TrustSubjectRef.From(Teacher), ConfirmedAt);
        var first = PersonsPart().Id.Value;

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.True(result.AlreadyOnClass);
        Assert.Equal(first, result.WalkInPartId);
        Assert.Equal(first, PersonsPart().Id.Value);
    }

    [Fact]
    public async Task ABookedPerson_WhoConfirms_StaysABooking_AndHasNoWalkInOrder()
    {
        var occurrence = Opened(conductor: Teacher);
        occurrence.RecordStudentPresent(TrustSubjectRef.From(Person), TrustSubjectRef.From(Teacher), CommitKind.Booked);

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.Null(result.WalkInPartId);
        Assert.Equal(CommitKind.Booked, PersonsPart().CommitKind);
    }

    [Fact]
    public async Task ASomeoneWhoIsNotTheConductor_IsRefusedByTheClass_AndNothingIsSaved()
    {
        Opened(conductor: Teacher);

        var result = await AttachAsync(actor: PlatformActorId.New());

        Assert.Equal(PhoneAddConfirmKind.Refused, result.Kind);
        Assert.Equal("act.not_conductor", result.ErrorCode);
        Assert.DoesNotContain(_occurrence!.Parts, p => p.Role == ActRole.Student);
        Assert.Equal(0, _saves);
    }

    // #14053 (DEC-458) — the class is a teacher's, and the one adding is a Host of the studio.
    [Fact]
    public async Task AStudioHost_AddsAPerson_ToATeachersClass()
    {
        var host = PlatformActorId.New();
        _hosts.IsHostOfTenantAsync(Studio, host, Arg.Any<CancellationToken>()).Returns(true);
        Opened(conductor: Teacher);

        var result = await AttachAsync(actor: host);

        Assert.NotEqual(PhoneAddConfirmKind.Refused, result.Kind);
        Assert.Single(_occurrence!.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task TheHostOfTheClass_CannotBeAddedAsItsStudent()
    {
        Opened(host: Person, conductor: Teacher);

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Refused, result.Kind);
        Assert.Equal("act.subject_already_holds_role", result.ErrorCode);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task APersonWithNoClientRecord_AsksNoMembershipAnything_AndPaysPerClass()
    {
        Opened(conductor: Teacher);

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.Null(PersonsPart().MembershipId);
        Assert.Empty(_memberships.ReceivedCalls());
    }

    [Fact]
    public async Task APersonWithAUsableMembership_IsLaidWithItOnTheWalkIn()
    {
        Opened(conductor: Teacher);
        var client = CrmClient.CreateLinked(Studio, Person, email: null, phone: "+380671234567");
        _clients.FindByLinkedActorAsync(Studio, Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult<CrmClient?>(client));
        var membership = Membership.Create(
            Studio, new MembershipClientId(client.Id.Value), "Monthly", visits: 8,
            new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2099, 12, 31, 0, 0, 0, TimeSpan.Zero), scope: PlanScope.Group);
        _memberships.GetByClientAsync(Studio, new MembershipClientId(client.Id.Value), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([membership]);

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.Equal(membership.Id.Value, PersonsPart().MembershipId);
    }

    [Fact]
    public async Task APersonWhoseClientHasNoUsableMembership_IsLaidWithoutOne()
    {
        Opened(conductor: Teacher);
        var client = CrmClient.CreateLinked(Studio, Person, email: null, phone: "+380671234567");
        _clients.FindByLinkedActorAsync(Studio, Person, Arg.Any<CancellationToken>()).Returns(Task.FromResult<CrmClient?>(client));

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.Null(PersonsPart().MembershipId);
        Assert.NotEmpty(_memberships.ReceivedCalls());
    }

    [Fact]
    public async Task ASealedClass_TakesThePersonThroughTheCorrectionPath_NotTheOpenClassesDoor()
    {
        var occurrence = Sealed();
        _attendance.AddWalkInAfterSealAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>(), Arg.Any<Guid?>())
            .Returns(Task.FromResult(RosterActionResult.Success()));

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        await _attendance.Received(1).AddWalkInAfterSealAsync(
            Studio.Value, occurrence.Id.Value, Person.Value, Teacher.Value, Arg.Any<CancellationToken>(), null);
        Assert.Equal(0, _saves);
    }

    [Theory]
    [InlineData(null, "act.not_conductor")]
    [InlineData("act.correction_window_closed", "act.correction_window_closed")]
    public async Task ASealedClass_ThatRefusesTheCorrection_RefusesThePerson_WithItsCode(string? code, string expected)
    {
        Sealed();
        _attendance.AddWalkInAfterSealAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>(), Arg.Any<Guid?>())
            .Returns(Task.FromResult(new RosterActionResult(false, code)));

        var result = await AttachAsync();

        Assert.Equal(PhoneAddConfirmKind.Refused, result.Kind);
        Assert.Equal(expected, result.ErrorCode);
    }
}
