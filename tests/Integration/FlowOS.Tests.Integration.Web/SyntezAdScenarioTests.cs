// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// flowos-marketing#234 — the staging copy of the «Синтез» page for screen takes: what its public pages show, and that a second seed changes nothing a recording stands on.
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class SyntezAdScenarioTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_syntez_ad_" + Guid.NewGuid().ToString("N");
    private const string TestStreet = "вул. Тестова, 1";

    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private MockupsWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-pays-seed-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);
        SetEnvironment("Studios__ReferenceTenant__StreetAddress", TestStreet);
        SetEnvironment("Release__Relationships__Seek", "true");

        _factory = new MockupsWebFactory(_connectionString);
        _ = _factory.Services;
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        foreach (var (name, value) in _savedEnvironment)
            Environment.SetEnvironmentVariable(name, value);
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task Seed_MakesAWeekOfPricedClassesAndTheFirstClassAt300_AndAReseedChangesNothing()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoSyntezAdScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);

        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(DemoSyntezAdScenario.TenantSlug, CancellationToken.None);
        Assert.NotNull(tenant);
        Assert.Equal("Синтез", tenant.Name);
        Assert.Equal(TestStreet, tenant.StreetAddress);

        var first = await UpcomingAsync(scope.ServiceProvider, tenant.Id);
        Assert.True(first.Count >= 7, $"a week of classes, found {first.Count}");
        Assert.All(first, s => Assert.Equal(DemoSyntezAdScenario.ClassPriceKopecks, s.PriceKopecks));
        Assert.Contains(first, s => s.Discipline == "Hatha");
        Assert.Contains(first, s => s.Discipline == "Pilates");

        await new DemoSyntezAdScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);
        var second = await UpcomingAsync(scope.ServiceProvider, tenant.Id);
        Assert.Equal(first.Select(s => s.Id.Value).Order(), second.Select(s => s.Id.Value).Order());
    }

    [Fact]
    public async Task FirstClassIsOfferedAt300_AndTheSeekFormOfTheSpaceIsServed()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await new DemoSyntezAdScenario().SeedAsync(scope.ServiceProvider, CancellationToken.None);

        // The classes page fills in after the circuit starts, so its line «Перше заняття — 300 ₴» is not in the HTML a test can read: the policy it prints is.
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(DemoSyntezAdScenario.TenantSlug, CancellationToken.None);
        var trial = await scope.ServiceProvider.GetRequiredService<GetTrialClassPolicyQueryHandler>()
            .HandleAsync(new GetTrialClassPolicyQuery(tenant!.Id), CancellationToken.None);
        Assert.True(trial.Enabled);
        Assert.Equal(TrialPricingMode.Discounted, trial.Mode);
        Assert.Equal(DemoSyntezAdScenario.FirstClassPriceKopecks, trial.DiscountedPriceKopecks);

        using var client = _factory.CreateClient();
        var seek = await client.GetAsync("/s/" + DemoSyntezAdScenario.TenantSlug + "/%D1%88%D1%83%D0%BA%D0%B0%D1%8E");
        Assert.True(seek.IsSuccessStatusCode, seek.StatusCode.ToString());
        Assert.DoesNotContain("Seek.NotFound", System.Net.WebUtility.HtmlDecode(await seek.Content.ReadAsStringAsync()));
    }

    private static async Task<IReadOnlyList<ScheduleSlot>> UpcomingAsync(IServiceProvider services, TenantId tenantId)
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        return await services.GetRequiredService<IScheduleSlotRepository>()
            .GetInWindowAsync(tenantId, now, now.AddDays(DemoSyntezAdScenario.DaysAhead + 1), CancellationToken.None);
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}
