// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.PlatformAdmin;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Scheduling.Application.PlatformAdmin;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Platform;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D34-S2 «Ліміти» (owner answer 2026-11-26) — the plan's limit AND the space's use, through the real client over the real handlers; only the stores and
// Platform's quota are doubles. The week is the studio's own Monday-to-Monday, half-open, exactly the week the quota itself counts.
public sealed class StudiosAdminClientLimitsTests
{
    private static readonly Guid Studio = Guid.NewGuid();
    private static readonly TenantId StudioTenant = new(Studio);
    private static readonly string Operator = Guid.NewGuid().ToString();

    // Wednesday 9 Jan 2030, 12:00 UTC = 14:00 in Kyiv: the week is Mon 7 Jan 00:00 Kyiv … Mon 14 Jan 00:00 Kyiv.
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 9, 12, 0, 0, TimeSpan.Zero);
    }

    private readonly IPlanQuotaQuery _plan = Substitute.For<IPlanQuotaQuery>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IStudioHallDirectory _halls = Substitute.For<IStudioHallDirectory>();
    private readonly IRentalTermsRepository _terms = Substitute.For<IRentalTermsRepository>();

    public StudiosAdminClientLimitsTests()
    {
        _halls.ListHallIdsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Guid>>([]));
        _terms.ListForTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Leasing.Domain.Rentals.RentalTerms>>([]));
    }

    private StudiosAdminClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_plan).AddSingleton(_slots).AddSingleton(_halls).AddSingleton(_terms);
        services.AddScoped<FlowOS.Modules.Leasing.Application.Queries.GetRentableHallQuotaHandler>();
        services.AddScoped<GetStudioRentableHallsForOperatorHandler>();
        services.AddScoped<GetStudioOnlineClassesWeekForOperatorHandler>();
        return new StudiosAdminClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<StudiosAdminClient>.Instance, new FixedClock(),
            new StudioTime(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "Europe/Kyiv" }).Build()));
    }

    private void OnlineUse(int used) =>
        _slots.CountOnlineByOwnerAsync(
                SlotOwner.Studio(StudioTenant), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>(), Arg.Any<ScheduleSlotId?>())
            .Returns(used);

    [Fact]
    public async Task ASpaceWithoutPro_GetsThePlansTwoLimitsAndItsOwnOnlineUse()
    {
        _plan.LimitAsync(StudioTenant, QuotaKind.RentableHalls, Arg.Any<CancellationToken>()).Returns(3);
        _plan.LimitAsync(StudioTenant, QuotaKind.OnlineClassesPerWeek, Arg.Any<CancellationToken>()).Returns(5);
        OnlineUse(4);

        var result = await Client().GetLimitsAsync(Studio, Operator, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(new StudioLimits(3, 0, 5, 4), result.Value);
        Assert.False(result.Value!.HasNoLimit);
    }

    [Fact]
    public async Task ASpaceWithPro_HasNoLimit_AndStillShowsWhatItUses()
    {
        _plan.LimitAsync(StudioTenant, Arg.Any<QuotaKind>(), Arg.Any<CancellationToken>()).Returns((int?)null);
        OnlineUse(4);

        var result = await Client().GetLimitsAsync(Studio, Operator, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.True(result.Value!.HasNoLimit);
        Assert.Equal(4, result.Value.OnlineUsed);
    }

    [Fact]
    public async Task TheOnlineWeek_IsMondayToMondayInTheStudiosZone_HalfOpen()
    {
        OnlineUse(0);

        await Client().GetLimitsAsync(Studio, Operator, CancellationToken.None);

        await _slots.Received(1).CountOnlineByOwnerAsync(
            SlotOwner.Studio(StudioTenant),
            new DateTimeOffset(2030, 1, 6, 22, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2030, 1, 13, 22, 0, 0, TimeSpan.Zero),
            Arg.Any<CancellationToken>(),
            Arg.Any<ScheduleSlotId?>());
    }

    [Fact]
    public async Task ALimitThatCouldNotBeRead_IsAFailureNotAZeroOrNoLimit()
    {
        _plan.LimitAsync(Arg.Any<TenantId>(), Arg.Any<QuotaKind>(), Arg.Any<CancellationToken>()).Returns<int?>(_ => throw new InvalidOperationException("db down"));

        var result = await Client().GetLimitsAsync(Studio, Operator, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(StudiosAdminClient.ErrorReadFailed, result.Error);
    }

    [Fact]
    public void TheLimitsCarryOnlyNumbers()
    {
        var members = typeof(StudioLimits).GetProperties().Where(p => p.DeclaringType == typeof(StudioLimits) && p.Name is not ("EqualityContract" or nameof(StudioLimits.HasNoLimit))).ToList();

        Assert.All(members, p => Assert.Contains(p.PropertyType, new[] { typeof(int), typeof(int?) }));
    }
}
