// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Conversations;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #11443 (the hotspot «ConductorPhoneAddClient.ConfirmAsync», complexity 30, 19 % of it ran): the conductor confirms the code the person said aloud.
// This is the step that SPENDS the code and may CREATE an account, so what is asserted is as much what did not happen — a refusal before the code
// is spent leaves the code unread, a refused code leaves no account, a number held elsewhere makes none — as what does: the account keyed by the
// number, confirmed, in the student role, attached to the class that has started. The real client runs on real Identity (in-memory), the real
// verification-code aggregate and the real handlers; the stores and the attendance client are doubles. Every instant is fixed and far from today.
public sealed class ConductorPhoneAddClientConfirmTests : IDisposable
{
    private const string Phone = "+380671234567";
    private const string Code = "123456";

    private static readonly DateTimeOffset Start = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ConfirmedAt = Start.AddMinutes(12);

    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private sealed class FixedClock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }

    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IPhoneVerificationCodeRepository _codes = Substitute.For<IPhoneVerificationCodeRepository>();
    private readonly IAttendanceAdminClient _attendance = Substitute.For<IAttendanceAdminClient>();
    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly IStudentProfileRepository _profiles = Substitute.For<IStudentProfileRepository>();
    private readonly IStudentClient _students = Substitute.For<IStudentClient>();
    private readonly ConductorPhoneAddRateLimiter _limiter = new(new ConfigurationBuilder().Build());
    private readonly IDeferredWork _deferred = Substitute.For<IDeferredWork>();
    private readonly ServiceProvider _provider;
    private readonly ConductorPhoneAddClient _client;
    private readonly Guid _slot;
    private DateTimeOffset _now = ConfirmedAt;
    private PhoneVerificationCode? _issued;
    private ActOccurrence? _occurrence;

    public ConductorPhoneAddClientConfirmTests()
    {
        var scheduleSlot = ScheduleSlot.CreateHistoricalFixture(
            Studio, "Вечірня Виньяса", new TimeRange(Start, Start.AddHours(1)), 10, "Vinyasa", HallId.New());
        _slot = scheduleSlot.Id.Value;
        _slots.FindByIdAsync(scheduleSlot.Id, Arg.Any<CancellationToken>()).Returns(scheduleSlot);
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<StudioInstructor>)[]);

        _attendance.MayConductAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        _attendance.OpenOccurrenceForSlotAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(OpenOccurrenceResult.Opened(Guid.NewGuid())));
        _codes.FindLatestAsync(Arg.Any<AccountPhoneKey>(), Arg.Any<PhoneOtpPurpose>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(_issued));
        _occurrences.FindBySlotAsync(Arg.Any<AttSlotId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_occurrence));
        _occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(_occurrence));

        var clock = new FixedClock(() => _now);
        // One name for the whole provider: a name built inside the options lambda would be a new, empty database for every scope.
        var identityDb = "conductor-confirm-" + Guid.NewGuid().ToString("N");
        _provider = new ServiceCollection()
            .AddDbContext<PlatformDbContext>(o => o.UseInMemoryDatabase(identityDb))
            .AddSingleton(_slots)
            .AddSingleton(instructors)
            .AddSingleton(Substitute.For<IHallRepository>())
            .AddSingleton(Substitute.For<ITenantHostResolver>())
            .AddSingleton(_codes)
            .AddSingleton(_occurrences)
            .AddSingleton(_profiles)
            .AddSingleton(_students)
            .AddSingleton(Substitute.For<IClientRepository>())
            .AddScoped<GetEventDetailHandler>()
            .AddScoped(_ => new VerifyPhoneVerificationCodeHandler(_codes, Substitute.For<IAccountPhoneConfirmation>(), clock))
            .AddScoped<ActivateStudentFacetHandler>()
            .AddScoped<FindOccurrenceBySlotQueryHandler>()
            .AddScoped<GetActOccurrenceQueryHandler>()
            .AddScoped<AttachConfirmedWalkInHandler>()
            .AddSingleton(new FounderWelcome(new OnlyReleaseFlagGate(ReleaseFlags.ConversationsFounderWelcome),
                Options.Create(new FounderWelcomeOptions { AccountId = Guid.NewGuid() }), _deferred, NullLogger<FounderWelcome>.Instance))
            .AddSingleton(new UsableMembershipLookup(
                new GetUsableMembershipQueryHandler(new GetUsableMembershipsQueryHandler(Substitute.For<IMembershipRepository>())),
                new StudioTime(new ConfigurationBuilder().Build(), TimeProvider.System), FixedSlotFormat.Group))
            .AddIdentityCore<FlowOSUser>().AddRoles<FlowOSRole>().AddEntityFrameworkStores<PlatformDbContext>().Services
            .BuildServiceProvider();

        _client = new ConductorPhoneAddClient(
            _provider.GetRequiredService<IServiceScopeFactory>(), _attendance, Substitute.For<IBookingAdminClient>(), _limiter, clock,
            NullLogger<ConductorPhoneAddClient>.Instance);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _limiter.Dispose();
    }

    private static AccountPhoneKey Key(string phone = Phone)
    {
        Assert.True(AccountPhoneKey.TryCreate(phone, out var key));
        return key;
    }

    private void CodeIssued(string code = Code) => _issued = PhoneVerificationCode.Issue(Key(), PhoneOtpPurpose.ConductorAddsParticipant, code, ConfirmedAt);

    private void ClassOpened() =>
        _occurrence = ActOccurrence.Open(Studio, new AttSlotId(_slot), TrustSubjectRef.From(PlatformActorId.New()), Start.AddHours(1), conductor: TrustSubjectRef.From(Teacher));

    private async Task<FlowOSUser> AccountKeyedByAsync(string phone, bool confirmed = false)
    {
        await using var scope = _provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreatePlatformUser(Key(phone));
        user.PhoneNumberConfirmed = confirmed;
        Assert.True((await users.CreateAsync(user)).Succeeded);
        return user;
    }

    private async Task HolderOfTheNumberAsync(bool confirmed)
    {
        var other = await AccountKeyedByAsync("+380509999999");
        await using var scope = _provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var tracked = (await users.FindByIdAsync(other.Id.ToString()))!;
        tracked.PhoneNumber = Key().Value;
        tracked.PhoneNumberConfirmed = confirmed;
        Assert.True((await users.UpdateAsync(tracked)).Succeeded);
    }

    private async Task<int> AccountCountAsync()
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().Users.CountAsync();
    }

    private Task<PhoneAddConfirmResult> ConfirmAsync(string? fullName = "Олена Іваненко", string code = Code, string phone = Phone, Guid? slot = null) =>
        _client.ConfirmAsync(slot ?? _slot, Teacher, phone, code, fullName, CancellationToken.None);

    [Theory]
    [InlineData("12", Code, "account.phone_key_invalid")]
    [InlineData(Phone, "   ", "otp_code_required")]
    public async Task ABadNumberOrABlankCode_IsRefused_BeforeAnythingIsLoaded(string phone, string code, string expected)
    {
        var result = await ConfirmAsync(code: code, phone: phone);

        Assert.Equal(PhoneAddConfirmKind.Refused, result.Kind);
        Assert.Equal(expected, result.ErrorCode);
        await _slots.DidNotReceiveWithAnyArgs().FindByIdAsync(default, default);
    }

    [Fact]
    public async Task AClassThatDoesNotExist_IsRefused()
    {
        var result = await ConfirmAsync(slot: Guid.NewGuid());

        Assert.Equal("schedule.slot_not_found", result.ErrorCode);
    }

    [Fact]
    public async Task SomeoneWhoDoesNotConduct_CannotConfirm_AndTheCodeIsNotRead()
    {
        _attendance.MayConductAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        CodeIssued();

        var result = await ConfirmAsync();

        Assert.Equal("act.not_conductor", result.ErrorCode);
        await _codes.DidNotReceiveWithAnyArgs().FindLatestAsync(default, default, default);
        Assert.Equal(0, await AccountCountAsync());
    }

    [Fact]
    public async Task ANumberAnotherAccountHolds_IsRefused_BeforeTheCodeIsSpent_AndMakesNoAccount()
    {
        await HolderOfTheNumberAsync(confirmed: false);
        CodeIssued();

        var result = await ConfirmAsync();

        Assert.Equal("phone_held_by_another_sign_in", result.ErrorCode);
        await _codes.DidNotReceiveWithAnyArgs().FindLatestAsync(default, default, default);
        Assert.Equal(1, await AccountCountAsync());
    }

    [Fact]
    public async Task ANumberKeyingOneAccountAndConfirmedOnAnother_IsRefusedAsSplit()
    {
        await AccountKeyedByAsync(Phone);
        await HolderOfTheNumberAsync(confirmed: true);
        CodeIssued();

        var result = await ConfirmAsync();

        Assert.Equal("phone_split_across_accounts", result.ErrorCode);
        await _codes.DidNotReceiveWithAnyArgs().FindLatestAsync(default, default, default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task ANumberWithNoAccount_NeedsAName_BeforeTheCodeIsSpent(string? fullName)
    {
        CodeIssued();

        var result = await ConfirmAsync(fullName);

        Assert.Equal("booking.guest_name_required", result.ErrorCode);
        await _codes.DidNotReceiveWithAnyArgs().FindLatestAsync(default, default, default);
        Assert.Equal(0, await AccountCountAsync());
    }

    [Theory]
    [InlineData("none", "auth.phone_otp_not_found")]
    [InlineData("wrong", "auth.phone_otp_incorrect")]
    [InlineData("expired", "auth.phone_otp_expired")]
    public async Task ACodeThatDoesNotVerify_IsRefusedWithItsReason_AndMakesNoAccount(string state, string expected)
    {
        ClassOpened();
        if (state != "none")
            CodeIssued();
        if (state == "expired")
            _now = ConfirmedAt.AddDays(1);

        var result = await ConfirmAsync(code: state == "wrong" ? "000000" : Code);

        Assert.Equal(PhoneAddConfirmKind.Refused, result.Kind);
        Assert.Equal(expected, result.ErrorCode);
        Assert.Equal(0, await AccountCountAsync());
        Assert.DoesNotContain(_occurrence!.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task ANewPerson_GetsAnAccountKeyedByTheNumber_ConfirmedAndAStudent_AndIsLaidOnTheClassThatHasStarted()
    {
        ClassOpened();
        CodeIssued();

        var result = await ConfirmAsync("Олена Іваненко");

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.Equal("Олена Іваненко", result.DisplayName);
        Assert.False(result.AsBooking);
        Assert.NotNull(result.WalkInPartId);
        await using var scope = _provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var created = await users.FindByNameAsync(Key().Value);
        Assert.NotNull(created);
        Assert.True(created.PhoneNumberConfirmed);
        Assert.True(await users.IsInRoleAsync(created, FlowOSRoles.Student));
        Assert.Equal(1, await AccountCountAsync());
        var part = Assert.Single(_occurrence!.Parts, p => p.Role == ActRole.Student);
        Assert.Equal(TrustSubjectRef.From(PlatformActorId.From(created.Id)), part.Subject);
        Assert.Equal(part.Id.Value, result.WalkInPartId);
        await _profiles.Received(1).AddAsync(Arg.Any<StudentProfile>(), Arg.Any<CancellationToken>());
        // D52-X60a — the account the conductor just made gets the founder's welcome; FounderWelcomeTests covers its text and language.
        _deferred.Received(1).Enqueue("conversations.founder_welcome", Arg.Any<Func<IServiceProvider, CancellationToken, Task>>());
    }

    [Fact]
    public async Task APersonWithAFirstNameOnly_IsCreatedAndNamedByIt()
    {
        ClassOpened();
        CodeIssued();

        var result = await ConfirmAsync("Олена");

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.Equal("Олена", result.DisplayName);
    }

    [Fact]
    public async Task APersonWhoAlreadyHasAnAccount_NeedsNoName_MakesNoSecondAccount_AndIsNamedByTheirProfile()
    {
        ClassOpened();
        CodeIssued();
        var existing = await AccountKeyedByAsync(Phone);
        _students.GetOwnProfileAsync(PlatformActorId.From(existing.Id), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<StudentProfileDto?>(new StudentProfileDto(Guid.NewGuid(), existing.Id, "Олена з профілю", "Active", [], false, null, ConfirmedAt)));

        var result = await ConfirmAsync(fullName: null);

        Assert.Equal(PhoneAddConfirmKind.Added, result.Kind);
        Assert.Equal("Олена з профілю", result.DisplayName);
        Assert.Equal(1, await AccountCountAsync());
        var part = Assert.Single(_occurrence!.Parts, p => p.Role == ActRole.Student);
        Assert.Equal(TrustSubjectRef.From(PlatformActorId.From(existing.Id)), part.Subject);
        await _profiles.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        // An account that existed before is not welcomed again by this door.
        _deferred.DidNotReceiveWithAnyArgs().Enqueue(default!, default!);
    }
}
