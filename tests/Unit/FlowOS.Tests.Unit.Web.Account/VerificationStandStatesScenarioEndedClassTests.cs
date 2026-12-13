// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #12792 — the stand's ended classes are made relative to the clock and the historical create asks no availability guard, so on a later boot one landed on a class an earlier boot had left
// in the hall, the database's exclusion constraint refused it and the rest of the scenario was skipped (staging, 13.12).
public sealed class VerificationStandStatesScenarioEndedClassTests
{
    private static readonly DateTimeOffset Wanted = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly StudioInstructorId Instructor = new(Guid.NewGuid());

    private readonly Hall _hall = Hall.Create(Tenant, "Зала", 12);
    private readonly List<ScheduleSlot> _slots = [];

    [Fact]
    public async Task FreeHour_IsTaken_AsAsked()
    {
        var made = await CreateAsync();

        Assert.Equal(Wanted, made.StartUtc);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    [InlineData(45)]
    public async Task HourHeldByAnEarlierClass_TheNewOneEndsBeforeIt(int offsetMinutes)
    {
        Hold(Wanted.AddMinutes(offsetMinutes));

        var made = await CreateAsync();

        Assert.True(made.EndUtc <= Wanted.AddMinutes(offsetMinutes));
    }

    [Fact]
    public async Task SeveralHeldHoursInARow_AreAllSteppedOver()
    {
        Hold(Wanted);
        Hold(Wanted.AddHours(-1));
        Hold(Wanted.AddHours(-2));

        var made = await CreateAsync();

        Assert.Equal(Wanted.AddHours(-3), made.StartUtc);
    }

    private void Hold(DateTimeOffset startUtc)
        => _slots.Add(ScheduleSlot.CreateHistoricalFixture(
            Tenant, "earlier", new TimeRange(startUtc, startUtc.AddHours(1)), 10, "Hatha", _hall.Id, Instructor, hallCapacity: _hall.Capacity));

    private async Task<ScheduleSlotDto> CreateAsync()
    {
        var halls = Substitute.For<IHallRepository>();
        halls.FindAsync(_hall.Id, Tenant, Arg.Any<CancellationToken>()).Returns(_hall);
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.TryGetElement(Arg.Any<string>(), out Arg.Any<string>()).Returns(true);

        ScheduleSlot? added = null;
        var repository = Substitute.For<IScheduleSlotRepository>();
        repository.GetOverlappingAsync(Tenant, default, default, default, default, default, default)
            .ReturnsForAnyArgs(call => Overlapping(call.ArgAt<DateTimeOffset>(1), call.ArgAt<DateTimeOffset>(2)));
        repository.AddAsync(Arg.Do<ScheduleSlot>(s => added = s), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        // The database's ex_schedule_slots_hall_no_overlap, as ScheduleSlotRepository translates it.
        repository.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => Overlapping(added!.TimeRange!.Value.StartUtc, added.TimeRange!.Value.EndUtc).Count == 0
            ? Task.CompletedTask
            : Task.FromException(new InvalidOperationException("schedule.hall_unavailable")));

        var services = new ServiceCollection()
            .AddSingleton(repository).AddSingleton(halls).AddSingleton(taxonomy)
            .AddScoped<CreateHistoricalScheduleSlotHandler>()
            .BuildServiceProvider();

        return await VerificationStandStatesScenario.CreateEndedClassAsync(
            services, Tenant, "new", Wanted, _hall.Id, Instructor, CancellationToken.None);
    }

    private IReadOnlyList<ScheduleSlot> Overlapping(DateTimeOffset startUtc, DateTimeOffset endUtc)
        => [.. _slots.Where(s => s.TimeRange!.Value.StartUtc < endUtc && s.TimeRange!.Value.EndUtc > startUtc)];
}
