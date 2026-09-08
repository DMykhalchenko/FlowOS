// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Account;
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

/// <summary>
/// #5249 — the email recovery door, the instance that was actually MEASURED. Its body was already
/// constant for a registered and an unregistered address; its duration was not, because the token and
/// the SMTP round-trip happened on the request thread and only when the account existed. Measured
/// 2026-09-08 from outside staging, through the same CDN a stranger reaches, seven interleaved pairs of
/// <c>POST /account/forgot-password</c>: a median of 0.53s registered against 0.16s unregistered, with
/// no reading of either set falling inside the other's range.
///
/// These tests assert the SHAPE that closes it, never a duration — a timing assertion here would
/// measure the build agent rather than the door. The door must finish its response having sent nothing,
/// so a registered and an unregistered address differ by the one lookup they both perform. Draining is
/// the control that keeps the registered case from passing on a door that merely stopped sending.
/// </summary>
public sealed class ForgotPasswordDoorDefersTheSendTests : IClassFixture<ForgotPasswordDoorWebFactory>
{
    private readonly ForgotPasswordDoorWebFactory _factory;

    public ForgotPasswordDoorDefersTheSendTests(ForgotPasswordDoorWebFactory factory)
    {
        _factory = factory;
        _factory.Mailer.Calls.Clear();
        _factory.Deferred.Clear();
    }

    [Fact]
    public async Task ARegisteredAddress_IsAnsweredBeforeAnythingIsSent_AndTheLetterFollows()
    {
        const string email = "deferred-send@flowos.test";
        await CreateAccountAsync("+380671234901", email);

        using var client = NewClient();
        var response = await PostAsync(client, email);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/forgot-password?sent=true", response.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Mailer.Calls);
        Assert.Equal(1, _factory.Deferred.PendingCount);

        await _factory.DrainDeferredAsync();

        Assert.Single(_factory.Mailer.Calls);
        Assert.Equal(email, _factory.Mailer.Calls[0].Email);
    }

    [Fact]
    public async Task AnUnregisteredAddress_ReachesTheSameAnswer_AndQueuesNothingToDistinguishIt()
    {
        using var client = NewClient();
        var response = await PostAsync(client, "nobody-here@flowos.test");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/forgot-password?sent=true", response.Headers.Location!.OriginalString);
        Assert.Equal(0, _factory.Deferred.PendingCount);

        await _factory.DrainDeferredAsync();
        Assert.Empty(_factory.Mailer.Calls);
    }

    /// The pair, in one test, because the claim is about the DIFFERENCE between the two branches rather
    /// than about either one alone: after both posts the responses are byte-identical, and every piece
    /// of work that only one of them causes is sitting in the queue rather than behind the redirect.
    [Fact]
    public async Task BothAddresses_GetTheSameAnswer_WithNoSendBehindEither()
    {
        const string registered = "both-branches@flowos.test";
        await CreateAccountAsync("+380671234902", registered);

        using var client = NewClient();

        var registeredResponse = await PostAsync(client, registered);
        var unregisteredResponse = await PostAsync(client, "both-branches-nobody@flowos.test");

        Assert.Equal(registeredResponse.StatusCode, unregisteredResponse.StatusCode);
        Assert.Equal(
            registeredResponse.Headers.Location!.OriginalString,
            unregisteredResponse.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Mailer.Calls);
    }

    /// The phone is the account key (DEC-116/#5135), so an account is created by number and merely
    /// CARRIES the address this door looks up.
    private async Task CreateAccountAsync(string phone, string email)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        if (await users.FindByEmailAsync(email) is not null)
            return;

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone), email);
        var result = await users.CreateAsync(user, "Passw0rd!2026");
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    private HttpClient NewClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string email) =>
        client.PostAsync(
            "/account/forgot-password",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("Email", email)]));
}

public sealed class RecordingPasswordResetMailer : IPasswordResetMailer
{
    public List<(string Email, string Token)> Calls { get; } = [];

    public Task<bool> SendAsync(string email, string token, string baseUrl, CancellationToken cancellationToken)
    {
        Calls.Add((email, token));
        return Task.FromResult(true);
    }
}

public sealed class ForgotPasswordDoorWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-forgot-password-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-forgot-password-" + Guid.NewGuid().ToString("N");

    public RecordingPasswordResetMailer Mailer { get; } = new();
    public RecordingDeferredWork Deferred { get; } = new();

    /// Runs what the door deferred, in a scope of its own — where the real queue runs it, and after the
    /// response, which is the whole point.
    public async Task DrainDeferredAsync()
    {
        using var scope = Services.CreateScope();
        await Deferred.RunAllAsync(scope.ServiceProvider, CancellationToken.None);
    }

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

            // The real mailer is SMTP-backed and unconfigured in this host, so without a fake these
            // tests would be measuring a failing transport rather than WHEN the door reaches for one.
            services.RemoveAll<IPasswordResetMailer>();
            services.AddSingleton<IPasswordResetMailer>(Mailer);

            services.RemoveAll<IDeferredWork>();
            services.AddSingleton<IDeferredWork>(Deferred);
        });
    }
}
