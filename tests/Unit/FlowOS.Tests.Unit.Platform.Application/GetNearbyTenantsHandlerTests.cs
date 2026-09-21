using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #3521 — near-me discovery. The invariant under test throughout: a coordinate-less tenant is never
// returned, and neither is one outside the radius or not Active.
public sealed class GetNearbyTenantsHandlerTests
{
    // Maidan Nezalezhnosti, Kyiv.
    private static readonly GeoCoordinates SearchPoint = GeoCoordinates.Create(50.4501, 30.5234);

    private static Tenant CreateTenant(
        string name, double? latitude, double? longitude, TenantStatus status = TenantStatus.Active)
    {
        var tenant = Tenant.Create(TenantId.New(), name, name.ToLowerInvariant());

        var coordinates = GeoCoordinates.CreateOptional(latitude, longitude);
        tenant.UpdateStudioSettings(
            actor: "test",
            streetAddress: coordinates.HasValue ? "1 Test St" : null,
            addressLocality: "Kyiv",
            telephone: null,
            googleBusinessProfileUrl: null,
            timeZoneId: "UTC",
            coordinates: coordinates,
            now: DateTimeOffset.UtcNow);

        if (status == TenantStatus.Suspended)
            tenant.Suspend("test", "suspended for test", DateTimeOffset.UtcNow);

        return tenant;
    }

    [Fact]
    public async Task ExcludesCoordinateLessTenants()
    {
        var repo = new FakeTenantRepository();
        repo.Add(CreateTenant("No Coordinates", null, null));
        repo.Add(CreateTenant("Nearby", 50.4550, 30.5234));

        var handler = new GetNearbyTenantsHandler(repo);
        var results = await handler.HandleAsync(new GetNearbyTenantsQuery(SearchPoint, RadiusKm: 10), CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal("Nearby", result.Name);
    }

    [Fact]
    public async Task ExcludesTenantsOutsideTheRadius()
    {
        var repo = new FakeTenantRepository();
        repo.Add(CreateTenant("Nearby", 50.4550, 30.5234));
        repo.Add(CreateTenant("Far Away", 50.0, 30.0));

        var handler = new GetNearbyTenantsHandler(repo);
        var results = await handler.HandleAsync(new GetNearbyTenantsQuery(SearchPoint, RadiusKm: 10), CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal("Nearby", result.Name);
    }

    [Fact]
    public async Task ExcludesInactiveTenants()
    {
        var repo = new FakeTenantRepository();
        repo.Add(CreateTenant("Suspended Nearby", 50.4550, 30.5234, TenantStatus.Suspended));

        var handler = new GetNearbyTenantsHandler(repo);
        var results = await handler.HandleAsync(new GetNearbyTenantsQuery(SearchPoint, RadiusKm: 10), CancellationToken.None);

        Assert.Empty(results);
    }

    [Fact]
    public async Task OrdersResultsByAscendingDistance()
    {
        var repo = new FakeTenantRepository();
        repo.Add(CreateTenant("Farther", 50.47, 30.55));
        repo.Add(CreateTenant("Closest", 50.4510, 30.5234));
        repo.Add(CreateTenant("Middle", 50.46, 30.53));

        var handler = new GetNearbyTenantsHandler(repo);
        var results = await handler.HandleAsync(new GetNearbyTenantsQuery(SearchPoint, RadiusKm: 100), CancellationToken.None);

        Assert.Equal(["Closest", "Middle", "Farther"], results.Select(r => r.Name));
        Assert.True(results[0].DistanceKm < results[1].DistanceKm);
        Assert.True(results[1].DistanceKm < results[2].DistanceKm);
    }

    [Fact]
    public async Task Take_LimitsTheResultCount()
    {
        var repo = new FakeTenantRepository();
        repo.Add(CreateTenant("A", 50.4510, 30.5234));
        repo.Add(CreateTenant("B", 50.4520, 30.5234));
        repo.Add(CreateTenant("C", 50.4530, 30.5234));

        var handler = new GetNearbyTenantsHandler(repo);
        var results = await handler.HandleAsync(new GetNearbyTenantsQuery(SearchPoint, RadiusKm: 100, Take: 2), CancellationToken.None);

        Assert.Equal(2, results.Count);
    }
}
