// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5135 — the account key became the phone (DEC-116/DEC-117), and both halves of that are enforced by
/// Identity rather than by our own code, which is why they are worth an integration test and not a unit
/// one: uniqueness comes from Identity's existing unique index on NormalizedUserName, and the email
/// being OPTIONAL is only possible because `RequireUniqueEmail` is off — with it on, Identity's own
/// UserValidator refuses a user whose email is empty.
///
/// What this does NOT prove, stated so a green run is not read as more than it is: the store here is
/// EF's in-memory provider, which does not enforce unique indexes at all. The duplicate-number case
/// below therefore measures Identity's validator (which queries by name before writing), not the
/// database index — and the FILTERED unique index on NormalizedEmail is not exercised here at all.
/// That one needs a real PostgreSQL, and is asserted by the migration rather than by this file.
/// </summary>
public sealed class AccountKeyIsThePhoneTests : IClassFixture<AccountKeyWebFactory>
{
    private readonly AccountKeyWebFactory _factory;

    public AccountKeyIsThePhoneTests(AccountKeyWebFactory factory) => _factory = factory;

    [Fact]
    public async Task ASecondAccountOnTheSameNumber_IsRefused()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var key = AccountPhoneKey.Create("+380501110001");

        var first = await users.CreateAsync(FlowOSUser.CreatePlatformUser(key, "first@example.com"));
        Assert.True(first.Succeeded, string.Join("; ", first.Errors.Select(e => e.Description)));

        // A different person, a different email, the same number — refused, because the number is the key.
        var second = await users.CreateAsync(FlowOSUser.CreatePlatformUser(key, "second@example.com"));

        Assert.False(second.Succeeded);
        Assert.Contains(second.Errors, e => e.Code == "DuplicateUserName");
    }

    /// The same number written two ways is ONE key, so this is the duplicate case wearing a disguise —
    /// and the case the contact-phone type could not have caught, since it would have kept the two
    /// spellings apart as two valid values.
    [Fact]
    public async Task ASecondAccountOnTheSameNumberWrittenDifferently_IsAlsoRefused()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var first = await users.CreateAsync(
            FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380502220002"), "a@example.com"));
        Assert.True(first.Succeeded, string.Join("; ", first.Errors.Select(e => e.Description)));

        var second = await users.CreateAsync(
            FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("380 50 222-0002"), "b@example.com"));

        Assert.False(second.Succeeded);
        Assert.Contains(second.Errors, e => e.Code == "DuplicateUserName");
    }

    /// This is the test that says WHY RequireUniqueEmail had to be switched off. With it on, Identity's
    /// UserValidator validates the email whenever the flag is set and rejects an empty one — so an
    /// optional email is not a policy we chose to allow, it is one that could not exist while that flag
    /// was true. Flip the flag back and this test fails; that is the point of it.
    [Fact]
    public async Task AnAccountWithNoEmail_IsCreated()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var result = await users.CreateAsync(
            FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380503330003")));

        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    /// And two of them, because "one account may omit its email" and "email-less accounts do not collide
    /// with each other" are different claims — the second is the one an empty string instead of a NULL
    /// would break, since '' is an ordinary value in a unique index.
    [Fact]
    public async Task TwoAccountsWithNoEmail_BothExist()
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var first = await users.CreateAsync(
            FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380504440004")));
        var second = await users.CreateAsync(
            FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380505550005")));

        Assert.True(first.Succeeded, string.Join("; ", first.Errors.Select(e => e.Description)));
        Assert.True(second.Succeeded, string.Join("; ", second.Errors.Select(e => e.Description)));
    }
}

public sealed class AccountKeyWebFactory : WebApplicationFactory<Program>
{
    private readonly string _platformDbName = "platform-key-" + Guid.NewGuid().ToString("N");

    // flowos-ops#1829 — base appsettings.json's Security:KeyPath ("/var/flowos/dp-keys") is the
    // deployed container's path, not writable outside it. Every HTTP-level test here was, until now,
    // short-circuited before HandleLogin ever reached the cookie-issuing success branch (the real
    // #1829 defect — see EmailSignInAfterPhoneKeyTests), so the missing override went unnoticed: no
    // test ever actually exercised sign-in far enough to need a key ring. A real success now does.
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-account-key-tests", Guid.NewGuid().ToString("N"));

    private static readonly Dictionary<string, string?> FakeConnectionStrings =
        new[]
        {
            "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations",
            "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram"
        }.ToDictionary(
            module => $"ConnectionStrings:{module}",
            _ => (string?)"Host=localhost;Database=test;Username=flowos;Password=flowos_dev");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            var descriptors = services
                .Where(d => d.ServiceType == typeof(PlatformDbContext)
                            || (d.ServiceType.IsGenericType
                                && d.ServiceType.GetGenericArguments() is [var arg]
                                && arg == typeof(PlatformDbContext)))
                .ToList();
            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            services.AddDbContext<PlatformDbContext>(options => options
                .UseInMemoryDatabase(_platformDbName)
                .UseInternalServiceProvider(inMemoryProvider));
        });
    }
}
