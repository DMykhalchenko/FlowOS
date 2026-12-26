using System.Net;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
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
/// End-to-end coverage for #1205, rewritten for DEC-121 (its SMS-only ruling 2 is DEC-122's): registration is the Student-first onboarding
/// entry point, and since #5236 it happens at the ONE door — a phone number and a code, nothing else.
/// A new account is granted only the Student role (no Host, no Studio tenant) and lands on the
/// new-account profile gate, then the discipline gate (#1746, superseding the /onboarding/student
/// wizard). Platform + Relationships DbContexts run on EF in-memory so the test needs no container.
/// </summary>
public sealed class RegisterDefaultFacetEndpointTests(RegisterFacetWebFactory factory) : IClassFixture<RegisterFacetWebFactory>
{
    private const string Email = "newcomer@flowos.local";
    private const string Phone = "+380501234567";

    private readonly RegisterFacetWebFactory _factory = Fresh(factory);

    // One host per class (#5256) means every recording double is a singleton across the whole class, so
    // what a previous [Fact] made one record is still there. Cleared per test, where isolation belongs.
    //
    // The SMS sink belongs here for the same reason the mailer does, and it was the half that got left
    // out: WalkTheDoorAsync clears it mid-walk, but only on the path where step one actually issued a
    // code, so every refusal case and every test that posts step one directly left its message behind.
    // The next test's `Assert.Single(_factory.Sms.Sent)` then read a collection of 2, then 3, then 4 —
    // five failures on a fully green tree, in tests that had not been touched (measured on run
    // 34067012476, and the accumulation is visible in the assertion messages themselves).
    private static RegisterFacetWebFactory Fresh(RegisterFacetWebFactory factory)
    {
        ((RecordingEmailConfirmationMailer)factory.Services.GetRequiredService<IEmailConfirmationMailer>())
            .Calls.Clear();
        factory.Sms.Sent.Clear();
        return factory.ResetPlatformStore();
    }


    /// Both steps of the door. Step one on its own is asserted separately
    /// (<see cref="StepOne_SendsTheCode_AndCreatesNoAccountYet"/>) rather than folded in, because "no
    /// account yet" is the claim this whole change exists to make.
    private async Task<HttpResponseMessage> WalkTheDoorAsync(HttpClient client, string phone, string? invite = null)
    {
        var fields = new List<KeyValuePair<string, string>> { new("PhoneNumber", phone) };
        if (invite is not null)
            fields.Add(new KeyValuePair<string, string>("Invite", invite));

        var stepOne = await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(fields));

        if (stepOne.Headers.Location?.OriginalString.Contains("phase=code") != true)
            return stepOne; // a refusal — the caller is asserting it

        var message = Assert.Single(_factory.Sms.Sent);
        var code = System.Text.RegularExpressions.Regex.Match(message.Text, @"\d{4,8}").Value;
        Assert.False(string.IsNullOrEmpty(code), $"no code in: {message.Text}");
        _factory.Sms.Sent.Clear();

        return await client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", code)]));
    }

    private HttpClient NewClient() => _factory.CreateClient(
        new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task<FlowOSUser?> FindByPhoneAsync(string phone)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByNameAsync(phone);
    }

    // The claim #5236 is about, stated on its own so it cannot be lost inside a helper: after step one
    // the code has gone out and NO account exists yet.
    [Fact]
    public async Task StepOne_SendsTheCode_AndCreatesNoAccountYet()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("PhoneNumber", Phone)]));

        Assert.Contains("phase=code", response.Headers.Location?.OriginalString);
        Assert.NotEmpty(_factory.Sms.Sent);
        Assert.Null(await FindByPhoneAsync(Phone));
    }

    [Fact]
    public async Task TheDoor_GrantsStudentOnly_NoStudio_AndLandsOnTheProfileGate()
    {
        using var client = NewClient();

        var response = await WalkTheDoorAsync(client, Phone);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        // DEC-121 — the profile gate collects what the door stopped asking for (the name, and
        // optionally a recovery email), and #2636's one-shot ?fos_evt=signup_complete still rides along
        // for the conversion event. Disciplines come after it.
        Assert.Equal(
            "/settings?active=profile&gate=new-account&fos_evt=signup_complete",
            response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByNameAsync(Phone);
        Assert.NotNull(user);
        Assert.Null(user!.TenantId);
        Assert.True(await userManager.IsInRoleAsync(user, FlowOSRoles.Student));
        Assert.False(await userManager.IsInRoleAsync(user, FlowOSRoles.Host));

        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        Assert.Equal(0, await db.Tenants.CountAsync());
    }

    // #4788 made the phone mandatory and this test asserted it was stored UNVERIFIED — its own comment
    // said why that mattered: "a number the person merely typed would count as proof of itself". #5236
    // is that sentence taken seriously, and DEC-121 removed every other way in: the number cannot be
    // merely typed here, because the account does not exist until a code proves it.
    [Fact]
    public async Task TheDoor_StoresThePhone_Confirmed_AndNormalized()
    {
        using var client = NewClient();

        await WalkTheDoorAsync(client, "+38 (050) 123-45-67");

        var user = await FindByPhoneAsync(Phone);
        Assert.NotNull(user);
        // Normalized by the same AccountPhoneKey every other door uses, so two doors cannot store the
        // same number in two shapes.
        Assert.Equal(Phone, user!.PhoneNumber);
        Assert.True(user.PhoneNumberConfirmed);
        // Neither is collected at the door any more — both are reserve authenticators (DEC-116 (ruling 3 is DEC-117's)),
        // offered by the gate this redirect lands on.
        Assert.Null(user.Email);
        Assert.Null(user.PasswordHash);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-phone")]
    public async Task WithoutAUsablePhone_TheDoorRefuses_AndSendsNoCode(string phone)
    {
        using var client = NewClient();

        var response = await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("PhoneNumber", phone)]));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/sign-in?", response.Headers.Location?.OriginalString);
        Assert.Contains("error=phone_number_", response.Headers.Location?.OriginalString);
        // No SMS is bought for a number that cannot be dialled.
        Assert.Empty(_factory.Sms.Sent);
    }

    // #4788 — a rejected submit must not eat the invitation. The token is spent only when the account
    // exists (#2168), so a refusal has not spent it — but it lived only in the form's hidden field and
    // the redirect dropped it, leaving someone who arrived from a studio's invite link and mistyped
    // their number to resubmit successfully as a student of NOBODY.
    [Fact]
    public async Task RejectedForABadPhone_TheDoorCarriesTheInvitationBack()
    {
        using var client = NewClient();

        var response = await client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("PhoneNumber", "not-a-phone"),
            new("Invite", "invite-token-abc123"),
        ]));

        var location = response.Headers.Location?.OriginalString;
        Assert.Contains("invite=invite-token-abc123", location);
        // The control: the redirect still carries a query (the invite), so the absence below is not an empty address.
        // #11915 — the number is not in it: an address is written to history, logs and the Referer.
        Assert.DoesNotContain("phone=", location);
        Assert.DoesNotContain("not-a-phone", location);
    }

    // #13550 — the gate asks for the name alone: the surname joins it, and an address posted by an old page is ignored.
    [Fact]
    public async Task TheProfileGate_JoinsTheSurname_AndTakesNoEmail()
    {
        using var client = NewClient();
        await WalkTheDoorAsync(client, Phone);

        // #5737 — the name is public once a teacher facet exists, so an address is refused in either field.
        foreach (var (first, last) in new[] { ("someone@example.com", "Коваль"), ("Олена", "someone@example.com") })
        {
            var refused = await client.PostAsync("/account/complete-profile", new FormUrlEncodedContent(
                [new KeyValuePair<string, string>("DisplayName", first), new("LastName", last)]));

            Assert.Contains("error=display_name_looks_like_email", refused.Headers.Location?.OriginalString);
        }

        var gate = await client.PostAsync("/account/complete-profile", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("DisplayName", " Олена "),
            new("LastName", "Коваль"),
            new("Email", Email),
        ]));

        Assert.Equal("/me/settings/disciplines", gate.Headers.Location?.OriginalString);
        Assert.Empty(((RecordingEmailConfirmationMailer)_factory.Services.GetRequiredService<IEmailConfirmationMailer>()).Calls);

        using var scope = _factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByNameAsync(Phone);
        Assert.NotNull(user);
        Assert.Null(user!.Email);
        var profile = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Student.IStudentClient>()
            .GetOwnProfileAsync(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(user.Id), CancellationToken.None);
        Assert.Equal("Олена Коваль", profile?.DisplayName);
    }

    // #5205 review (Tesseract) — `display_name` is `character varying(200) NOT NULL` and nothing
    // between the form and that column checked the length: a longer name passed every validation and
    // died as a DbUpdateException. The check moved with the field: the door no longer asks for a name,
    // the gate does. Exactly 200 is the control, so the refusal is the LENGTH and not the shape.
    [Fact]
    public async Task TheProfileGate_RefusesANameLongerThanTheColumn()
    {
        using var client = NewClient();
        await WalkTheDoorAsync(client, Phone);

        var refused = await client.PostAsync("/account/complete-profile", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("DisplayName", new string('%', 201))]));

        Assert.Contains("error=display_name_too_long", refused.Headers.Location?.OriginalString);

        var accepted = await client.PostAsync("/account/complete-profile", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("DisplayName", new string('%', 200))]));

        Assert.Equal("/me/settings/disciplines", accepted.Headers.Location?.OriginalString);
    }

    // The name is the one thing the gate will not let past — until it is given, the person is named
    // after their own phone number, which is the defect #5205 fixed for the email address.
    [Fact]
    public async Task TheProfileGate_RefusesAnEmptyName()
    {
        using var client = NewClient();
        await WalkTheDoorAsync(client, Phone);

        var response = await client.PostAsync("/account/complete-profile", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("DisplayName", "   ")]));

        Assert.Contains("error=display_name_required", response.Headers.Location?.OriginalString);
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

public sealed class RegisterFacetWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-register-facet-tests", Guid.NewGuid().ToString("N"));

    /// #5236 — registration now sends an SMS code in phase one. Captured rather than sent: the real
    /// TurboSMS sender reports IsConfigured = false in a test host, which makes the handler throw and
    /// the door refuse before it ever reaches the code step — so without this every test here would be
    /// measuring an unconfigured provider instead of registration.
    public CapturingSmsSender Sms { get; } = new();

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");
    private readonly string _practitionerDbName = "practitioner-register-" + Guid.NewGuid().ToString("N");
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
            // #5236 — the profile gate renames BOTH facets (AccountEndpoints.RenameFacetsAsync), so the
            // practitioner side is reached even for an account that has no practitioner profile. Left on
            // Npgsql it does not answer "no such profile" — it throws `ConnectionString property has not
            // been initialized`, which is not a domain error and so is not caught, and the gate 500s.
            SwapToInMemory<PractitionerDbContext>(services, inMemoryProvider, _practitionerDbName);

            // #3665 — a singleton recording fake in place of the real (unconfigured, in this test host)
            // SMTP-backed mailer, so the confirmation-email assertion doesn't depend on Email:Host.
            // This host has no ContentHub database; the resolver over it is covered by the booking door tests.
            services.RemoveAll<FlowOS.Web.Booking.IPlatformConsentResolver>();
            services.AddSingleton<FlowOS.Web.Booking.IPlatformConsentResolver, EditionsInForce>();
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

// Stands for published editions 3 (terms) and 2 (privacy), so a test can tell them apart.
internal sealed class EditionsInForce : FlowOS.Web.Booking.IPlatformConsentResolver
{
    public Task<FlowOS.Modules.Booking.Domain.ValueObjects.ConsentRecord?> ResolveAsync(
        FlowOS.Modules.Booking.Domain.ValueObjects.ConsentChannel channel, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => Task.FromResult<FlowOS.Modules.Booking.Domain.ValueObjects.ConsentRecord?>(new(3, 2, nowUtc, channel));
}
