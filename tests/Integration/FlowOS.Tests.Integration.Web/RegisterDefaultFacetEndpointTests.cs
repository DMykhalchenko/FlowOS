using System.Net;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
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
/// End-to-end coverage for #1205: registration is the Student-first onboarding entry point.
/// A new account is granted only the Student role (no Host, no Studio tenant) and lands on
/// the discipline gate (/me/settings/disciplines) — onboarding is the settings gate (#1746,
/// supersedes the separate /onboarding/student wizard). Platform + Relationships
/// DbContexts run on EF in-memory so the test needs no container.
/// </summary>
public sealed class RegisterDefaultFacetEndpointTests : IDisposable
{
    private const string Email = "newcomer@flowos.local";
    private const string Phone = "+380501234567";

    private readonly RegisterFacetWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    // #5236 — registration is two phases now: the account is created only after an SMS code proves the
    // number. Every test below that wants an ACCOUNT has to walk both, so the walk lives here once.
    // Phase one on its own is asserted separately (PhaseOne_CreatesNoAccountYet) rather than folded in,
    // because "no account yet" is the claim this whole change exists to make.
    private async Task<HttpResponseMessage> CompleteRegistrationAsync(
        HttpClient client, string fullName, string email, string phone)
    {
        var phaseOne = await client.PostAsync("/account/register", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("FullName", fullName),
            new("Email", email),
            new("Password", "Str0ng!Passw0rd"),
            new("ConfirmPassword", "Str0ng!Passw0rd"),
            new("PhoneNumber", phone),
        ]));

        if (phaseOne.Headers.Location?.OriginalString.Contains("phase=code") != true)
            return phaseOne; // a refusal — the caller is asserting it

        var message = Assert.Single(_factory.Sms.Sent);
        var code = System.Text.RegularExpressions.Regex.Match(message.Text, @"\d{4,8}").Value;
        Assert.False(string.IsNullOrEmpty(code), $"no code in: {message.Text}");
        _factory.Sms.Sent.Clear();

        return await client.PostAsync("/account/register/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", code)]));
    }

    // The claim #5236 is about, stated on its own so it cannot be lost inside a helper: after phase one
    // the code has gone out and NO account exists yet.
    [Fact]
    public async Task PhaseOne_SendsTheCode_AndCreatesNoAccountYet()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.PostAsync("/account/register", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("FullName", "New Comer"),
            new("Email", Email),
            new("Password", "Str0ng!Passw0rd"),
            new("ConfirmPassword", "Str0ng!Passw0rd"),
            new("PhoneNumber", Phone),
        ]));

        Assert.Contains("phase=code", response.Headers.Location?.OriginalString);
        Assert.NotEmpty(_factory.Sms.Sent);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Null(await users.FindByEmailAsync(Email));
    }

    [Fact]
    public async Task Register_GrantsStudentOnly_NoStudio_RedirectsToDisciplineGate()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await CompleteRegistrationAsync(client, "New Comer", Email, Phone);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        // #2636 — the redirect carries a one-shot ?fos_evt=signup_complete that gtm-loader.js fires and
        // then strips from the URL. It lands on the same disciplines gate.
        Assert.Equal("/me/settings/disciplines?fos_evt=signup_complete", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByEmailAsync(Email);
        Assert.NotNull(user);
        Assert.Null(user!.TenantId);
        Assert.True(await userManager.IsInRoleAsync(user, FlowOSRoles.Student));
        Assert.False(await userManager.IsInRoleAsync(user, FlowOSRoles.Host));

        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.Tenants.CountAsync());
    }

    // #4788 made the phone mandatory here and this test asserted it was stored UNVERIFIED — its own
    // comment said why that mattered: "a number the person merely typed would count as proof of
    // itself". #5236 is that sentence taken seriously. The number is no longer merely typed: an SMS
    // code proves it before the account exists, so the account is now created with it CONFIRMED.
    //
    // The test is inverted deliberately and named for what it now claims. It was not wrong when it was
    // written — it pinned the behaviour of a door that had no channel behind it. It would be wrong to
    // leave it green by weakening the door.
    [Fact]
    public async Task Register_StoresThePhone_Confirmed()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        await CompleteRegistrationAsync(client, "New Comer", Email, "+38 (050) 123-45-67");

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByEmailAsync(Email);

        Assert.NotNull(user);
        // Normalized by the same PhoneNumber value object the settings editor uses, so the two doors
        // cannot store the same number in two shapes.
        Assert.Equal("+380501234567", user!.PhoneNumber);
        Assert.True(user.PhoneNumberConfirmed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-phone")]
    public async Task Register_WithoutAUsablePhone_IsRefused_AndCreatesNoAccount(string phone)
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.PostAsync("/account/register", new FormUrlEncodedContent(
        [
            new("FullName", "New Comer"),
            new("Email", Email),
            new("Password", "Str0ng!Passw0rd"),
            new("ConfirmPassword", "Str0ng!Passw0rd"),
            new("PhoneNumber", phone),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/register?error=", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.Null(await userManager.FindByEmailAsync(Email));
    }

    // #5205 review (Tesseract) — `display_name` is `character varying(200) NOT NULL`
    // (20260616140142_InitRelationshipsSchema) and nothing between this public form and that column
    // checked the length: a longer name passed every validation, reached StudentProfile.Provision, and
    // died as a DbUpdateException — a 500 on an unauthenticated door. Exactly 200 is the control, so the
    // refusal is the LENGTH and not the shape of the value.
    [Fact]
    public async Task Register_WithANameLongerThanTheColumn_IsRefused_AndCreatesNoAccount()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.PostAsync("/account/register", new FormUrlEncodedContent(
        [
            new("FullName", new string('%', 201)),
            new("Email", Email),
            new("Password", "Str0ng!Passw0rd"),
            new("ConfirmPassword", "Str0ng!Passw0rd"),
            new("PhoneNumber", Phone),
        ]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("error=display_name_too_long", response.Headers.Location?.OriginalString);

        using (var refused = _factory.Services.CreateScope())
        {
            var users = refused.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            Assert.Null(await users.FindByEmailAsync(Email));
        }

        var accepted = await CompleteRegistrationAsync(client, new string('%', 200), Email, Phone);

        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.DoesNotContain("error=", accepted.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        Assert.NotNull(await userManager.FindByEmailAsync(Email));
    }

    // #4788 — a rejected submit must not eat the invitation. The token is spent only when the account
    // exists (#2168), so a validation failure has not spent it — but it lived only in the form's hidden
    // field and the redirect dropped it, leaving someone who arrived from a studio's invite link and
    // mistyped their phone to resubmit successfully as a student of NOBODY, still holding a token that
    // looks unused. Harmless while the only rejections were a duplicate email or a weak password; this
    // issue adds an easy one.
    [Fact]
    public async Task Register_RejectedForBadPhone_CarriesTheInvitationBack()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.PostAsync("/account/register", new FormUrlEncodedContent(
        [
            new("FullName", "Invited Person"),
            new("Email", Email),
            new("Password", "Str0ng!Passw0rd"),
            new("ConfirmPassword", "Str0ng!Passw0rd"),
            new("PhoneNumber", "not-a-phone"),
            new("Invite", "invite-token-abc123"),
        ]));

        var location = response.Headers.Location?.OriginalString;
        Assert.Contains("invite=invite-token-abc123", location);
        // The control: the other prefills come back too, so this asserts the invite specifically rather
        // than that the redirect carries any query at all.
        Assert.Contains("phone=not-a-phone", location);
    }

    // #3665 — the account used to be created with EmailConfirmed = false and nothing ever tried to change
    // that: no token was ever generated, so the receiver (/account/confirm-email) was permanently
    // unreachable from registration. This proves the whole loop end to end — a token IS generated on
    // register, IS handed to the mailer, and following the link the mailer would have sent (via the real
    // ConfirmEmailAsync/HandleVerifyEmail path) actually flips EmailConfirmed.
    [Fact]
    public async Task Register_GeneratesAConfirmationToken_AndTheLinkItWouldMailActuallyConfirms()
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        await CompleteRegistrationAsync(client, "New Comer", Email, Phone);

        var mailer = (RecordingEmailConfirmationMailer)_factory.Services.GetRequiredService<IEmailConfirmationMailer>();
        var call = Assert.Single(mailer.Calls);
        Assert.Equal(Email, call.Email);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByEmailAsync(Email);
        Assert.NotNull(user);
        Assert.False(user!.EmailConfirmed);
        Assert.Equal(user.Id.ToString(), call.UserId);

        var confirmed = await userManager.ConfirmEmailAsync(user, call.Token);
        Assert.True(confirmed.Succeeded);
        Assert.True((await userManager.FindByEmailAsync(Email))!.EmailConfirmed);
    }
}

// Records every call instead of hitting a real (unconfigured, in this test host) SMTP transport — the
// same role FakePaymentProviderCredentialResolver etc. play elsewhere: a seam this test can assert on.
internal sealed class RecordingEmailConfirmationMailer : IEmailConfirmationMailer
{
    public List<(string Email, string UserId, string Token)> Calls { get; } = [];

    public Task<bool> SendAsync(string email, string userId, string token, string baseUrl, CancellationToken cancellationToken)
    {
        Calls.Add((email, userId, token));
        return Task.FromResult(true);
    }
}

internal sealed class RegisterFacetWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-register-facet-tests", Guid.NewGuid().ToString("N"));

    /// #5236 — registration now sends an SMS code in phase one. Captured rather than sent: the real
    /// TurboSMS sender reports IsConfigured = false in a test host, which makes the handler throw and
    /// the door refuse before it ever reaches the code step — so without this every test here would be
    /// measuring an unconfigured provider instead of registration.
    public CapturingSmsSender Sms { get; } = new();

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");
    private readonly string _relationshipsDbName = "relationships-" + Guid.NewGuid().ToString("N");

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
            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);

            // See MediaServingEndpointTests: error renders need a writable DataProtection key path.
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // Run every DbContext the registration flow touches on EF in-memory so the test needs
            // no Postgres container: PlatformDbContext (Identity + Tenants) and RelationshipsDbContext
            // (ActivateStudentFacetHandler persists the Student facet here — #1269). A dedicated
            // internal service provider avoids the "single database provider" clash with the
            // still-registered Npgsql provider; swapping also drops the OpenIddict-registered
            // IDbContextOptionsConfiguration<PlatformDbContext> (its options.UseOpenIddict()
            // ReplaceService is incompatible with the isolated provider; OpenIddict entities still
            // map via PlatformDbContext.OnModelCreating). See ActivateHostEndpointTests.
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            SwapToInMemory<PlatformDbContext>(services, inMemoryProvider, _platformDbName);
            SwapToInMemory<RelationshipsDbContext>(services, inMemoryProvider, _relationshipsDbName);

            // #3665 — a singleton recording fake in place of the real (unconfigured, in this test host)
            // SMTP-backed mailer, so the confirmation-email assertion doesn't depend on Email:Host.
            services.RemoveAll<IEmailConfirmationMailer>();
            services.AddSingleton<IEmailConfirmationMailer, RecordingEmailConfirmationMailer>();
        });
    }

    private static void SwapToInMemory<TContext>(
        IServiceCollection services, IServiceProvider inMemoryProvider, string dbName)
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

        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase(dbName)
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
