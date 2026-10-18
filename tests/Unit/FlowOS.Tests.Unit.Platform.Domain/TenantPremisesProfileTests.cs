// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// DEC-229 item 1 — the kind and the operating mode of a space.
public sealed class TenantPremisesProfileTests
{
    private static Tenant MakeTenant() => Tenant.Create(new TenantId(Guid.NewGuid()), "Studio A", "studio-a");

    [Fact]
    public void NewTenant_IsAStudioInRentalMode()
    {
        var tenant = MakeTenant();

        Assert.Equal(PremisesKind.Studio, tenant.PremisesKind);
        Assert.Equal(OperatingMode.Rental, tenant.OperatingMode);
    }

    [Fact]
    public void SetPremisesProfile_ReplacesBothValues()
    {
        var tenant = MakeTenant();

        tenant.SetPremisesProfile(PremisesKind.Coworking, OperatingMode.Both);

        Assert.Equal(PremisesKind.Coworking, tenant.PremisesKind);
        Assert.Equal(OperatingMode.Both, tenant.OperatingMode);
    }

    [Fact]
    public void SetPremisesProfile_IsIdempotentOnRepeat()
    {
        var tenant = MakeTenant();

        tenant.SetPremisesProfile(PremisesKind.Hall, OperatingMode.OwnSchedule);
        tenant.SetPremisesProfile(PremisesKind.Hall, OperatingMode.OwnSchedule);

        Assert.Equal(PremisesKind.Hall, tenant.PremisesKind);
        Assert.Equal(OperatingMode.OwnSchedule, tenant.OperatingMode);
    }

    [Fact]
    public void SetPremisesProfile_RefusesAnUndefinedKind_AndChangesNothing()
    {
        var tenant = MakeTenant();

        var error = Assert.Throws<InvalidOperationException>(
            () => tenant.SetPremisesProfile((PremisesKind)99, OperatingMode.Both));

        Assert.Equal("tenant.premises_kind_invalid", error.Message);
        Assert.Equal(PremisesKind.Studio, tenant.PremisesKind);
        Assert.Equal(OperatingMode.Rental, tenant.OperatingMode);
    }

    [Fact]
    public void SetPremisesProfile_RefusesAnUndefinedMode_AndChangesNothing()
    {
        var tenant = MakeTenant();

        var error = Assert.Throws<InvalidOperationException>(
            () => tenant.SetPremisesProfile(PremisesKind.Office, (OperatingMode)99));

        Assert.Equal("tenant.operating_mode_invalid", error.Message);
        Assert.Equal(PremisesKind.Studio, tenant.PremisesKind);
    }

    [Theory]
    [InlineData(PremisesKind.Studio, 0)]
    [InlineData(PremisesKind.Hall, 1)]
    [InlineData(PremisesKind.Classroom, 2)]
    [InlineData(PremisesKind.Coworking, 3)]
    [InlineData(PremisesKind.Office, 4)]
    public void PremisesKind_KeepsItsStoredNumber(PremisesKind kind, int stored)
        => Assert.Equal(stored, (int)kind);

    [Theory]
    [InlineData(OperatingMode.Rental, 0)]
    [InlineData(OperatingMode.OwnSchedule, 1)]
    [InlineData(OperatingMode.Both, 2)]
    public void OperatingMode_KeepsItsStoredNumber(OperatingMode mode, int stored)
        => Assert.Equal(stored, (int)mode);
}
