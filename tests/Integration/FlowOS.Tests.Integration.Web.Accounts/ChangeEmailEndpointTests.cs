// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Web.Account;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5015 — a live support case (tenant sintez, 2026-09-03): a host registered with an address she does not
/// read, the confirmation letter was delivered correctly to it, and nothing in the product let her or
/// anyone correct the address or ask for the letter again. These tests cover the two doors that closed
/// that gap, and in particular the one claim whose failure would be silent.
/// </summary>
public sealed class ChangeEmailEndpointTests(ChangeEmailWebFactory factory) : IClassFixture<ChangeEmailWebFactory>
{
    private const string Pw = "Correct!Horse#2026";

    private readonly ChangeEmailWebFactory _factory = Fresh(factory);

    // The account-email limiter partitions on the user-id claim and falls back to the CLIENT IP when the
    // request carries none (SecurityExtensions, "account-email") — and with one host per class that
    // fallback is one allowance for every test in the file. Its own source address per test keeps each
    // [Fact] spending only what it spends itself.
    private readonly string _sourceIp = $"198.51.100.{Interlocked.Increment(ref _sourceIpCounter) % 250 + 1}";

    private static int _sourceIpCounter;

    private static ChangeEmailWebFactory Fresh(ChangeEmailWebFactory factory)
    {
        factory.Mailer.Reset();
        return factory.ResetPlatformStore();
    }


    // THE test of this file, and #5135 REVERSED its answer. It used to assert that the user name moves
    // with the address, because the user name WAS the address and sign-in resolves by it. The account key
    // is the phone now (DEC-116/DEC-117), so the same reasoning gives the opposite requirement: moving the
    // address into the user name would destroy the key, and the person could then sign in by neither.
    //
    // Sign-in is still what is being measured, and still through the lookup it actually performs
    // (FindByNameAsync) rather than through the stored field, which can be right while the normalized
    // index the query uses is stale.
    [Fact]
    public async Task ChangingEmail_LeavesTheAccountKeyAlone_SoSignInStillFindsTheAccount()
    {
        var userId = await SeedUserAsync("old@flowos.local", confirmed: true, password: Pw);
        var key = SeedPhones.For("old@flowos.local").Value;

        var response = await PostAsync(userId, "/account/change-email",
            ("Email", "new@flowos.local"), ("CurrentPassword", Pw));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("ok=email", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        // The key still resolves — this is the assertion that fails if the address is written into it.
        var byKey = await userManager.FindByNameAsync(key);
        Assert.NotNull(byKey);
        Assert.Equal(userId, byKey.Id);
        Assert.Equal("new@flowos.local", byKey.Email);

        // Control, so a green run cannot come from the address simply being ignored: the NEW address
        // resolves and the old one no longer does.
        var byEmail = await userManager.FindByEmailAsync("new@flowos.local");
        Assert.NotNull(byEmail);
        Assert.Equal(userId, byEmail.Id);
        Assert.Null(await userManager.FindByEmailAsync("old@flowos.local"));
    }

    // DEC-432 / owner ruling C (#12166) — an e-mail that IS the account key is fixed at birth: writing a new one would leave the key on the
    // old address and fail the confirmed-key gate. Refused, nothing written, no letter sent. The phone-keyed test above is the control.
    [Fact]
    public async Task ChangingTheEmail_ThatIsTheAccountKey_IsRefused_AndNothingMoves()
    {
        Guid userId;
        using (var seed = _factory.Services.CreateScope())
        {
            var users = seed.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var user = FlowOSUser.CreateEmailKeyedUser("key@flowos.local", signedUpWith: SignInWay.Google);
            var created = await users.CreateAsync(user, Pw);
            Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
            userId = user.Id;
        }

        var response = await PostAsync(userId, "/account/change-email", ("Email", "other@flowos.local"), ("CurrentPassword", Pw));

        Assert.Contains("error=email_is_key", response.Headers.Location?.OriginalString);
        using var scope = _factory.Services.CreateScope();
        var after = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(userId.ToString());
        Assert.Equal(("key@flowos.local", true), (after!.Email, after.EmailConfirmed));
        Assert.Null(_factory.Mailer.LastRecipient);
    }

    // Mirrors the phone row's clear-on-edit (#4788): an address the person merely typed has not been
    // proven, and must not inherit the verified standing of the one it replaced. Per #4787 this puts them
    // back behind the booking gate until the new letter is opened — deliberately.
    [Fact]
    public async Task ChangingEmail_ClearsTheConfirmedFlag_AndSendsAFreshLetterToTheNewAddress()
    {
        var userId = await SeedUserAsync("confirmed@flowos.local", confirmed: true, password: Pw);

        await PostAsync(userId, "/account/change-email",
            ("Email", "moved@flowos.local"), ("CurrentPassword", Pw));

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());

        Assert.False(user!.EmailConfirmed);

        // The letter is the only way back through the gate the line above just closed, so "did it send" is
        // not enough — it has to have gone to the NEW address. Sending to the old one is the exact shape of
        // the original support case.
        Assert.Equal("moved@flowos.local", _factory.Mailer.LastRecipient);
    }

    // Identity's RequireUniqueEmail (PlatformInfrastructureExtensions) plus the user-name half both refuse,
    // and a person can act on "taken" — they cannot act on Identity's raw English validator prose.
    [Fact]
    public async Task ChangingEmail_ToAnAddressAnotherAccountHolds_IsRefused_AndChangesNothing()
    {
        await SeedUserAsync("taken@flowos.local", confirmed: true, password: null);
        var userId = await SeedUserAsync("mine@flowos.local", confirmed: true, password: Pw);

        var response = await PostAsync(userId, "/account/change-email",
            ("Email", "taken@flowos.local"), ("CurrentPassword", Pw));

        Assert.Contains("error=email_taken", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());

        // A rejected write must leave the address alone, and the key was never in play (#5135) — asserted
        // anyway, because "the key is untouched" is the claim the whole change rests on.
        Assert.Equal("mine@flowos.local", user!.Email);
        Assert.Equal(SeedPhones.For("mine@flowos.local").Value, user.UserName);
        Assert.True(user.EmailConfirmed);
        Assert.Null(_factory.Mailer.LastRecipient);
    }

    // Submitting the address you already have is not a harmless no-op: it would clear EmailConfirmed and
    // put the person behind the booking gate for pressing Save on an unchanged field.
    [Fact]
    public async Task SubmittingTheSameAddress_ChangesNothing_AndKeepsTheConfirmedFlag()
    {
        var userId = await SeedUserAsync("same@flowos.local", confirmed: true, password: Pw);

        var response = await PostAsync(userId, "/account/change-email",
            ("Email", "SAME@flowos.local"), ("CurrentPassword", Pw));

        Assert.Contains("error=email_unchanged", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());

        Assert.True(user!.EmailConfirmed);
        Assert.Null(_factory.Mailer.LastRecipient);
    }

    // Found in review, before merge. This write moves the LOGIN IDENTIFIER, so a session alone must not be
    // enough: a borrowed session plus no password at all would otherwise be a complete, irreversible
    // takeover — the owner signed out everywhere and unable to sign back in, because the address they know
    // is no longer the user name, with password reset delivering to the attacker.
    [Fact]
    public async Task ChangingEmail_WithoutTheCurrentPassword_IsRefused_AndChangesNothing()
    {
        var userId = await SeedUserAsync("guarded@flowos.local", confirmed: true, password: Pw);

        var response = await PostAsync(userId, "/account/change-email",
            ("Email", "attacker@flowos.local"), ("CurrentPassword", "not-the-password"));

        Assert.Contains("error=password_incorrect", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());

        Assert.Equal("guarded@flowos.local", user!.Email);
        Assert.Equal(SeedPhones.For("guarded@flowos.local").Value, user.UserName);
        Assert.True(user.EmailConfirmed);
        Assert.Null(_factory.Mailer.LastRecipient);
    }

    // #5210 — a validator failure at UpdateAsync (not the duplicate-address pre-check above, which
    // returns before Email/EmailConfirmed are ever written) must roll back BOTH fields it touched.
    // Before the fix, only Email was restored: the tracked entity was left with the PREVIOUS,
    // already-confirmed address but EmailConfirmed = false — a demotion caused by a change that never
    // took effect. RejectingUserValidator (registered on this factory only) forces that path without
    // needing a real Identity validator to refuse a well-formed address.
    [Fact]
    public async Task ChangingEmail_WhenUpdateAsyncRejects_RestoresBothEmailAndConfirmedFlag()
    {
        var userId = await SeedUserAsync("standing@flowos.local", confirmed: true, password: Pw);

        var response = await PostAsync(userId, "/account/change-email",
            ("Email", RejectingUserValidator.RejectedEmail), ("CurrentPassword", Pw));

        Assert.Contains("error=email_invalid", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());

        Assert.Equal("standing@flowos.local", user!.Email);
        Assert.True(user.EmailConfirmed);
        Assert.Null(_factory.Mailer.LastRecipient);
    }

    [Fact]
    public async Task ChangingEmail_WithTheCurrentPassword_Succeeds()
    {
        var userId = await SeedUserAsync("knows@flowos.local", confirmed: true, password: Pw);

        var response = await PostAsync(userId, "/account/change-email",
            ("Email", "knows-new@flowos.local"), ("CurrentPassword", Pw));

        Assert.Contains("ok=email", response.Headers.Location?.OriginalString);
    }

    // #8377 (owner ruling 2026-10-23, reversing the #5154 waiver): an account with NO password has nothing to re-authenticate
    // with, so the SERVER refuses — the sheet hiding its field is not a defence. The control is the test above: the same
    // request from an account that has a password succeeds, so this refusal is the missing password and nothing else.
    [Fact]
    public async Task ChangingEmail_OnAnAccountWithNoPassword_IsRefused_AndChangesNothing()
    {
        var userId = await SeedUserAsync("social@flowos.local", confirmed: true, password: null);

        var response = await PostAsync(userId, "/account/change-email", ("Email", "social-new@flowos.local"));

        Assert.Contains("error=email_password_required", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        Assert.Equal("social@flowos.local", user!.Email);
        Assert.True(user.EmailConfirmed);
        Assert.Null(_factory.Mailer.LastRecipient);   // no letter went to the new address either
    }

    // #5063 — the regression this task exists to close: change-email and resend-confirmation used to
    // share ONE rate-limit counter ("account-email"), so a few mistyped passwords on change-email spent
    // the mail budget resend-confirmation needed. change-email now sits behind its own
    // "account-email-change" policy; this asserts the two counters are actually independent rather than
    // asserting the number moved.
    [Fact]
    public async Task FailedChangeEmailAttempts_DoNotSpendResendConfirmationsSeparateBudget()
    {
        var userId = await SeedUserAsync("mistyped@flowos.local", confirmed: false, password: Pw);

        for (var i = 0; i < 3; i++)
        {
            var attempt = await PostAsync(userId, "/account/change-email",
                ("Email", "someone-else@flowos.local"), ("CurrentPassword", "not-the-password"));
            Assert.Contains("error=password_incorrect", attempt.Headers.Location?.OriginalString);
        }

        // account-email's own default is 3 per 10 minutes (SecurityExtensions) — the three failed
        // change-email attempts above would have exhausted it entirely under the old, shared counter.
        var resend = await PostAsync(userId, "/account/resend-confirmation");

        Assert.Contains("ok=confirmation_sent", resend.Headers.Location?.OriginalString);
        Assert.Equal("mistyped@flowos.local", _factory.Mailer.LastRecipient);
    }

    // #5063 — the second half of the fix: HandleChangeEmail now runs the CurrentPassword guess through
    // SignInManager.CheckPasswordSignInAsync(lockoutOnFailure: true) rather than the plain
    // CheckPasswordAsync it used to call, so Identity's own lockout (5 attempts / 15 minutes,
    // PlatformInfrastructureExtensions) brakes the guess instead of the rate limiter being the only
    // thing that does. "account-email-change"'s own default (5 per 15 minutes) is sized to match, so
    // the 5th wrong attempt is still within the rate limiter's budget and reaches the handler.
    [Fact]
    public async Task FiveWrongPasswords_OnChangeEmail_ReportsLockedOut_NotPlainIncorrect()
    {
        var userId = await SeedUserAsync("guessed@flowos.local", confirmed: true, password: Pw);

        HttpResponseMessage? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await PostAsync(userId, "/account/change-email",
                ("Email", "attacker@flowos.local"), ("CurrentPassword", "not-the-password"));
        }

        Assert.Contains("error=account_locked_out", last!.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task ResendingConfirmation_SendsToTheAccountsOwnAddress_WithNoInputAtAll()
    {
        var userId = await SeedUserAsync("unconfirmed@flowos.local", confirmed: false, password: null);

        var response = await PostAsync(userId, "/account/resend-confirmation");

        Assert.Contains("ok=confirmation_sent", response.Headers.Location?.OriginalString);
        Assert.Equal("unconfirmed@flowos.local", _factory.Mailer.LastRecipient);

        // The endpoint takes no address, which is what keeps it from being an account-enumeration oracle.
        // Asserting the recipient came from the ACCOUNT rather than from the request is that claim.
        Assert.Equal(1, _factory.Mailer.SendCount);
    }

    // Nothing to confirm is not a failure, and must not be reported as a sent letter either — a person told
    // "letter sent" would wait for one that was never going to arrive.
    [Fact]
    public async Task ResendingConfirmation_OnAnAlreadyConfirmedAccount_SendsNothing()
    {
        var userId = await SeedUserAsync("done@flowos.local", confirmed: true, password: null);

        var response = await PostAsync(userId, "/account/resend-confirmation");

        Assert.Contains("info=already_confirmed", response.Headers.Location?.OriginalString);
        Assert.Equal(0, _factory.Mailer.SendCount);
    }

    // A refused send is the whole act failing, unlike the change-email path where the address is already
    // written and the send is best-effort. Reporting it as success would leave the person waiting.
    [Fact]
    public async Task ResendingConfirmation_WhenTheMailerRefuses_SaysSo()
    {
        var userId = await SeedUserAsync("refused@flowos.local", confirmed: false, password: null);
        _factory.Mailer.Succeeds = false;

        var response = await PostAsync(userId, "/account/resend-confirmation");

        Assert.Contains("error=confirmation_send_failed", response.Headers.Location?.OriginalString);
    }

    private async Task<HttpResponseMessage> PostAsync(
        Guid userId, string path, params (string Key, string Value)[] form)
    {
        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", _sourceIp);

        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(
                form.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());

        return await client.SendAsync(request);
    }

    // `password: null` seeds a social-signup shaped account — one HasPasswordAsync answers false for.
    // The parameter is REQUIRED rather than defaulted, and every call site names it. A `= null` default
    // here reads to the repo's own gitleaks rule as `password = <value>`, and on a whole-file scan the
    // capture runs past the newline to the next `;` — a long, high-entropy match that no anchored
    // allowlist can exclude. Naming the argument (`password:`, a colon) sidesteps the rule entirely
    // without weakening it, and says at each call site which kind of account is being seeded.
    private async Task<Guid> SeedUserAsync(string email, bool confirmed, string? password)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = confirmed;
        var created = password is null
            ? await userManager.CreateAsync(user)
            : await userManager.CreateAsync(user, password);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        return user.Id;
    }
}

// #5210 — refuses one specific address so the endpoint's UpdateAsync-rejected branch is reachable
// from a test without depending on a real Identity validator refusing a well-formed email (there
// is none registered here today: RequireUniqueEmail is off and the user name is untouched by this
// handler since #5135, so nothing built-in fails a plain UpdateAsync in this scenario).
public sealed class RejectingUserValidator : IUserValidator<FlowOSUser>
{
    public const string RejectedEmail = "rejected-by-validator@flowos.local";

    public Task<IdentityResult> ValidateAsync(UserManager<FlowOSUser> manager, FlowOSUser user) =>
        Task.FromResult(string.Equals(user.Email, RejectedEmail, StringComparison.OrdinalIgnoreCase)
            ? IdentityResult.Failed(new IdentityError { Code = "TestRejected", Description = "Rejected for test." })
            : IdentityResult.Success);
}

public sealed class SpyEmailConfirmationMailer : IEmailConfirmationMailer
{
    public string? LastRecipient { get; private set; }
    public int SendCount { get; private set; }
    public bool Succeeds { get; set; } = true;

    // The spy is a singleton in the host, and the host is now shared by the whole class (#5256), so
    // what it recorded outlives the [Fact] that caused it. Cleared per test, where the isolation is.
    public void Reset()
    {
        LastRecipient = null;
        SendCount = 0;
        Succeeds = true;
    }

    public Task<bool> SendAsync(string email, string userId, string token, string baseUrl, CancellationToken cancellationToken)
    {
        LastRecipient = email;
        SendCount++;
        return Task.FromResult(Succeeds);
    }
}

public sealed class ChangeEmailWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-change-email-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");

    public SpyEmailConfirmationMailer Mailer { get; } = new();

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

            // The letter is the observable half of both endpoints; the real mailer would need SMTP and
            // would report "not configured" rather than "not called", which are different claims.
            services.RemoveAll<IEmailConfirmationMailer>();
            services.AddSingleton<IEmailConfirmationMailer>(Mailer);

            // #5210 — additive: UserManager aggregates every registered IUserValidator<FlowOSUser>, so
            // this runs alongside Identity's own validator rather than replacing it.
            services.AddScoped<IUserValidator<FlowOSUser>, RejectingUserValidator>();

            services.AddAuthentication(SeededUserAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, SeededUserAuthHandler>(SeededUserAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultChallengeScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultScheme = SeededUserAuthHandler.SchemeName;
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
