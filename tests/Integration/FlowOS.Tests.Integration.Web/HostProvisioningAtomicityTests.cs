// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #8552 — owner 2026-10-26, 1б: the tenant, the Host role and claim, kind and mode, the address and the conditions are ONE atomic command. The in-memory provider has no
// transactions, so the only place "a failure leaves nothing" can be measured is a relational store. The failure here is the last write of the command (a condition the catalogue
// does not know), after the tenant, the person's tenant id, the role and the claim were already written — which is exactly the state the review of #8581 said would leave the
// person with a tenant id, no tenant and no Host role for good.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class HostProvisioningAtomicityTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_host_provisioning_" + Guid.NewGuid().ToString("N");
    private HostProvisioningPostgresFactory _factory = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        await using (var platform = new PlatformDbContext(Options<PlatformDbContext>(connectionString)))
            await platform.Database.MigrateAsync();
        await using (var scheduling = new SchedulingDbContext(Options<SchedulingDbContext>(connectionString)))
            await scheduling.Database.MigrateAsync();

        // Always AFTER the modules' own migrations (#2995) — see OutboxSchema's own remarks.
        await OutboxSchema.EnsureCreatedAsync(connectionString);

        _factory = new HostProvisioningPostgresFactory(connectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task AFailureOfTheLastWrite_LeavesNoTenant_NoTenantIdOnThePerson_AndNoHostRole()
    {
        var userId = await SeedStudentAsync("atomic-fails");

        await Assert.ThrowsAsync<InvalidOperationException>(() => ProvisionAsync(userId, "Не вийде", "ne-vyjde", [new PlaceAmenityDto("no.such.amenity", null, null, null, null, null, null, null)]));

        using var scope = _factory.Services.CreateScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.CountAsync());
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        Assert.Null(user.TenantId);
        Assert.False(await users.IsInRoleAsync(user, FlowOSRoles.Host));
        Assert.DoesNotContain(await users.GetClaimsAsync(user), c => c.Type == "studio_name");
    }

    // The control: the same command with a condition the catalogue knows commits everything — a rollback test that cannot be answered "no" proves nothing.
    [Fact]
    public async Task TheSameCommand_WithAKnownCondition_CommitsTheTenantTheRoleAndTheCondition()
    {
        var userId = await SeedStudentAsync("atomic-works");

        var result = await ProvisionAsync(userId, "Вийде", "vyjde", [new PlaceAmenityDto("power.internet_offline", null, null, null, null, null, null, null)]);

        Assert.Equal(HostProvisioningOutcome.Provisioned, result.Outcome);
        using var scope = _factory.Services.CreateScope();
        Assert.Equal("vyjde", await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.Select(t => t.Slug).SingleAsync());
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        Assert.Equal(result.TenantId, user.TenantId);
        Assert.True(await users.IsInRoleAsync(user, FlowOSRoles.Host));
    }

    // The race: the address is free when asked (the lookup is blind here, as it is for two people finishing at once) and taken when written. The unique index decides, and the
    // answer is the one a taken address gets up front — with nothing kept for the second person.
    [Fact]
    public async Task AnAddressTakenBetweenTheQuestionAndTheWrite_IsAnsweredAsTaken_AndKeepsNothing()
    {
        var first = await SeedStudentAsync("race-first");
        var second = await SeedStudentAsync("race-second");
        Assert.Equal(HostProvisioningOutcome.Provisioned, (await ProvisionAsync(first, "Перший", "gonka", [])).Outcome);

        _factory.BlindSlugLookup = true;
        HostProvisioningResult result;
        try
        {
            result = await ProvisionAsync(second, "Другий", "gonka", []);
        }
        finally
        {
            _factory.BlindSlugLookup = false;
        }

        Assert.Equal(HostProvisioningOutcome.SlugTaken, result.Outcome);
        using var scope = _factory.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Tenants.CountAsync());
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = (await users.FindByIdAsync(second.ToString()))!;
        Assert.Null(user.TenantId);
        Assert.False(await users.IsInRoleAsync(user, FlowOSRoles.Host));
    }

    private async Task<HostProvisioningResult> ProvisionAsync(Guid userId, string name, string slug, IReadOnlyList<PlaceAmenityDto> amenities)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = (await users.FindByIdAsync(userId.ToString()))!;
        return await scope.ServiceProvider.GetRequiredService<HostProvisioning>().ProvisionAsync(
            user,
            new HostProvisioningRequest(
                name, name, user.Email!, slug,
                Premises: new PremisesChoice(PremisesKind.Hall, OperatingMode.Both),
                Amenities: amenities),
            CancellationToken.None);
    }

    private async Task<Guid> SeedStudentAsync(string name)
    {
        using var scope = _factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        if (!await roles.RoleExistsAsync(FlowOSRoles.Student))
            await roles.CreateAsync(new FlowOSRole(FlowOSRoles.Student));

        var email = name + "@flowos.local";
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, FlowOSRoles.Student);
        return user.Id;
    }

    private static DbContextOptions<TContext> Options<TContext>(string connectionString) where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>().UseNpgsql(connectionString).Options;
}

// Platform and Scheduling on the real store; every other module gets a parseable connection string and is never touched by the command.
internal sealed class HostProvisioningPostgresFactory(string connectionString) : WebApplicationFactory<Program>
{
    // While set, the slug lookup answers «free» whatever is stored — two people finishing at once, each asking before either writes.
    public bool BlindSlugLookup { get; set; }

    private const string FakeConn = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev";

    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-host-provisioning-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Platform"] = connectionString,
            ["ConnectionStrings:Scheduling"] = connectionString,
            ["ConnectionStrings:Attendance"] = FakeConn,
            ["ConnectionStrings:Booking"] = FakeConn,
            ["ConnectionStrings:CRM"] = FakeConn,
            ["ConnectionStrings:ContentHub"] = FakeConn,
            ["ConnectionStrings:Gamification"] = FakeConn,
            ["ConnectionStrings:Integrations"] = FakeConn,
            ["ConnectionStrings:LearningPaths"] = FakeConn,
            ["ConnectionStrings:Memberships"] = FakeConn,
            ["ConnectionStrings:Notifications"] = FakeConn,
            ["ConnectionStrings:Payments"] = FakeConn,
            ["ConnectionStrings:Shop"] = FakeConn,
            ["ConnectionStrings:Telegram"] = FakeConn,
        }));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            Repoint<PlatformDbContext>(services);
            Repoint<SchedulingDbContext>(services);

            services.AddScoped<ITenantRepository>(sp => new BlindableTenantRepository(
                ActivatorUtilities.CreateInstance<TenantRepository>(sp), () => BlindSlugLookup));
        });
    }

    private void Repoint<TContext>(IServiceCollection services) where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.AddDbContext<TContext>(options => options.UseNpgsql(connectionString));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}

internal sealed class BlindableTenantRepository(ITenantRepository inner, Func<bool> blind) : ITenantRepository
{
    public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken) => inner.FindAsync(id, cancellationToken);

    public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken) =>
        blind() ? Task.FromResult<Tenant?>(null) : inner.FindBySlugAsync(slug, cancellationToken);

    public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(
        int skip, int take, CancellationToken cancellationToken, string? addressLocality = null) =>
        inner.ListActiveAsync(skip, take, cancellationToken, addressLocality);

    public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken cancellationToken) =>
        inner.ListActiveWithCoordinatesAsync(cancellationToken);

    public Task AddAsync(Tenant tenant, CancellationToken cancellationToken) => inner.AddAsync(tenant, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);
}
