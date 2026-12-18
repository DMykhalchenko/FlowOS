// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// D52-B1 (#10300) — the «cancel if too few bookings» rule a studio's create form opens with: both values or neither, the minimum at least 1, the hours one of
// the ratified list; its own command, so saving the format and the room link cannot clear it.
public sealed class SetTenantMinBookingsDefaultHandlerTests
{
    private sealed class ProEverywhere : IProEntitlementQuery
    {
        public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private static (FakeTenantRepository Repo, Tenant Tenant) NewStudio(string slug = "studio-a")
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio A", slug);
        var repo = new FakeTenantRepository();
        repo.Add(tenant);
        return (repo, tenant);
    }

    private static Task SetAsync(FakeTenantRepository repo, Tenant tenant, int? min, int? hours) =>
        new SetTenantMinBookingsDefaultHandler(repo)
            .HandleAsync(new SetTenantMinBookingsDefaultCommand(tenant.Id, min, hours), CancellationToken.None);

    [Fact]
    public async Task SetsBothValues()
    {
        var (repo, tenant) = NewStudio();

        await SetAsync(repo, tenant, 3, 6);

        Assert.Equal(3, tenant.DefaultMinBookings);
        Assert.Equal(6, tenant.DefaultMinBookingsHoursBefore);
    }

    private static Task SetRuleAsync(FakeTenantRepository repo, Tenant tenant, int? min, int? hours, int? remind) =>
        new SetTenantMinBookingsDefaultHandler(repo)
            .HandleAsync(new SetTenantMinBookingsDefaultCommand(tenant.Id, min, hours, remind), CancellationToken.None);

    // #13155 (D52-X104) — the space's default is one of nothing, the reminder or the cancel pair, never two.
    [Fact]
    public async Task TheReminder_ReplacesTheCancelPair()
    {
        var (repo, tenant) = NewStudio();
        await SetAsync(repo, tenant, 3, 6);

        await SetRuleAsync(repo, tenant, null, null, 4);

        Assert.Equal(4, tenant.DefaultRemindBelow);
        Assert.Null(tenant.DefaultMinBookings);
        Assert.Null(tenant.DefaultMinBookingsHoursBefore);
    }

    [Fact]
    public async Task TheCancelPair_ReplacesTheReminder()
    {
        var (repo, tenant) = NewStudio();
        await SetRuleAsync(repo, tenant, null, null, 4);

        await SetAsync(repo, tenant, 3, 6);

        Assert.Null(tenant.DefaultRemindBelow);
        Assert.Equal(3, tenant.DefaultMinBookings);
    }

    [Fact]
    public async Task Nothing_ClearsBoth()
    {
        var (repo, tenant) = NewStudio();
        await SetRuleAsync(repo, tenant, null, null, 4);

        await SetRuleAsync(repo, tenant, null, null, null);

        Assert.Null(tenant.DefaultRemindBelow);
        Assert.Null(tenant.DefaultMinBookings);
    }

    [Fact]
    public async Task BothAtOnce_IsRefused_AndKeepsWhatWasStored()
    {
        var (repo, tenant) = NewStudio();
        await SetRuleAsync(repo, tenant, null, null, 4);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => SetRuleAsync(repo, tenant, 3, 6, 4));

        Assert.Equal("schedule.min_bookings_invalid", refusal.Message);
        Assert.Equal(4, tenant.DefaultRemindBelow);
    }

    [Fact]
    public async Task ARemindMinimumBelowOne_IsRefused()
    {
        var (repo, tenant) = NewStudio();

        await Assert.ThrowsAsync<InvalidOperationException>(() => SetRuleAsync(repo, tenant, null, null, 0));

        Assert.Null(tenant.DefaultRemindBelow);
    }

    [Fact]
    public async Task NothingStored_MeansTheSwitchStartsOff()
    {
        var (_, tenant) = NewStudio();

        Assert.Null(tenant.DefaultMinBookings);
        Assert.Null(tenant.DefaultMinBookingsHoursBefore);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task BothNull_ClearsTheDefault()
    {
        var (repo, tenant) = NewStudio();
        await SetAsync(repo, tenant, 3, 6);

        await SetAsync(repo, tenant, null, null);

        Assert.Null(tenant.DefaultMinBookings);
        Assert.Null(tenant.DefaultMinBookingsHoursBefore);
    }

    [Theory]
    [InlineData(3, null)]
    [InlineData(null, 6)]
    [InlineData(0, 6)]
    [InlineData(-1, 6)]
    public async Task HalfARule_OrAMinimumBelowOne_IsRefused_AndNothingChanges(int? min, int? hours)
    {
        var (repo, tenant) = NewStudio();
        await SetAsync(repo, tenant, 2, 12);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(repo, tenant, min, hours));

        Assert.Equal("schedule.min_bookings_invalid", ex.Message);
        Assert.Equal(2, tenant.DefaultMinBookings);
        Assert.Equal(12, tenant.DefaultMinBookingsHoursBefore);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(48)]
    public async Task HoursOutsideTheRatifiedList_AreRefused(int hours)
    {
        var (repo, tenant) = NewStudio();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(repo, tenant, 2, hours));

        Assert.Equal("schedule.min_bookings_hours_invalid", ex.Message);
        Assert.Null(tenant.DefaultMinBookings);
    }

    [Fact]
    public async Task UnknownTenant_IsRefused()
    {
        var handler = new SetTenantMinBookingsDefaultHandler(new FakeTenantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetTenantMinBookingsDefaultCommand(TenantId.New(), 2, 3), CancellationToken.None));

        Assert.Equal("tenant.not_found", ex.Message);
    }

    [Fact]
    public async Task SavingTheFormatAndLink_DoesNotClearTheRule()
    {
        var (repo, tenant) = NewStudio();
        await SetAsync(repo, tenant, 3, 6);

        await new SetTenantClassDefaultsHandler(repo, new ProEverywhere())
            .HandleAsync(new SetTenantClassDefaultsCommand(tenant.Id, ClassFormat.Online, "https://meet.example.com/room"), CancellationToken.None);

        Assert.Equal(3, tenant.DefaultMinBookings);
        Assert.Equal(6, tenant.DefaultMinBookingsHoursBefore);
    }

    [Fact]
    public async Task OneStudiosRule_NeverReachesAnother()
    {
        var (repoA, a) = NewStudio("studio-a");
        var (_, b) = NewStudio("studio-b");

        await SetAsync(repoA, a, 4, 24);

        Assert.Null(b.DefaultMinBookings);
    }
}
