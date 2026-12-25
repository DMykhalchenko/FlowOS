// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// FlowOS#11048, layer 2 — the spike the owner asked for before the layer is built on it (20.11): the ARCHIVE of a stand generation, proved on a REAL Postgres, because its claim lives in two unique
// indexes the in-memory provider does not enforce (`ix_tenants_slug`, `ix_aspnetusers_normalized_email_unique`) and in how Identity treats a row that gave up its keys. The owner's four conditions:
// e-mail uniqueness, slugs, live sessions, and the links already sent by e-mail. What this does NOT cover is a scenario of the stand run on top: the archive is held here at the Platform tables
// it renames; a seeded state is walked on the stand itself.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001", Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class StandStateArchiveWorld : IAsyncLifetime
{
    private sealed class WorldEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Staging";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_stand_archive_" + Guid.NewGuid().ToString("N");

    public ServiceProvider Provider { get; private set; } = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddDbContext<PlatformDbContext>(options =>
        {
            options.UseNpgsql(connectionString);
            options.UseOpenIddict();
        });
        services.AddIdentity<FlowOSUser, FlowOSRole>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
            })
            .AddEntityFrameworkStores<PlatformDbContext>()
            .AddDefaultTokenProviders();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddSingleton<IHostEnvironment>(new WorldEnvironment());
        services.AddScoped<StandGenerationPurge>();
        services.AddDbContext<CrmDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "crm")));
        Provider = services.BuildServiceProvider();

        await using var scope = Provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<CrmDbContext>().Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Provider.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

public sealed class StandStateArchiveTests : IClassFixture<StandStateArchiveWorld>
{
    private const string Password = "Str0ng!Passw0rd#1";
    private readonly StandStateArchiveWorld _world;

    public StandStateArchiveTests(StandStateArchiveWorld world) => _world = world;

    private sealed class Staging : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Staging";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..10];

    private static StandState StateOf(string slug, string email, string? domain = null) =>
        new("host-spike", StandRole.Host, "spike", ["demo-teacher-activation"], [slug], [email], domain is null ? [] : [domain]);

    private static StandStateReset Reset(IServiceProvider scoped) =>
        new(scoped, new Staging(), TimeProvider.System, NullLogger<StandStateReset>.Instance);

    private static async Task<FlowOSUser> AddAccountAsync(IServiceProvider sp, TenantId tenant, string phone, string email)
    {
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), tenant, email);
        var created = await sp.GetRequiredService<UserManager<FlowOSUser>>().CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Code)));
        return user;
    }

    private static async Task<TenantId> AddSpaceAsync(IServiceProvider sp, string slug)
    {
        var id = TenantId.New();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        await tenants.AddAsync(Tenant.Create(id, "Spike " + slug, slug), CancellationToken.None);
        await tenants.SaveChangesAsync(CancellationToken.None);
        return id;
    }

    [Fact]
    public async Task AnArchivedSpaceFreesItsSlug_AndAFreshGenerationTakesTheSameOneUnderTheRealIndex()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var slug = "spike-" + suffix;
        var email = $"spike.{suffix}@demo.flowos.ua";
        var first = await AddSpaceAsync(sp, slug);
        await AddAccountAsync(sp, first, "+380991110001", email);

        var (spaces, accounts) = await Reset(sp).ArchiveAsync(StateOf(slug, email), "20261120190000", CancellationToken.None);

        Assert.Equal((1, 1), (spaces, accounts));
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var archived = await tenants.FindAsync(first, CancellationToken.None);
        Assert.Equal(StandStateReset.TombstoneSlug("20261120190000", slug), archived!.Slug);
        Assert.Equal(TenantStatus.Deactivated, archived.Status);

        // The control: the SAME slug is free again — a fresh tenant takes it, and ix_tenants_slug accepts it.
        var second = await AddSpaceAsync(sp, slug);
        Assert.NotEqual(first, second);
        Assert.Equal(second, (await tenants.FindBySlugAsync(slug, CancellationToken.None))!.Id);
    }

    [Fact]
    public async Task AnArchivedAccountFreesItsEmailAndItsPhoneKey_AndAFreshOneTakesBothUnderTheRealIndexes()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var slug = "spike-" + suffix;
        var email = $"spike.{suffix}@demo.flowos.ua";
        var space = await AddSpaceAsync(sp, slug);
        var old = await AddAccountAsync(sp, space, "+380991110002", email);

        await Reset(sp).ArchiveAsync(StateOf(slug, email), "20261120190001", CancellationToken.None);

        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        var tombstone = await users.FindByIdAsync(old.Id.ToString());
        Assert.Null(tombstone!.Email);
        Assert.Equal(StandStateReset.TombstoneUserName("20261120190001", old.Id), tombstone.UserName);
        Assert.True(tombstone.IsDeleted);

        // The control: the same e-mail AND the same phone key sign up again — the filtered unique index on NormalizedEmail and the unique one on NormalizedUserName both accept it.
        var fresh = await AddAccountAsync(sp, await AddSpaceAsync(sp, slug), "+380991110002", email);
        Assert.Equal(fresh.Id, (await users.FindByEmailAsync(email))!.Id);
    }

    [Fact]
    public async Task AnArchivedAccountCannotSignIn_ItsSessionsAreEnded_AndItsEmailedLinksNoLongerWork()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var slug = "spike-" + suffix;
        var email = $"spike.{suffix}@demo.flowos.ua";
        var space = await AddSpaceAsync(sp, slug);
        var old = await AddAccountAsync(sp, space, "+380991110003", email);
        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();

        // Before the archive: what a session and a link sent by e-mail hold.
        var stampBefore = await users.GetSecurityStampAsync(old);
        var confirmLink = await users.GenerateEmailConfirmationTokenAsync(old);
        var resetLink = await users.GeneratePasswordResetTokenAsync(old);
        Assert.True(await users.CheckPasswordAsync(old, Password));

        await Reset(sp).ArchiveAsync(StateOf(slug, email), "20261120190002", CancellationToken.None);

        var after = (await users.FindByIdAsync(old.Id.ToString()))!;
        Assert.False(await users.CheckPasswordAsync(after, Password));                 // no password
        Assert.True(await users.IsLockedOutAsync(after));                              // locked out, indefinitely
        Assert.NotEqual(stampBefore, await users.GetSecurityStampAsync(after));         // every live cookie is rejected at its next check
        Assert.False((await users.ConfirmEmailAsync(after, confirmLink)).Succeeded);    // the e-mailed links die with the stamp
        Assert.False((await users.ResetPasswordAsync(after, resetLink, Password + "x")).Succeeded);
        Assert.Null(await users.FindByEmailAsync(email));                               // and nobody can ask for a new one by address
    }

    [Fact]
    public async Task ASecondArchiveWithNothingSeededBetween_FindsNothing_AndAnythingOutsideTheStateIsLeftAlone()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var slug = "spike-" + suffix;
        var email = $"spike.{suffix}@demo.flowos.ua";
        var otherSlug = "other-" + suffix;
        var otherEmail = $"other.{suffix}@demo.flowos.ua";
        var space = await AddSpaceAsync(sp, slug);
        await AddAccountAsync(sp, space, "+380991110004", email);
        var other = await AddSpaceAsync(sp, otherSlug);
        var bystander = await AddAccountAsync(sp, other, "+380991110005", otherEmail);

        var reset = Reset(sp);
        var first = await reset.ArchiveAsync(StateOf(slug, email), "20261120190003", CancellationToken.None);
        var second = await reset.ArchiveAsync(StateOf(slug, email), "20261120190004", CancellationToken.None);

        Assert.Equal((1, 1), first);
        Assert.Equal((0, 0), second);
        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Equal(bystander.Id, (await users.FindByEmailAsync(otherEmail))!.Id);
        Assert.Equal(TenantStatus.Active, (await sp.GetRequiredService<ITenantRepository>().FindBySlugAsync(otherSlug, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task TwoArchivesOfOneStateInTheSameSecond_DoNotCollideOnTheTombstoneSlug()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var slug = "spike-" + suffix;
        var email = $"spike.{suffix}@demo.flowos.ua";
        var first = await AddSpaceAsync(sp, slug);
        await Reset(sp).ArchiveAsync(StateOf(slug, email), "20261120190010", CancellationToken.None);
        var second = await AddSpaceAsync(sp, slug);

        var (spaces, _) = await Reset(sp).ArchiveAsync(StateOf(slug, email), "20261120190010", CancellationToken.None);

        Assert.Equal(1, spaces);
        var tenants = sp.GetRequiredService<ITenantRepository>();
        Assert.Equal(StandStateReset.TombstoneSlug("20261120190010", slug), (await tenants.FindAsync(first, CancellationToken.None))!.Slug);
        Assert.Equal(StandStateReset.TombstoneSlug("20261120190010", slug) + "-x", (await tenants.FindAsync(second, CancellationToken.None))!.Slug);
    }

    [Fact]
    public async Task AStateThatOwnsAnAccountDomain_ArchivesEveryAccountOnIt_AndNoneOnAnotherDomain()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var suffix = Unique();
        var domain = $"{suffix}.demo.flowos.ua";
        var space = await AddSpaceAsync(sp, "spike-" + suffix);
        var inside1 = await AddAccountAsync(sp, space, "+380991110006", $"a@{domain}");
        var inside2 = await AddAccountAsync(sp, space, "+380991110007", $"b@{domain}");
        var outside = await AddAccountAsync(sp, space, "+380991110008", $"c@{suffix}.elsewhere.example");

        var (_, accounts) = await Reset(sp).ArchiveAsync(
            new StandState("stand-spike", StandRole.Stand, "spike", ["verification-stand"], [], [], [domain]), "20261120190005", CancellationToken.None);

        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Equal(2, accounts);
        Assert.True((await users.FindByIdAsync(inside1.Id.ToString()))!.IsDeleted);
        Assert.True((await users.FindByIdAsync(inside2.Id.ToString()))!.IsDeleted);
        Assert.False((await users.FindByIdAsync(outside.Id.ToString()))!.IsDeleted);
    }

    // #13508 — a reset is not a boot: without the cross-cutting scenarios the new generation's accounts keep an unconfirmed phone and every page sends them to «Способи входу».
    [Fact]
    public async Task AReset_LeavesNoSeededAccountWithAnUnconfirmedSyntheticPhone()
    {
        await using var scope = _world.Provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var state = StandCatalog.Find("host-debts-and-refunds")!;
        var email = $"spike.{Unique()}@demo.flowos.ua";
        var scenarios = state.Scenarios.Select(ISeedScenario (name) => new OneAccountScenario(name, email)).Append(new DemoSyntheticPhonesScenario()).ToArray();

        await Reset(new WithScenarios(sp, scenarios)).ResetAsync(state.Name, CancellationToken.None);

        var user = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(email);
        Assert.True(user!.PhoneNumberConfirmed);
    }

    private sealed class OneAccountScenario(string name, string email) : ISeedScenario
    {
        public string Name => name;

        public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            var users = services.GetRequiredService<UserManager<FlowOSUser>>();
            if (await users.FindByEmailAsync(email) is not null)
                return;

            var created = await users.CreateAsync(FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email), Password);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Code)));
        }
    }

    private sealed class WithScenarios(IServiceProvider inner, IReadOnlyList<ISeedScenario> scenarios) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IEnumerable<ISeedScenario>) ? scenarios : inner.GetService(serviceType);
    }
}

