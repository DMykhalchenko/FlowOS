using System;
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3228 — wiring regression for #3225: a NEW account created through the social-signup doors must be
/// provisioned as a Student (Student role + StudentProfile row) and must NOT get a studio tenant.
/// Before #3225 these doors called ProvisionStudioForUserAsync, so the account had a Host tenant but no
/// StudentProfile, and the student disciplines onboarding gate then threw student.profile_not_found.
/// The provisioning handler itself is covered by ActivateStudentFacetHandlerTests; this pins the
/// CALLBACK wiring, which requires a completed external login — supplied here by
/// <see cref="FakeExternalAuthHandler"/>.
///
/// #4821 changed the shape of all three doors below: none of them creates the account directly any
/// more. Each redirects to the phone interstitial (GET /account/complete-phone-signup), and the account
/// is created only once HandleCompletePhoneSignup (POST /account/complete-phone-signup) receives a
/// phone number — mirroring the two-step shape HandleCompleteFacebookSignup already had for a missing
/// email. Every test here is therefore two requests on the SAME client: the door, then the phone step,
/// both carrying the same FakeExternalAuthHandler headers (the external cookie is header-driven in this
/// harness, not persisted between requests — see FakeExternalAuthHandler's own doc comment).
///
/// Scope: HandleGoogleCallback (GET /account/google-callback), HandleFacebookCallback's with-email
/// new-account branch (GET /account/facebook-callback), and HandleCompleteFacebookSignup
/// (POST /account/complete-facebook-signup) chained into HandleCompletePhoneSignup — all three
/// social-signup doors route new accounts through ProvisionStudentForNewUserAsync exactly once, at the
/// phone step. The Facebook with-email branch was the third door #3225 missed; #3263 closed it.
/// </summary>
public sealed class SocialSignupProvisioningTests : IDisposable
{
    private const string ValidPhone = "+380501234567";

    private readonly SocialSignupWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task GoogleCallback_NewAccount_RoutesToPhoneStep_ThenProvisionsStudent_NotStudio()
    {
        const string email = "new-google-user@flowos.local";

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/google-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-3228");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Google User");

        var callbackResponse = await client.SendAsync(callback);

        // #4821 — no account yet: routed to the phone interstitial, not into the app.
        Assert.Equal(HttpStatusCode.Redirect, callbackResponse.StatusCode);
        var callbackLocation = callbackResponse.Headers.Location?.OriginalString;
        Assert.NotNull(callbackLocation);
        Assert.StartsWith("/account/complete-phone-signup?", callbackLocation);
        Assert.DoesNotContain("email=", callbackLocation); // Google's claim already carries it.

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            // Email sent as an empty field, matching the real form: CompletePhoneSignupPage always
            // renders the hidden Email input (see its razor markup), even when there is nothing to put
            // in it — a field entirely ABSENT from the post (vs. present-but-empty) 400s at the
            // framework's own FromForm binding stage, before this handler ever runs.
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Google");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "google-key-3228");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Google User");

        var phoneResponse = await client.SendAsync(phoneRequest);

        Assert.Equal(HttpStatusCode.Redirect, phoneResponse.StatusCode);
        Assert.Equal("/feed", phoneResponse.Headers.Location?.OriginalString);

        await AssertProvisionedAsStudentAsync(email, ValidPhone);
    }

    [Fact]
    public async Task FacebookCallback_NewAccountWithEmail_RoutesToPhoneStep_ThenProvisionsStudent_NotStudio()
    {
        const string email = "new-facebook-email-user@flowos.local";

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // The common case: Facebook shares an email, so the callback reaches the with-email
        // new-account branch directly. #3263: this branch used to call ProvisionStudioForUserAsync,
        // silently making the newcomer a studio host; #4821 changed it from creating the account
        // outright to routing through the phone interstitial first.
        var callback = new HttpRequestMessage(HttpMethod.Get, "/account/facebook-callback?returnUrl=%2Ffeed");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        callback.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-3263");
        callback.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        callback.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Facebook Email User");

        var callbackResponse = await client.SendAsync(callback);

        Assert.Equal(HttpStatusCode.Redirect, callbackResponse.StatusCode);
        var callbackLocation = callbackResponse.Headers.Location?.OriginalString;
        Assert.NotNull(callbackLocation);
        Assert.StartsWith("/account/complete-phone-signup?", callbackLocation);

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            // Email sent as an empty field, matching the real form: CompletePhoneSignupPage always
            // renders the hidden Email input (see its razor markup), even when there is nothing to put
            // in it — a field entirely ABSENT from the post (vs. present-but-empty) 400s at the
            // framework's own FromForm binding stage, before this handler ever runs.
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", string.Empty),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-3263");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.EmailHeader, email);
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Facebook Email User");

        var phoneResponse = await client.SendAsync(phoneRequest);

        Assert.Equal(HttpStatusCode.Redirect, phoneResponse.StatusCode);
        Assert.Equal("/feed", phoneResponse.Headers.Location?.OriginalString);

        await AssertProvisionedAsStudentAsync(email, ValidPhone);
    }

    [Fact]
    public async Task CompleteFacebookSignup_NewAccount_ChainsToPhoneStep_ThenProvisionsStudent_NotStudio()
    {
        const string email = "new-facebook-user@flowos.local";

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Facebook withheld the email at the provider, so it arrives via the completion form rather
        // than an external claim; the external login carries only the provider key + name.
        var emailStep = new HttpRequestMessage(HttpMethod.Post, "/account/complete-facebook-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("Email", email),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        emailStep.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        emailStep.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-3228");
        emailStep.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Facebook User");

        var emailStepResponse = await client.SendAsync(emailStep);

        // #4821 — chained into the phone interstitial, carrying the just-typed email as a hidden field
        // (it never went through a provider claim HandleCompletePhoneSignup could re-read).
        Assert.Equal(HttpStatusCode.Redirect, emailStepResponse.StatusCode);
        var emailStepLocation = emailStepResponse.Headers.Location?.OriginalString;
        Assert.NotNull(emailStepLocation);
        Assert.StartsWith("/account/complete-phone-signup?", emailStepLocation);
        Assert.Contains($"email={Uri.EscapeDataString(email)}", emailStepLocation);

        var phoneRequest = new HttpRequestMessage(HttpMethod.Post, "/account/complete-phone-signup")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("PhoneNumber", ValidPhone),
                new KeyValuePair<string, string>("Email", email),
                new KeyValuePair<string, string>("ReturnUrl", "/feed"),
            ]),
        };
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderHeader, "Facebook");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.ProviderKeyHeader, "facebook-key-3228");
        phoneRequest.Headers.Add(FakeExternalAuthHandler.NameHeader, "New Facebook User");

        var phoneResponse = await client.SendAsync(phoneRequest);

        Assert.Equal(HttpStatusCode.Redirect, phoneResponse.StatusCode);
        Assert.Equal("/feed", phoneResponse.Headers.Location?.OriginalString);

        await AssertProvisionedAsStudentAsync(email, ValidPhone);
    }

    private async Task AssertProvisionedAsStudentAsync(string email, string expectedPhone)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await userManager.FindByEmailAsync(email);
        Assert.NotNull(user);

        // The regression: a Student, never a studio owner.
        Assert.Null(user!.TenantId);
        Assert.True(await userManager.IsInRoleAsync(user, FlowOSRoles.Student));

        // #4821 — the whole point of the interstitial: the account never exists without a phone.
        Assert.Equal(expectedPhone, user.PhoneNumber);
        Assert.False(user.PhoneNumberConfirmed);

        var profiles = scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>();
        var profile = await profiles.FindByActorAsync(PlatformActorId.From(user.Id), CancellationToken.None);
        Assert.NotNull(profile);

        // No tenant should exist at all — provisioning never went through the studio path.
        var platform = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await platform.Tenants.CountAsync());
    }
}

internal sealed class SocialSignupWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-social-signup-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");
    private readonly string _relationshipsDbName = "relationships-" + Guid.NewGuid().ToString("N");

    // PlatformDbContext and RelationshipsDbContext both bind the "Platform" connection string in
    // production; a Google/Facebook new-account callback writes the Identity user (Platform) and the
    // StudentProfile (Relationships), so both must run on EF in-memory. No container required.
    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Relationships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            ReplaceWithInMemory<PlatformDbContext>(services, _platformDbName);
            ReplaceWithInMemory<RelationshipsDbContext>(services, _relationshipsDbName);

            // Point Identity's external-login cookie scheme at the fake handler so a completed
            // external login can be presented via request headers (see FakeExternalAuthHandler).
            services.AddTransient<FakeExternalAuthHandler>();
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                if (options.SchemeMap.TryGetValue(IdentityConstants.ExternalScheme, out var scheme))
                    scheme.HandlerType = typeof(FakeExternalAuthHandler);
            });
        });
    }

    private static void ReplaceWithInMemory<TContext>(IServiceCollection services, string databaseName)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(TContext)
                        || (d.ServiceType.IsGenericType
                            && d.ServiceType.GetGenericArguments() is [var arg]
                            && arg == typeof(TContext)))
            .ToList();
        foreach (var descriptor in descriptors)
            services.Remove(descriptor);

        var inMemoryProvider = new ServiceCollection()
            .AddEntityFrameworkInMemoryDatabase()
            .BuildServiceProvider();
        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase(databaseName)
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
