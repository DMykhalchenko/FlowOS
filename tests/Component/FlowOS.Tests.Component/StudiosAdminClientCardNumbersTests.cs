// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.PlatformAdmin;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.PlatformAdmin;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.PlatformAdmin;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Platform;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7554 (D34-S2) — the numbers on the operator's studio card, through the real client over the real handlers; only the stores are doubles.
// Students and the week's bookings are NUMBERS: no member of what comes back can carry a person.
public sealed class StudiosAdminClientCardNumbersTests
{
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly string Operator = Guid.NewGuid().ToString();

    // Wednesday 9 Jan 2030, 12:00 UTC = 14:00 in Kyiv (UTC+2): the week is Mon 7 Jan 00:00 Kyiv … Mon 14 Jan 00:00 Kyiv.
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 9, 12, 0, 0, TimeSpan.Zero);
    }

    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();

    private StudiosAdminClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_clients).AddSingleton(_slots).AddSingleton(_bookings);
        services.AddScoped<GetStudioStudentCountForOperatorHandler>();
        services.AddScoped<GetStudioClassIdsInWindowForOperatorHandler>();
        services.AddScoped<GetStudioBookingsOfClassesForOperatorHandler>();
        return new StudiosAdminClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<StudiosAdminClient>.Instance, new FixedClock(),
            new StudioTime(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "Europe/Kyiv" }).Build()));
    }

    private static ScheduleSlot ClassAt(DateTimeOffset start) => ScheduleSlot.CreateHistoricalFixture(
        new TenantId(Studio), "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: SlotOwner.Studio(new TenantId(Studio)));

    [Fact]
    public async Task StudentCount_IsTheNumberOfActiveStudentsOfThatSpace()
    {
        _clients.CountActiveAsync(new TenantId(Studio), Arg.Any<CancellationToken>()).Returns(214);

        var result = await Client().GetStudentCountAsync(Studio, Operator, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(214, result.Value);
    }

    [Fact]
    public async Task WeekBookings_SumsTheNotCancelledBookingsOfTheClassesOfTheStudiosWeek()
    {
        var monday = ClassAt(new DateTimeOffset(2030, 1, 7, 8, 0, 0, TimeSpan.Zero));
        var friday = ClassAt(new DateTimeOffset(2030, 1, 11, 8, 0, 0, TimeSpan.Zero));
        _slots.GetInWindowAsync(new TenantId(Studio), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([monday, friday]);
        _bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<SlotId, int> { [new SlotId(monday.Id.Value)] = 3, [new SlotId(friday.Id.Value)] = 4 });

        var result = await Client().GetWeekBookingsAsync(Studio, Operator, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(7, result.Value);
    }

    [Fact]
    public async Task WeekBookings_AsksSchedulingForMondayToMondayInTheStudiosZone_NotIncludingNextMondaysMidnight()
    {
        _slots.GetInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);

        await Client().GetWeekBookingsAsync(Studio, Operator, CancellationToken.None);

        await _slots.Received(1).GetInWindowAsync(
            new TenantId(Studio),
            new DateTimeOffset(2030, 1, 6, 22, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 13, 22, 0, 0, TimeSpan.Zero).AddTicks(-1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WeekBookings_WithNoClassesThisWeek_IsZeroAndBookingIsNeverAsked()
    {
        _slots.GetInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);

        var result = await Client().GetWeekBookingsAsync(Studio, Operator, CancellationToken.None);

        Assert.Equal(0, result.Value);
        await _bookings.DidNotReceiveWithAnyArgs().CountConfirmedForSlotsAsync(default!, default);
    }

    [Fact]
    public async Task ANumberThatCouldNotBeRead_IsAFailureNotAZero()
    {
        _clients.CountActiveAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns<int>(_ => throw new InvalidOperationException("db down"));

        var result = await Client().GetStudentCountAsync(Studio, Operator, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(StudiosAdminClient.ErrorReadFailed, result.Error);
    }

    [Fact]
    public async Task AnUnknownOperator_ReadsNothing()
    {
        var result = await Client().GetStudentCountAsync(Studio, "not-a-guid", CancellationToken.None);

        Assert.Equal(StudiosAdminClient.ErrorNoOperator, result.Error);
        await _clients.DidNotReceiveWithAnyArgs().CountActiveAsync(default, default);
    }

    [Theory]
    [InlineData(typeof(StudioStudentCount))]
    [InlineData(typeof(StudioClassBookings))]
    public void TheNumbersCarryNoIdentityOfAPerson(Type numbers)
    {
        var members = numbers.GetProperties().Where(p => p.DeclaringType == numbers && p.Name != "EqualityContract").ToList();

        var only = Assert.Single(members);
        Assert.Equal(typeof(int), only.PropertyType);
    }
}
