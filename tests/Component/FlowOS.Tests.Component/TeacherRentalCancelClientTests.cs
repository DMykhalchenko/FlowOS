// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13161 — the real client behind the teacher's «Скасувати оренду» sheet, over the real operation and handlers.
public sealed class TeacherRentalCancelClientTests
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(3);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Value { get; set; } = Now;

        public override DateTimeOffset GetUtcNow() => Value;
    }

    private sealed record Fixture(TeacherRentalCancelClient Client, Clock Clock, HallRentalRequest Request, HostLeaseId Lease);

    private static ScheduleSlot Class(string title, int hour) => ScheduleSlot.CreateHistoricalFixture(
        Landlord, title, new TimeRange(Start.AddHours(hour), Start.AddHours(hour + 1)), 10, "Hatha", new HallId(Hall),
        ownedBy: SlotOwner.Practitioner(Teacher));

    private static Fixture Build(
        RentChargeStatus? charge = RentChargeStatus.Due, IReadOnlyList<ScheduleSlot>? slots = null, int? onlineLimit = null)
    {
        var clock = new Clock();
        var lease = HostLeaseId.New();
        var request = HallRentalRequest.Request(Landlord, Teacher, Hall, Start, Start.AddHours(3), freeCancelHours: 24, now: Now);
        request.Confirm(52500, lease, Now);
        slots ??= [];

        var requests = Substitute.For<IHallRentalRequestRepository>();
        requests.ListForRequesterAsync(Teacher, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<HallRentalRequest>>([request]));
        requests.FindAsync(Landlord, request.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<HallRentalRequest?>(request));

        var charges = Substitute.For<IRentChargeRepository>();
        if (charge is { } status)
        {
            var posted = RentCharge.RecordForRental(Landlord, RentPayer.Practitioner(Teacher), lease, request.Id.Value, 52500, Now);
            if (status == RentChargeStatus.Settled)
                posted.Settle(Now);
            charges.FindByOccurrenceAsync(Landlord, RentCharge.RentalOccurrenceRef(request.Id.Value), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<RentCharge?>(posted));
        }

        var slotRepository = Substitute.For<IScheduleSlotRepository>();
        slotRepository.GetOwnedOrLedInWindowAsync(default, default!, default, default, default).ReturnsForAnyArgs(Task.FromResult(slots));
        foreach (var slot in slots)
            slotRepository.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));

        var bookings = Substitute.For<IBookingRepository>();
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<SlotId, int>>(slots.ToDictionary(s => new SlotId(s.Id.Value), _ => 6)));

        var quota = Substitute.For<IPlanQuotaQuery>();
        quota.LimitAsync(Teacher, QuotaKind.OnlineClassesPerWeek, Arg.Any<CancellationToken>()).Returns(Task.FromResult(onlineLimit));

        var services = new ServiceCollection();
        services.AddSingleton(requests);
        services.AddSingleton(charges);
        services.AddSingleton(slotRepository);
        services.AddSingleton(bookings);
        services.AddSingleton(quota);
        services.AddSingleton(Substitute.For<IRentalTermsRepository>());
        services.AddSingleton(Substitute.For<IHostLeaseRepository>());
        services.AddSingleton(Substitute.For<IPractitionerProfileRepository>());
        services.AddSingleton<TimeProvider>(clock);
        services.AddScoped<MoveSlotOnlineHandler>();
        services.AddScoped<CancelSlotHandler>();
        services.AddScoped<CancelHallRentalHandler>();
        services.AddScoped<CancelHallRentalOperation>();
        services.AddScoped<GetOnlineWeekQuotaHandler>();
        var client = new TeacherRentalCancelClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), clock);
        return new Fixture(client, clock, request, lease);
    }

    private static Task<TeacherRentalCancellation?> Get(Fixture fixture, PlatformActorId? actor = null) =>
        fixture.Client.GetForLeaseAsync(actor ?? Teacher, fixture.Lease.Value, CancellationToken.None);

    [Fact]
    public async Task BeforeTheFreeDeadline_NothingIsOwed()
    {
        var fixture = Build();

        var preview = await Get(fixture);

        Assert.True(preview!.IsFree);
        Assert.Equal(0, preview.DueKopecks);
        Assert.Equal(Start.AddHours(-24), preview.FreeUntilUtc);
        Assert.Empty(preview.Classes);
    }

    [Theory]
    [InlineData(RentChargeStatus.Due, 52500L)]
    [InlineData(RentChargeStatus.Settled, 0L)]
    [InlineData(null, 52500L)]
    public async Task AfterTheDeadline_TheAmountComesFromTheCharge(RentChargeStatus? status, long due)
    {
        var fixture = Build(status);
        fixture.Clock.Value = Start.AddHours(-2);

        var preview = await Get(fixture);

        Assert.False(preview!.IsFree);
        Assert.Equal(due, preview.DueKopecks);
    }

    [Fact]
    public async Task ARentalWhoseWindowBegan_HasNothingToShow()
    {
        var fixture = Build();
        fixture.Clock.Value = Start;

        Assert.Null(await Get(fixture));
    }

    [Fact]
    public async Task AnotherPersonsLease_HasNothingToShow()
    {
        var fixture = Build();

        Assert.Null(await Get(fixture, PlatformActorId.New()));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(2, true)]
    [InlineData(1, false)]
    public async Task ClassesInTheWindow_AreNamedAndCounted_AgainstTheWeeklyOnlineLimit(int? limit, bool fits)
    {
        var fixture = Build(slots: [Class("Вечірня віньяса", 0), Class("Хатха", 1)], onlineLimit: limit);

        var preview = await Get(fixture);

        Assert.Equal(["Вечірня віньяса", "Хатха"], preview!.Classes.Select(c => c.Title).ToList());
        Assert.All(preview.Classes, c => Assert.Equal(6, c.Booked));
        Assert.Equal(fits, preview.FitsOnlineQuota);
    }

    [Fact]
    public async Task Cancel_ByAnotherPerson_ChangesNothing()
    {
        var fixture = Build();

        var done = await fixture.Client.CancelAsync(
            PlatformActorId.New(), fixture.Request.Id.Value, RentalCancellationClassChoice.CancelClasses, null, CancellationToken.None);

        Assert.False(done);
        Assert.Equal(HallRentalStatus.Confirmed, fixture.Request.Status);
    }

    [Fact]
    public async Task Cancel_ByTheRequester_CancelsTheRentalAsTheRequester()
    {
        var fixture = Build();

        var done = await fixture.Client.CancelAsync(
            Teacher, fixture.Request.Id.Value, RentalCancellationClassChoice.CancelClasses, null, CancellationToken.None);

        Assert.True(done);
        Assert.Equal((HallRentalStatus.Cancelled, RentalParty.Requester), (fixture.Request.Status, fixture.Request.CancelledBy));
    }
}
