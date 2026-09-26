// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6362 — the phone door's authority and abuse posture, on the REAL client: a code reaches a stranger's phone
// only when the person asking may add to this class, and never beyond the per-teacher / per-number bounds.
// Each refusal is asserted by what did NOT happen — no code minted, no SMS sent — not by the message alone.
public sealed class ConductorPhoneAddClientTests
{
    private const string Phone = "+380671234567";

    [Fact]
    public async Task AfterTheStart_SomeoneWhoDoesNotConduct_GetsNoCodeSent()
    {
        var h = new Harness(startsIn: TimeSpan.FromMinutes(-10), mayConduct: false);

        var result = await h.Client.SendCodeAsync(h.SlotId, PlatformActorId.New(), Phone, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        await h.AssertNoCodeWasSentAsync();
    }

    [Fact]
    public async Task BeforeTheStart_SomeoneWhoIsNeitherHostNorTeacher_GetsNoCodeSent()
    {
        var h = new Harness(startsIn: TimeSpan.FromHours(2), mayConduct: true);

        var result = await h.Client.SendCodeAsync(h.SlotId, PlatformActorId.New(), Phone, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        await h.AssertNoCodeWasSentAsync();
    }

    [Fact]
    public async Task AMalformedNumber_IsRefused_BeforeAnythingIsLoaded()
    {
        var h = new Harness(startsIn: TimeSpan.FromMinutes(-10), mayConduct: true);

        var result = await h.Client.SendCodeAsync(h.SlotId, PlatformActorId.New(), "12", CancellationToken.None);

        Assert.Equal("account.phone_key_invalid", result.ErrorCode);
        await h.AssertNoCodeWasSentAsync();
    }

    // Confirming is refused to a non-conductor BEFORE the code is spent: the verify handler is not even
    // registered here, so reaching it would throw rather than return this refusal.
    [Fact]
    public async Task AfterTheStart_SomeoneWhoDoesNotConduct_CannotConfirm()
    {
        var h = new Harness(startsIn: TimeSpan.FromMinutes(-10), mayConduct: false);

        var result = await h.Client.ConfirmAsync(h.SlotId, PlatformActorId.New(), Phone, "123456", null, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
    }

    [Fact]
    public void ANumber_ReceivesNoMoreCodes_ThanItsOwnLimit_WhoeverAsks()
    {
        using var limiter = Limiter(perTeacher: 100, perPhone: 1);
        Assert.True(AccountPhoneKey.TryCreate(Phone, out var phone));

        Assert.True(limiter.TryAcquire(PlatformActorId.New(), phone));
        Assert.False(limiter.TryAcquire(PlatformActorId.New(), phone));
    }

    [Fact]
    public void ATeacher_SendsNoMoreCodes_ThanTheirOwnLimit_WhateverTheNumber()
    {
        using var limiter = Limiter(perTeacher: 1, perPhone: 100);
        var teacher = PlatformActorId.New();
        Assert.True(AccountPhoneKey.TryCreate(Phone, out var first));
        Assert.True(AccountPhoneKey.TryCreate("+380671234568", out var second));

        Assert.True(limiter.TryAcquire(teacher, first));
        Assert.False(limiter.TryAcquire(teacher, second));
        // Control: the limit is the teacher's, not a global one.
        Assert.True(limiter.TryAcquire(PlatformActorId.New(), second));
    }

    private static ConductorPhoneAddRateLimiter Limiter(int perTeacher, int perPhone)
        => new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RateLimiting:ConductorPhoneAdd:PerTeacherPermitLimit"] = perTeacher.ToString(),
            ["RateLimiting:ConductorPhoneAdd:PerPhonePermitLimit"] = perPhone.ToString(),
        }).Build());

    private sealed class Harness
    {
        private readonly IPhoneVerificationCodeRepository _codes = Substitute.For<IPhoneVerificationCodeRepository>();
        private readonly ISmsSender _sms = Substitute.For<ISmsSender>();

        public Guid SlotId { get; }
        public ConductorPhoneAddClient Client { get; }

        public Harness(TimeSpan startsIn, bool mayConduct)
        {
            var tenant = TenantId.New();
            var start = DateTimeOffset.UtcNow + startsIn;
            var slot = ScheduleSlot.CreateHistoricalFixture(tenant, "Вечірня Виньяса", new TimeRange(start, start.AddHours(1)), 10, "Vinyasa", HallId.New());
            SlotId = slot.Id.Value;

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
                .Returns((IReadOnlyList<StudioInstructor>)[]);

            _sms.IsConfigured.Returns(true);

            var attendance = Substitute.For<IAttendanceAdminClient>();
            attendance.MayConductAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(mayConduct);

            var services = new ServiceCollection()
                .AddSingleton(slots)
                .AddSingleton(instructors)
                .AddSingleton(Substitute.For<IHallRepository>())
                .AddScoped<GetEventDetailHandler>()
                .AddSingleton(Substitute.For<ITenantHostResolver>())
                .AddSingleton(_codes)
                .AddSingleton(_sms)
                .AddScoped<SendPhoneVerificationCodeHandler>()
                .BuildServiceProvider();

            Client = new ConductorPhoneAddClient(
                services.GetRequiredService<IServiceScopeFactory>(), attendance, Substitute.For<IBookingAdminClient>(),
                Limiter(perTeacher: 100, perPhone: 100), TimeProvider.System, NullLogger<ConductorPhoneAddClient>.Instance);
        }

        public async Task AssertNoCodeWasSentAsync()
        {
            await _codes.DidNotReceive().AddAsync(Arg.Any<PhoneVerificationCode>(), Arg.Any<CancellationToken>());
            await _sms.DidNotReceive().SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>());
        }
    }
}
