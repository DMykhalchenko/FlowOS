// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5236 — the email registration door must PROVE the number before it becomes the account key.
///
/// It used to take a typed number, make it `UserName` via `AccountPhoneKey`, and leave
/// `PhoneNumberConfirmed = false` with no channel behind it — the exact shape DEC-117 names as the
/// defect. DEC-120 made it heavier by making that same number the recovery path, so an account keyed on
/// an unproven number would hand over both the key and its recovery.
///
/// **The assertion that matters is the NEGATIVE one, and it has to come first:** after phase one, no
/// account exists yet. A suite that only checked "the account is confirmed after the code" would pass
/// just as well against the old door with a confirmation flag bolted on at the end — the defect was
/// never the flag, it was that the account existed at all before anything proved the number.
/// </summary>
public sealed class RegistrationProvesThePhoneTests : IClassFixture<PhoneRecoveryWebFactory>
{
    private const string Password = "Str0ng!Passw0rd";

    private readonly PhoneRecoveryWebFactory _factory;

    public RegistrationProvesThePhoneTests(PhoneRecoveryWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
    }

    [Fact]
    public async Task PhaseOne_SendsACode_AndCreatesNoAccountYet()
    {
        var key = AccountPhoneKey.Create("+380681110001");
        using var client = NewClient();

        var response = await Register(client, "phase-one@example.com", key.Value);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("phase=code", response.Headers.Location!.OriginalString);
        Assert.Contains(_factory.Sms.Sent, m => m.To == key.Value);

        // The whole point of the change.
        Assert.Null(await FindByPhoneAsync(key));
        Assert.Null(await FindByEmailAsync("phase-one@example.com"));
    }

    [Fact]
    public async Task PhaseTwo_CreatesTheAccount_WithTheNumberAlreadyConfirmed()
    {
        var key = AccountPhoneKey.Create("+380681110002");
        using var client = NewClient();

        await Register(client, "phase-two@example.com", key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.DoesNotContain("error=", confirm.Headers.Location!.OriginalString);

        var user = await FindByPhoneAsync(key);
        Assert.NotNull(user);
        Assert.Equal(key.Value, user!.UserName);
        // The claim DEC-117 actually makes: the key is proven, not merely stored.
        Assert.True(user.PhoneNumberConfirmed);
    }

    // Control: the code is what creates the account, not merely being present at phase two.
    [Fact]
    public async Task AWrongCode_CreatesNothing()
    {
        var key = AccountPhoneKey.Create("+380681110003");
        using var client = NewClient();

        await Register(client, "wrong-code@example.com", key.Value);
        var confirm = await Confirm(client, "000000");

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.Contains("error=", confirm.Headers.Location!.OriginalString);
        Assert.Null(await FindByPhoneAsync(key));
    }

    // The sealed payload rides an HttpOnly cookie, so a second client — one that never did phase one —
    // holds nothing and cannot finish someone else's registration by guessing the code.
    [Fact]
    public async Task AClientWithoutThePhaseOneCookie_CannotFinishTheRegistration()
    {
        var key = AccountPhoneKey.Create("+380681110004");
        using var starter = NewClient();
        await Register(starter, "cookie-bound@example.com", key.Value);

        using var stranger = NewClient();
        var confirm = await Confirm(stranger, SoleCodeSentTo(key));

        Assert.Contains("register_session_expired", confirm.Headers.Location!.OriginalString);
        Assert.Null(await FindByPhoneAsync(key));
    }

    // No SMS is bought for a registration that cannot succeed — the refusal happens before the send,
    // which is also the only way the person is told the real reason rather than a generic failure.
    [Fact]
    public async Task ANumberThatAlreadyKeysAnAccount_IsRefusedBeforeAnySmsIsSent()
    {
        var key = AccountPhoneKey.Create("+380681110005");
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var existing = await users.CreateAsync(FlowOSUser.CreatePlatformUser(key, "taken@example.com"), Password);
        Assert.True(existing.Succeeded, string.Join("; ", existing.Errors.Select(e => e.Description)));

        using var client = NewClient();
        var response = await Register(client, "second-claimant@example.com", key.Value);

        Assert.Contains("phone_already_registered", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain(_factory.Sms.Sent, m => m.To == key.Value);
    }

    // No SMS is bought for a password Identity is going to reject either. Its validators used to run
    // only inside CreateAsync in phase two — so a weak password cost a message, was discovered after the
    // person had read it and SPENT the code, and sent them back needing a fresh one.
    [Fact]
    public async Task AWeakPassword_IsRefusedBeforeAnySmsIsSent()
    {
        var key = AccountPhoneKey.Create("+380681110006");
        using var client = NewClient();

        var response = await client.PostAsync("/account/register", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("FullName", "Registration Probe"),
            new("Email", "weak-password@example.com"),
            new("Password", "abc"),
            new("ConfirmPassword", "abc"),
            new("PhoneNumber", key.Value),
        ]));

        Assert.Contains("password_too_weak", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain(_factory.Sms.Sent, m => m.To == key.Value);
        Assert.Null(await FindByPhoneAsync(key));
    }

    // A refusal in phase two that sends the person back to phase one is TERMINAL for the attempt, so the
    // sealed password must go with it. Proved by what happens NEXT: a second confirm on the same client
    // finds no payload at all, rather than one that simply cannot be spent.
    [Fact]
    public async Task ATerminalRefusalInPhaseTwo_DropsTheSealedPayload()
    {
        var key = AccountPhoneKey.Create("+380681110007");
        using var client = NewClient();
        await Register(client, "raced@example.com", key.Value);
        var code = SoleCodeSentTo(key);

        // The race the re-check exists for: the email is taken between the two phases.
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var other = AccountPhoneKey.Create("+380681110008");
            var created = await users.CreateAsync(FlowOSUser.CreatePlatformUser(other, "raced@example.com"), Password);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        var refused = await Confirm(client, code);
        Assert.Contains("email_taken", refused.Headers.Location!.OriginalString);

        var again = await Confirm(client, code);
        Assert.Contains("register_session_expired", again.Headers.Location!.OriginalString);
        Assert.Null(await FindByPhoneAsync(key));
    }

    // The way out of the code step: cancels the attempt, drops the payload, and comes back to phase one
    // with the fields still filled — the point of it existing at all, since the dock keys are gone there.
    [Fact]
    public async Task Restart_DropsThePayload_AndReturnsToPhaseOneWithTheFieldsFilled()
    {
        var key = AccountPhoneKey.Create("+380681110009");
        using var client = NewClient();
        await Register(client, "restarted@example.com", key.Value);

        var restart = await client.GetAsync("/account/register/restart");
        var location = restart.Headers.Location!.OriginalString;

        Assert.StartsWith("/account/register", location);
        Assert.DoesNotContain("error=", location);
        Assert.Contains("email=restarted%40example.com", location);
        Assert.Contains(Uri.EscapeDataString(key.Value), location);

        // The payload is gone, so the code that was already sent can no longer finish this registration.
        var confirm = await Confirm(client, SoleCodeSentTo(key));
        Assert.Contains("register_session_expired", confirm.Headers.Location!.OriginalString);
        Assert.Null(await FindByPhoneAsync(key));
    }

    private async Task<FlowOSUser?> FindByPhoneAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByNameAsync(key.Value);
    }

    private async Task<FlowOSUser?> FindByEmailAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByEmailAsync(email);
    }

    private string SoleCodeSentTo(AccountPhoneKey key)
    {
        var message = Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code in the message body: {message.Text}");
        return match.Value;
    }

    // One HttpClient per test, with its own caller address (the register and OTP doors are both
    // IP-partitioned) and its own cookie jar — which is what makes the cookie-binding test above a real
    // test rather than an accident of shared state.
    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"198.51.100.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;

    private static Task<HttpResponseMessage> Register(HttpClient client, string email, string phone) =>
        client.PostAsync("/account/register", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("FullName", "Registration Probe"),
            new("Email", email),
            new("Password", Password),
            new("ConfirmPassword", Password),
            new("PhoneNumber", phone),
        ]));

    private static Task<HttpResponseMessage> Confirm(HttpClient client, string code) =>
        client.PostAsync("/account/register/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", code)]));
}
