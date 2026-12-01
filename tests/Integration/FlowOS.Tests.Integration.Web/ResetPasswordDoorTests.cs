// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Components;
using FlowOS.Web.Seeding;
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

// #11308 layer 4/4 (the hotspot «AccountEndpoints.HandleResetPassword»): the door a person reaches from the reset letter. Every answer is a redirect, and each carries what the
// form needs to come back right — the address and the token on a refusal the person can fix, the reason on a link that is spent or out of term (D32-K9), the signed-in home on
// success (DEC-294), the plain «done» screen when an account may not sign in (the operator's lock is never disclosed here).
public sealed class ResetPasswordDoorTests : IClassFixture<ResetPasswordDoorWebFactory>
{
    private const string OldPassword = "Passw0rd!2026";
    private const string NewPassword = "Brand-New!Pass2027";
    private const string WeakPassword = "abc";
    private static readonly string IdentityCookie = ".AspNetCore." + IdentityConstants.ApplicationScheme;

    private static int _seed;

    private readonly ResetPasswordDoorWebFactory _factory;

    public ResetPasswordDoorTests(ResetPasswordDoorWebFactory factory) => _factory = factory;

    [Theory]
    [InlineData("", "token", "pw")]
    [InlineData("a@example.com", "", "pw")]
    [InlineData("a@example.com", "token", "  ")]
    public async Task AMissingField_IsTheMissingScreen(string email, string token, string password)
    {
        var response = await PostAsync(email, token, password);

        Assert.Equal("/account/reset-password?error=missing", Location(response));
    }

    [Fact]
    public async Task AConfirmationThatDiffers_ComesBackWithTheAddressAndTheToken()
    {
        var response = await PostAsync("a+b@example.com", "to ken/+=", NewPassword, confirm: "other");

        Assert.Equal(
            $"/account/reset-password?email={Uri.EscapeDataString("a+b@example.com")}&token={Uri.EscapeDataString("to ken/+=")}&error=mismatch",
            Location(response));
    }

    [Fact]
    public async Task AnAddressNobodyHolds_IsFailedWithoutEchoingIt()
    {
        var response = await PostAsync("nobody-" + Guid.NewGuid().ToString("N") + "@example.com", "token", NewPassword);

        Assert.Equal("/account/reset-password?error=failed", Location(response));
    }

    [Fact]
    public async Task AGoodToken_SignsThePersonIn_ChangesThePassword_AndSignsTheOthersOut()
    {
        var (email, userId) = await SeedAsync();
        var token = await TokenAsync(email);

        var response = await PostAsync(email, token, NewPassword);

        Assert.Equal(FacetRoutes.Feed, Location(response));
        Assert.True(HasCookie(response, IdentityCookie));
        Assert.Contains(userId, _factory.Revoker.Revoked);
        Assert.True(await CheckPasswordAsync(email, NewPassword));
        Assert.False(await CheckPasswordAsync(email, OldPassword));
    }

    [Fact]
    public async Task AnAddressWithSpacesAround_IsStillTheSameAccount()
    {
        var (email, _) = await SeedAsync();
        var token = await TokenAsync(email);

        var response = await PostAsync("  " + email + " ", token, NewPassword);

        Assert.Equal(FacetRoutes.Feed, Location(response));
    }

    [Fact]
    public async Task NoConfirmationAtAll_IsNotAMismatch()
    {
        var (email, _) = await SeedAsync();
        var token = await TokenAsync(email);

        var response = await PostAsync(email, token, NewPassword, confirm: null);

        Assert.Equal(FacetRoutes.Feed, Location(response));
    }

    [Fact]
    public async Task AWeakPassword_KeepsTheFormWithTheAddressAndTheToken_AndChangesNothing()
    {
        var (email, userId) = await SeedAsync();
        var token = await TokenAsync(email);

        var response = await PostAsync(email, token, WeakPassword);

        Assert.Equal(FailedWith(email, token), Location(response));
        Assert.False(HasCookie(response, IdentityCookie));
        Assert.DoesNotContain(userId, _factory.Revoker.Revoked);
        Assert.True(await CheckPasswordAsync(email, OldPassword));
    }

    [Fact]
    public async Task AnUnreadableToken_IsTheSameFailedAnswer()
    {
        var (email, _) = await SeedAsync();

        var response = await PostAsync(email, "garbage", NewPassword);

        Assert.Equal(FailedWith(email, "garbage"), Location(response));
    }

    // The framework checks the age of a token on the real clock, so a link out of term cannot be made by moving the host's clock alone: the reset is refused for a weak password
    // while the clock the diagnosis reads is moved past the term. The control is the weak-password test above — the same request on the real clock is «failed», not «expired».
    [Fact]
    public async Task ALinkOutOfTerm_IsTheExpiredScreen()
    {
        var (email, _) = await SeedAsync();
        var token = await TokenAsync(email);
        _factory.Clock.Offset = TimeSpan.FromDays(3);
        try
        {
            var response = await PostAsync(email, token, WeakPassword);

            Assert.Equal("/account/reset-password?error=expired", Location(response));
        }
        finally
        {
            _factory.Clock.Offset = TimeSpan.Zero;
        }
    }

    [Fact]
    public async Task ALinkAlreadyUsed_IsTheUsedScreen()
    {
        var (email, _) = await SeedAsync();
        var token = await TokenAsync(email);
        var first = await PostAsync(email, token, NewPassword);
        Assert.Equal(FacetRoutes.Feed, Location(first));

        var again = await PostAsync(email, token, "Another!Pass2028");

        Assert.Equal("/account/reset-password?error=used", Location(again));
        Assert.True(await CheckPasswordAsync(email, NewPassword));
    }

    // An operator's lock is not disclosed by this door: the password is changed, the person is not signed in, and the answer is the plain «done» screen.
    [Fact]
    public async Task AnOperatorLockedAccount_GetsThePlainDoneScreen_AndNoCookie()
    {
        var (email, _) = await SeedAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var user = (await users.FindByEmailAsync(email))!;
            user.LockByOperator(AccountLockKind.Violation, "test");
            Assert.True((await users.UpdateAsync(user)).Succeeded);
        }

        var token = await TokenAsync(email);
        var response = await PostAsync(email, token, NewPassword);

        Assert.Equal("/account/reset-password?done=true", Location(response));
        Assert.False(HasCookie(response, IdentityCookie));
        Assert.True(await CheckPasswordAsync(email, NewPassword));
    }

    // The same answer for an ordinary lockout (too many wrong passwords): the password is changed, the person is not signed in by a reset.
    [Fact]
    public async Task ALockedOutAccount_GetsThePlainDoneScreen_AndNoCookie()
    {
        var (email, _) = await SeedAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var user = (await users.FindByEmailAsync(email))!;
            Assert.True((await users.SetLockoutEnabledAsync(user, true)).Succeeded);
            Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue)).Succeeded);
        }

        var token = await TokenAsync(email);
        var response = await PostAsync(email, token, NewPassword);

        Assert.Equal("/account/reset-password?done=true", Location(response));
        Assert.False(HasCookie(response, IdentityCookie));
        Assert.True(await CheckPasswordAsync(email, NewPassword));
    }

    private static string FailedWith(string email, string token) =>
        $"/account/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}&error=failed";

    private static string Location(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.OriginalString;
    }

    private static bool HasCookie(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
        && cookies.Any(c => c.StartsWith(name + "=", StringComparison.Ordinal));

    private async Task<(string Email, Guid UserId)> SeedAsync()
    {
        var n = Interlocked.Increment(ref _seed);
        var email = $"reset-{n}-{Guid.NewGuid():N}@example.com";
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        var created = await users.CreateAsync(user, OldPassword);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        return (email, user.Id);
    }

    private async Task<string> TokenAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return await users.GeneratePasswordResetTokenAsync((await users.FindByEmailAsync(email))!);
    }

    private async Task<bool> CheckPasswordAsync(string email, string password)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return await users.CheckPasswordAsync((await users.FindByEmailAsync(email))!, password);
    }

    private async Task<HttpResponseMessage> PostAsync(string email, string token, string password, string? confirm = "same")
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var form = new List<KeyValuePair<string, string>>
        {
            new("Email", email),
            new("Token", token),
            new("Password", password),
        };
        if (confirm is not null)
            form.Add(new("ConfirmPassword", confirm == "same" ? password : confirm));

        return await client.PostAsync("/account/reset-password", new FormUrlEncodedContent(form));
    }
}

public sealed class ResetPasswordDoorWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-reset-password-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-reset-password-" + Guid.NewGuid().ToString("N");

    public RecordingOtherSessionsRevoker Revoker { get; } = new();
    public OffsetClock Clock { get; } = new();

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
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            foreach (var descriptor in services
                         .Where(d => d.ServiceType == typeof(PlatformDbContext)
                                     || (d.ServiceType.IsGenericType
                                         && d.ServiceType.GetGenericArguments() is [var arg]
                                         && arg == typeof(PlatformDbContext)))
                         .ToList())
                services.Remove(descriptor);

            services.AddDbContext<PlatformDbContext>(options => options
                .UseInMemoryDatabase(_platformDbName)
                .UseInternalServiceProvider(inMemoryProvider));

            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // The revocation is OpenIddict's ExecuteUpdate, which this in-memory host cannot run: it is recorded here and proved against the token manager in OtherSessionsRevokerTests.
            services.RemoveAll<IOtherSessionsRevoker>();
            services.AddSingleton<IOtherSessionsRevoker>(Revoker);

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}

public sealed class RecordingOtherSessionsRevoker : IOtherSessionsRevoker
{
    public List<Guid> Revoked { get; } = [];

    public Task RevokeAsync(Guid userId, CancellationToken ct = default)
    {
        Revoked.Add(userId);
        return Task.CompletedTask;
    }
}

/// The system clock, moved by an offset a test sets and restores.
public sealed class OffsetClock : TimeProvider
{
    public TimeSpan Offset { get; set; }

    public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Offset;
}
