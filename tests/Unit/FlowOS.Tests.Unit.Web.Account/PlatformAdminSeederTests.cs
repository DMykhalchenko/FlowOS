using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

/// <summary>
/// The only thing in the product that grants platform-administrator access (#3567).
/// </summary>
/// <remarks>
/// Its XML docs make three normative claims — grants only and never revokes, an unmatched address is
/// skipped rather than thrown, an already-granted user is left alone — and it runs in production. A
/// sentence in a doc comment is not a guarantee; these are the assertions that make it one.
/// </remarks>
public class PlatformAdminSeederTests
{
    private static ServiceProvider BuildIdentity(string databaseName)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<PlatformDbContext>(options => options.UseInMemoryDatabase(databaseName));
        services.AddIdentityCore<FlowOSUser>()
                .AddRoles<FlowOSRole>()
                .AddEntityFrameworkStores<PlatformDbContext>();
        return services.BuildServiceProvider();
    }

    private static IConfiguration Configured(params string[] emails)
    {
        var values = emails
            .Select((email, i) => new KeyValuePair<string, string?>($"{PlatformAdminSeeder.ConfigurationKey}:{i}", email));
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static async Task<FlowOSUser> RegisterAsync(IServiceProvider services, string email)
    {
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreatePlatformUser(email);
        var result = await users.CreateAsync(user);
        Assert.True(result.Succeeded);
        return user;
    }

    private static async Task<bool> IsAdminAsync(IServiceProvider services, FlowOSUser user) =>
        await services.GetRequiredService<UserManager<FlowOSUser>>()
                      .IsInRoleAsync(user, FlowOSRoles.PlatformAdmin);

    [Fact]
    public async Task AConfiguredAddress_IsGrantedTheRole()
    {
        await using var services = BuildIdentity(nameof(AConfiguredAddress_IsGrantedTheRole));
        var user = await RegisterAsync(services, "owner@flowos.local");

        await PlatformAdminSeeder.SeedAsync(services, Configured("owner@flowos.local"));

        Assert.True(await IsAdminAsync(services, user));
    }

    // The control for every assertion in this file: the same harness, the same seeder run, an account
    // that was NOT configured. Without it, "is in the role" and "is not" are equally explained by a
    // RoleManager that grants nothing, or by one that grants to everybody.
    [Fact]
    public async Task AnAddressThatIsNotConfigured_IsNotGranted()
    {
        await using var services = BuildIdentity(nameof(AnAddressThatIsNotConfigured_IsNotGranted));
        var configured = await RegisterAsync(services, "owner@flowos.local");
        var bystander = await RegisterAsync(services, "teacher@flowos.local");

        await PlatformAdminSeeder.SeedAsync(services, Configured("owner@flowos.local"));

        Assert.True(await IsAdminAsync(services, configured));
        Assert.False(await IsAdminAsync(services, bystander));
    }

    // The claim the architecture doc makes on this seeder's behalf: removing an address from
    // configuration does NOT strip the role. A config file has no audit trail, and a secret that fails
    // to mount would otherwise silently demote every administrator on the next boot.
    [Fact]
    public async Task RemovingTheAddressFromConfiguration_DoesNotRevokeTheRole()
    {
        await using var services = BuildIdentity(nameof(RemovingTheAddressFromConfiguration_DoesNotRevokeTheRole));
        var user = await RegisterAsync(services, "owner@flowos.local");

        await PlatformAdminSeeder.SeedAsync(services, Configured("owner@flowos.local"));
        Assert.True(await IsAdminAsync(services, user));

        await PlatformAdminSeeder.SeedAsync(services, Configured());

        Assert.True(await IsAdminAsync(services, user));
    }

    // A mistyped address must not take down the boot for everyone — and the people who ARE spelled
    // correctly still get their role, which is the half that a "does not throw" assertion would miss.
    [Fact]
    public async Task AnAddressMatchingNoAccount_IsSkipped_AndTheRestAreStillGranted()
    {
        await using var services = BuildIdentity(nameof(AnAddressMatchingNoAccount_IsSkipped_AndTheRestAreStillGranted));
        var user = await RegisterAsync(services, "owner@flowos.local");

        await PlatformAdminSeeder.SeedAsync(services, Configured("typo@flowos.local", "owner@flowos.local"));

        Assert.True(await IsAdminAsync(services, user));
    }

    [Fact]
    public async Task SeedingTwice_IsIdempotent()
    {
        await using var services = BuildIdentity(nameof(SeedingTwice_IsIdempotent));
        var user = await RegisterAsync(services, "owner@flowos.local");

        await PlatformAdminSeeder.SeedAsync(services, Configured("owner@flowos.local"));
        await PlatformAdminSeeder.SeedAsync(services, Configured("owner@flowos.local"));

        var roles = await services.GetRequiredService<UserManager<FlowOSUser>>().GetRolesAsync(user);
        Assert.Equal([FlowOSRoles.PlatformAdmin], roles);
    }

    // It now runs OUTSIDE the applyMigrations block (#3567 review, B1), so it can be reached before the
    // identity schema exists. A boot must survive that: the grant retries on the next one.
    [Fact]
    public async Task AFailureReachingTheStore_DoesNotStopTheBoot()
    {
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();

        var exception = await Record.ExceptionAsync(
            () => PlatformAdminSeeder.SeedAsync(services, Configured("owner@flowos.local")));

        Assert.Null(exception);
    }

    // The control for the one above: with nothing configured the seeder must also not throw, so that
    // test cannot pass merely because the method returns early on an empty list.
    [Fact]
    public async Task NothingConfigured_IsANoOp()
    {
        await using var services = BuildIdentity(nameof(NothingConfigured_IsANoOp));
        var user = await RegisterAsync(services, "owner@flowos.local");

        await PlatformAdminSeeder.SeedAsync(services, Configured());

        Assert.False(await IsAdminAsync(services, user));
    }
}
