// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7677, D52-X90 — the hours a space reminds «few are booked» before a class: one of 3, 6, 12, 24, kept per space.
public sealed class SetTenantLowAttendanceHoursHandlerTests
{
    private static (FakeTenantRepository Repo, Tenant Tenant) NewStudio(string slug = "studio-a")
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio A", slug);
        var repo = new FakeTenantRepository();
        repo.Add(tenant);
        return (repo, tenant);
    }

    private static Task SetAsync(FakeTenantRepository repo, Tenant tenant, int hours) =>
        new SetTenantLowAttendanceHoursHandler(repo)
            .HandleAsync(new SetTenantLowAttendanceHoursCommand(tenant.Id, hours), CancellationToken.None);

    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    [InlineData(24)]
    public async Task StoresTheChosenHours(int hours)
    {
        var (repo, tenant) = NewStudio();

        await SetAsync(repo, tenant, hours);

        Assert.Equal(hours, tenant.LowAttendanceWarningHours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(48)]
    public async Task HoursOutsideTheList_AreRefused_AndTheStoredOnesStay(int hours)
    {
        var (repo, tenant) = NewStudio();
        await SetAsync(repo, tenant, 12);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(repo, tenant, hours));

        Assert.Equal("tenant.invalid_low_attendance_hours", ex.Message);
        Assert.Equal(12, tenant.LowAttendanceWarningHours);
    }

    [Fact]
    public async Task UnknownTenant_IsRefused()
    {
        var handler = new SetTenantLowAttendanceHoursHandler(new FakeTenantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetTenantLowAttendanceHoursCommand(TenantId.New(), 3), CancellationToken.None));

        Assert.Equal("tenant.not_found", ex.Message);
    }

    [Fact]
    public async Task OneSpacesHours_NeverReachAnother()
    {
        var (repoA, a) = NewStudio("studio-a");
        var (_, b) = NewStudio("studio-b");

        await SetAsync(repoA, a, 24);

        Assert.Equal(Tenant.DefaultLowAttendanceWarningHours, b.LowAttendanceWarningHours);
    }

    [Fact]
    public async Task SavingTheMinBookingsDefault_DoesNotTouchTheHours()
    {
        var (repo, tenant) = NewStudio();
        await SetAsync(repo, tenant, 3);

        await new SetTenantMinBookingsDefaultHandler(repo)
            .HandleAsync(new SetTenantMinBookingsDefaultCommand(tenant.Id, 2, 6), CancellationToken.None);

        Assert.Equal(3, tenant.LowAttendanceWarningHours);
    }
}
