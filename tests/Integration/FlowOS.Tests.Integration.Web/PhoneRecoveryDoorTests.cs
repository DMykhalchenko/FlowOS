// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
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
/// #5225 / DEC-120 — recovery for an account whose ONLY authenticator was a Telegram binding.
///
/// The scenario the issue is actually about, and the reason a lesser test would prove nothing: the
/// account has **no password, no confirmed email and no external login**. Every other door in this
/// funnel needs one of those three, so for this person "sign in through a reserve authenticator" has
/// nothing to sign in through — which is exactly the residual risk DEC-116 named and left open. The
/// first test below therefore builds that account deliberately (`CreateAsync` with no password) rather
/// than a convenient one, because an account that happens to carry a password would recover through a
/// path this change did not add.
/// </summary>
public sealed class PhoneRecoveryDoorTests : IClassFixture<PhoneRecoveryWebFactory>
{
    private readonly PhoneRecoveryWebFactory _factory;

    public PhoneRecoveryDoorTests(PhoneRecoveryWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
    }

    // The regression this task exists for.
    [Fact]
    public async Task AnAccountWithNoPasswordNoEmailAndNoSocialLogin_RecoversAccessWithAnSmsCode()
    {
        var key = AccountPhoneKey.Create("+380671234501");
        await CreateTelegramOnlyAccountAsync(key);

        using var client = NewClient();

        var sendResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        Assert.Equal(HttpStatusCode.Redirect, sendResponse.StatusCode);
        Assert.Contains("phase=code", sendResponse.Headers.Location!.OriginalString);

        var code = SoleCodeSentTo(key);

        var confirmResponse = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", code));

        Assert.Equal(HttpStatusCode.Redirect, confirmResponse.StatusCode);
        // Signed in, not merely "not refused": the door sets the Identity cookie, and the destination
        // carries no error. Asserting only the absence of `error=` would also pass for a door that
        // redirected somewhere harmless without authenticating anyone.
        Assert.DoesNotContain("error=", confirmResponse.Headers.Location!.OriginalString);
        Assert.Contains(confirmResponse.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    // Control, and the one that makes the test above mean something: the SAME door, the SAME shape of
    // request, a code that is simply wrong — must not sign anyone in. Without this, a door that signed
    // in on any input at all would pass the regression test.
    [Fact]
    public async Task TheSameAccount_WithAWrongCode_IsRefusedAndNotSignedIn()
    {
        var key = AccountPhoneKey.Create("+380671234502");
        await CreateTelegramOnlyAccountAsync(key);

        using var client = NewClient();
        await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));

        var response = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", "000000"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("error=recovery_code_invalid", response.Headers.Location!.OriginalString);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    // Anti-enumeration, send half (DEC-120, inherited from this door's ratified email behaviour): an
    // unregistered number gets the identical answer — and no SMS is bought for it.
    [Fact]
    public async Task AnUnregisteredNumber_ReachesTheSameCodeStep_AndNoMessageIsSent()
    {
        var registered = AccountPhoneKey.Create("+380671234503");
        await CreateTelegramOnlyAccountAsync(registered);
        var unregistered = AccountPhoneKey.Create("+380679999999");

        using var client = NewClient();

        var registeredResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", registered.Value));
        var unregisteredResponse = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", unregistered.Value));

        // Same status and same destination shape — only the echoed number differs, which the caller
        // supplied and therefore already knew.
        Assert.Equal(registeredResponse.StatusCode, unregisteredResponse.StatusCode);
        Assert.Contains("phase=code", unregisteredResponse.Headers.Location!.OriginalString);
        Assert.DoesNotContain("error=", unregisteredResponse.Headers.Location!.OriginalString);

        // …and the part a redirect cannot show: nothing was sent to the number nobody registered.
        Assert.DoesNotContain(_factory.Sms.Sent, m => m.To == unregistered.Value);
        Assert.Contains(_factory.Sms.Sent, m => m.To == registered.Value);
    }

    // Anti-enumeration, verify half — the reason every OTP failure collapses to ONE code. "No account
    // for this number" (`auth.phone_otp_not_found`, since nothing was ever sent) and "wrong code for a
    // real account" (`auth.phone_otp_incorrect`) are different domain errors, and rendering them
    // differently would make this form an oracle for which numbers are registered. This asserts the two
    // answers are byte-for-byte identical.
    [Fact]
    public async Task AWrongCodeAndAnUnregisteredNumber_AreIndistinguishable()
    {
        var registered = AccountPhoneKey.Create("+380671234504");
        await CreateTelegramOnlyAccountAsync(registered);
        var unregistered = AccountPhoneKey.Create("+380679999998");

        using var client = NewClient();
        await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", registered.Value));

        var wrongCode = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", registered.Value), ("Code", "000000"));
        var noAccount = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", unregistered.Value), ("Code", "000000"));

        Assert.Equal(wrongCode.StatusCode, noAccount.StatusCode);

        // Compared with the echoed phone removed: it is the caller's own input, so it is not a signal,
        // and leaving it in would make two identical answers look different.
        Assert.Equal(
            WithoutPhone(wrongCode.Headers.Location!.OriginalString),
            WithoutPhone(noAccount.Headers.Location!.OriginalString));
    }

    // Recovery unlocks the account; it must never move the key (DEC-116's invariant, restated by
    // DEC-120). A green sign-in above would still be a defect if the number changed on the way through.
    [Fact]
    public async Task RecoveringDoesNotChangeTheAccountsPhoneNumber()
    {
        var key = AccountPhoneKey.Create("+380671234505");
        await CreateTelegramOnlyAccountAsync(key);

        using var client = NewClient();
        await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", key.Value));
        var recovered = await PostAsync(client, "/account/forgot-password/phone/confirm",
            ("PhoneNumber", key.Value), ("Code", SoleCodeSentTo(key)));

        // The recovery must have SUCCEEDED before "the number did not change" means anything — a door
        // that signed nobody in would leave the number equally unchanged and pass the assertion below
        // for the wrong reason. Caught by mutation: with the sign-in disabled this test stayed green
        // until this line was added.
        Assert.Contains(recovered.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application", StringComparison.Ordinal));

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByNameAsync(key.Value);

        Assert.NotNull(user);
        Assert.Equal(key.Value, user!.UserName);
    }

    // A malformed number IS reported, unlike everything else on this door — it says nothing about which
    // accounts exist, and silence would leave a typo waiting for a code that was never coming.
    [Fact]
    public async Task AMalformedNumber_IsTold_RatherThanSilentlyAdvanced()
    {
        using var client = NewClient();

        var response = await PostAsync(client, "/account/forgot-password/phone", ("PhoneNumber", "not-a-number"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("error=phone_number_invalid", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain("phase=code", response.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Sms.Sent);
    }

    // Found in review of #5237 (Tesseract). The code step renders "we sent a code to {0}" from the
    // `?phone=` query parameter, and nothing parsed it first — so a crafted link put whatever its author
    // wrote onto an auth surface, in the product's own styling, over the real domain. Never XSS (Blazor
    // escapes it); the harm is AUTHORSHIP, which is worth more to a phisher than a lookalike domain is.
    //
    // Both halves read the response HTML-DECODED, and that is not a convenience: static SSR emits this
    // page's text as numeric character references (`+` arrives as `&#x2B;`, every Cyrillic letter as its
    // own entity), so a raw substring search finds neither the injected prose nor an honest number. Asserting
    // on the raw markup would have made the first assertion pass for the wrong reason — the prose is
    // absent from the bytes whether the guard works or not.
    //
    // The control is the second half and it is what makes this a test rather than a tautology: the same
    // request shape with a REAL number must still render it, and still reach the confirm form. Without
    // that, the assertions below would pass just as happily for a page that renders nothing at all.
    [Fact]
    public async Task TheCodeStep_RendersOnlyAParsedNumber_NeverTheRawQueryValue()
    {
        using var client = NewClient();
        const string Injected = "call 0-800-000-000 to confirm";
        const string ConfirmForm = "/account/forgot-password/phone/confirm";

        var crafted = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/account/forgot-password?method=phone&phase=code&phone={Uri.EscapeDataString($"+380 67 000 — {Injected}")}"));

        Assert.DoesNotContain(Injected, crafted, StringComparison.Ordinal);
        // And it does not merely strip the prose while keeping the step: an unparseable number drops the
        // visitor back to the phone step, so the page never claims a code went anywhere.
        Assert.DoesNotContain(ConfirmForm, crafted, StringComparison.Ordinal);

        var legitimate = AccountPhoneKey.Create("+380671234599");
        var honest = WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/account/forgot-password?method=phone&phase=code&phone={Uri.EscapeDataString(legitimate.Value)}"));

        Assert.Contains(legitimate.Value, honest, StringComparison.Ordinal);
        Assert.Contains(ConfirmForm, honest, StringComparison.Ordinal);
    }

    private static string WithoutPhone(string location) =>
        Regex.Replace(location, @"[?&]phone=[^&]*", string.Empty);

    private string SoleCodeSentTo(AccountPhoneKey key)
    {
        var message = Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body: {message.Text}");
        return match.Value;
    }

    /// Each test arrives from its own address. The two OTP doors are IP-partitioned (5 sends per 15
    /// minutes — each permit is an SMS FlowOS pays for), and a whole suite sharing one address burns
    /// that budget: the fifth send 429s and every later assertion measures the rate limiter instead of
    /// the door. Deliberately NOT solved by switching the limiter off in config — leaving it ON means
    /// these tests run against the same protection production has, and a distinct caller per test is
    /// what real callers are anyway. `CF-Connecting-IP` is the header `ResolveClientIp` reads first.
    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"203.0.113.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string path, params (string Key, string Value)[] fields) =>
        client.PostAsync(path, new FormUrlEncodedContent(
            fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value))));

    /// The account this whole task is about: created with no password at all, no confirmed email and no
    /// external login — the shape `TelegramSignInRegistration` produces.
    private async Task CreateTelegramOnlyAccountAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(key);
        user.PhoneNumberConfirmed = true;

        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        // The premise, asserted rather than assumed: if any of these three were present the recovery
        // below would not be proving what this file claims.
        var stored = await users.FindByNameAsync(key.Value);
        Assert.NotNull(stored);
        Assert.False(await users.HasPasswordAsync(stored!));
        Assert.Null(stored!.Email);
        Assert.Empty(await users.GetLoginsAsync(stored));
    }
}

/// <summary>
/// Mirrors <c>AccountKeyWebFactory</c>'s in-memory Platform store and adds the one substitution these
/// tests need: a capturing <see cref="ISmsSender"/>, so the code the person would receive can be read
/// back and posted to the second phase. Copied rather than derived because that factory is sealed;
/// unsealing a factory five other suites depend on is a wider change than this task should make.
/// </summary>
public sealed class PhoneRecoveryWebFactory : WebApplicationFactory<Program>
{
    private readonly string _platformDbName = "platform-recovery-" + Guid.NewGuid().ToString("N");

    public CapturingSmsSender Sms { get; } = new();

    private static readonly Dictionary<string, string?> FakeConnectionStrings =
        new[]
        {
            "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations",
            "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram"
        }.ToDictionary(
            module => $"ConnectionStrings:{module}",
            _ => (string?)"Host=localhost;Database=test;Username=flowos;Password=flowos_dev");

    private static void SwapForInMemory<TContext>(
        IServiceCollection services, IServiceProvider inMemoryProvider, string dbNameSeed)
        where TContext : DbContext
    {
        foreach (var descriptor in services
                     .Where(d => d.ServiceType == typeof(TContext)
                                 || (d.ServiceType.IsGenericType
                                     && d.ServiceType.GetGenericArguments() is [var arg]
                                     && arg == typeof(TContext)))
                     .ToList())
            services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase($"{dbNameSeed}-{typeof(TContext).Name}")
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            SwapForInMemory<PlatformDbContext>(services, inMemoryProvider, _platformDbName);

            // #5236 — Relationships too, and NOT because this suite touches student profiles. A
            // registration that actually SUCCEEDS runs on past account creation into
            // `ActivateStudentFacetHandler`, which writes through `RelationshipsDbContext`; with only
            // Platform swapped, that context opened a real Npgsql connection against the deliberately
            // fake connection string above. The failure surfaces as EF's `ConnectionString property has
            // not been initialized`, which reads as a broken test host rather than as "the door reaches
            // one module further than you replaced". `AccountKeyWebFactory` never hit it because its own
            // tests stop at identity.
            SwapForInMemory<RelationshipsDbContext>(services, inMemoryProvider, _platformDbName);

            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);

            // Recovery ends in SignInAsync, which protects the Identity cookie — and the default
            // key ring wants a filesystem directory this test host cannot create, so the sign-in threw
            // before the door was ever measured. Ephemeral keys keep the assertion about the door
            // rather than about the machine it runs on.
            services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
        });
    }
}

/// Records what would have been texted. <c>IsConfigured</c> is true because a false there makes
/// <c>SendPhoneVerificationCodeHandler</c> throw before composing anything — which would test the
/// unconfigured-provider path, not this door.
public sealed class CapturingSmsSender : ISmsSender
{
    public List<SmsMessage> Sent { get; } = [];

    public bool IsConfigured => true;

    public Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        Sent.Add(message);
        return Task.FromResult(true);
    }
}
