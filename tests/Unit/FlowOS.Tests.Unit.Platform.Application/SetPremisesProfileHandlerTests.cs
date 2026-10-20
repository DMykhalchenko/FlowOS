// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-229 item 1 — step 1 of the premises wizard writes the kind and the mode of the caller's own space.
public sealed class SetPremisesProfileHandlerTests
{
    private static (FakeTenantRepository Repo, Tenant Tenant) NewStudio()
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio A", "studio-a");
        var repo = new FakeTenantRepository();
        repo.Add(tenant);
        return (repo, tenant);
    }

    [Fact]
    public async Task SetsTheKindAndTheMode()
    {
        var (repo, tenant) = NewStudio();

        await new SetPremisesProfileHandler(repo).HandleAsync(
            new SetPremisesProfileCommand(tenant.Id, PremisesKind.Classroom, OperatingMode.OwnSchedule), CancellationToken.None);

        Assert.Equal(PremisesKind.Classroom, tenant.PremisesKind);
        Assert.Equal(OperatingMode.OwnSchedule, tenant.OperatingMode);
    }

    [Fact]
    public async Task UnknownTenant_IsRefused()
    {
        var (repo, _) = NewStudio();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new SetPremisesProfileHandler(repo).HandleAsync(
            new SetPremisesProfileCommand(TenantId.New(), PremisesKind.Hall, OperatingMode.Both), CancellationToken.None));

        Assert.Equal("tenant.not_found", error.Message);
    }

    [Fact]
    public async Task AnotherTenantsProfile_IsNotTouched()
    {
        var (repo, tenant) = NewStudio();
        var other = Tenant.Create(TenantId.New(), "Studio B", "studio-b");
        repo.Add(other);

        await new SetPremisesProfileHandler(repo).HandleAsync(
            new SetPremisesProfileCommand(tenant.Id, PremisesKind.Office, OperatingMode.Both), CancellationToken.None);

        Assert.Equal(PremisesKind.Studio, other.PremisesKind);
        Assert.Equal(OperatingMode.Rental, other.OperatingMode);
    }
}

// «Додати зал» shows the space's kind and mode read-only (#8136).
public sealed class GetPremisesProfileHandlerTests
{
    [Fact]
    public async Task ReadsTheKindAndTheModeOfThatTenantOnly()
    {
        var repo = new FakeTenantRepository();
        var mine = Tenant.Create(TenantId.New(), "Studio A", "studio-a");
        mine.SetPremisesProfile(PremisesKind.Classroom, OperatingMode.OwnSchedule);
        var other = Tenant.Create(TenantId.New(), "Studio B", "studio-b");
        other.SetPremisesProfile(PremisesKind.Office, OperatingMode.Both);
        repo.Add(mine);
        repo.Add(other);

        var profile = await new GetPremisesProfileHandler(repo).HandleAsync(new GetPremisesProfileQuery(mine.Id), CancellationToken.None);

        Assert.Equal(new PremisesProfileDto(PremisesKind.Classroom, OperatingMode.OwnSchedule), profile);
    }

    [Fact]
    public async Task AnUnknownTenant_IsATypedRefusal_NotADefault()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new GetPremisesProfileHandler(new FakeTenantRepository()).HandleAsync(new GetPremisesProfileQuery(TenantId.New()), CancellationToken.None));

        Assert.Equal("tenant.not_found", error.Message);
    }
}
