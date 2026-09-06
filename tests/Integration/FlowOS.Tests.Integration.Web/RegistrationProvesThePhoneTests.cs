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
/// #5236 / DEC-121 — the ONE door: a phone number and a code. It signs a person in when the number is
/// already an account and creates one when it is not, and it cannot do the second without the code.
///
/// **The assertion that matters is the NEGATIVE one, and it comes first:** after step one no account
/// exists yet. A suite that only checked "the account is confirmed after the code" would pass just as
/// well against a door that created the account first and set a flag at the end — the defect was never
/// the flag, it was that the account existed at all before anything proved the number.
///
/// The second one that matters is the SILENCE: step one answers identically whether or not the number
/// is known. A door that said would be an oracle for account existence, to anyone, before any code.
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
    public async Task StepOne_SendsACode_AndCreatesNoAccountYet()
    {
        var key = AccountPhoneKey.Create("+380681110001");
        using var client = NewClient();

        var response = await Start(client, key.Value);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("phase=code", response.Headers.Location!.OriginalString);
        Assert.Contains(_factory.Sms.Sent, m => m.To == key.Value);

        // The whole point of the change.
        Assert.Null(await FindByPhoneAsync(key));
    }

    [Fact]
    public async Task StepTwo_CreatesTheAccount_WithTheNumberAlreadyConfirmed()
    {
        var key = AccountPhoneKey.Create("+380681110002");
        using var client = NewClient();

        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.DoesNotContain("error=", confirm.Headers.Location!.OriginalString);
        Assert.Contains("/me/settings/profile", confirm.Headers.Location!.OriginalString);

        var user = await FindByPhoneAsync(key);
        Assert.NotNull(user);
        Assert.Equal(key.Value, user!.UserName);
        // The claim DEC-117 actually makes: the key is proven, not merely stored.
        Assert.True(user.PhoneNumberConfirmed);
    }

    // The same door, the same two steps, and a DIFFERENT outcome — decided by the database, not by
    // anything the person had to declare before they typed. This is the half DEC-121 added: there is no
    // «Вхід / Реєстрація» switch any more because there is nothing left for it to switch between.
    [Fact]
    public async Task AKnownNumber_SignsInInsteadOfCreatingASecondAccount()
    {
        var key = AccountPhoneKey.Create("+380681110010");
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var seeded = await users.CreateAsync(
                FlowOSUser.CreatePlatformUser(key, "known@example.com"), Password);
            Assert.True(seeded.Succeeded, string.Join("; ", seeded.Errors.Select(e => e.Description)));
        }

        using var client = NewClient();
        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        // Signed in, and NOT sent to the new-account gate — this account is not new.
        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.DoesNotContain("/me/settings/profile", confirm.Headers.Location!.OriginalString);
        Assert.DoesNotContain("error=", confirm.Headers.Location!.OriginalString);
        Assert.NotNull(confirm.Headers.GetValues("Set-Cookie")
            .FirstOrDefault(c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal)));
    }

    // The door must not answer "do I have an account" — that is an oracle for account existence, handed
    // to anyone, before any code is proved (the enumeration class #5249 is open about). Both cases are
    // measured in ONE test so the comparison is the assertion rather than two numbers read apart.
    [Fact]
    public async Task StepOne_AnswersIdentically_ForAKnownAndAnUnknownNumber()
    {
        var known = AccountPhoneKey.Create("+380681110011");
        var unknown = AccountPhoneKey.Create("+380681110012");
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var seeded = await users.CreateAsync(
                FlowOSUser.CreatePlatformUser(known, "oracle@example.com"), Password);
            Assert.True(seeded.Succeeded, string.Join("; ", seeded.Errors.Select(e => e.Description)));
        }

        using var a = NewClient();
        using var b = NewClient();
        var knownResponse = await Start(a, known.Value);
        var unknownResponse = await Start(b, unknown.Value);

        Assert.Equal(unknownResponse.StatusCode, knownResponse.StatusCode);
        // The number itself legitimately differs — it is the caller's own input echoed back for prefill.
        // Everything else about the two answers must be identical, so each is normalized by removing its
        // OWN number (URL-encoded, the shape it actually appears in) before they are compared.
        static string WithoutTheNumber(string location, string number) =>
            location.Replace(Uri.EscapeDataString(number), "N", StringComparison.Ordinal);

        Assert.Equal(
            WithoutTheNumber(unknownResponse.Headers.Location!.OriginalString, unknown.Value),
            WithoutTheNumber(knownResponse.Headers.Location!.OriginalString, known.Value));
        // And a code went to both, so the sameness is not "neither did anything".
        Assert.Contains(_factory.Sms.Sent, m => m.To == known.Value);
        Assert.Contains(_factory.Sms.Sent, m => m.To == unknown.Value);
    }

    // Control: the code is what creates the account, not merely being present at step two.
    [Fact]
    public async Task AWrongCode_CreatesNothing()
    {
        var key = AccountPhoneKey.Create("+380681110003");
        using var client = NewClient();

        await Start(client, key.Value);
        var confirm = await Confirm(client, "000000");

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.Contains("error=", confirm.Headers.Location!.OriginalString);
        Assert.Null(await FindByPhoneAsync(key));
    }

    // The number rides an HttpOnly cookie and step two reads THAT, never the query string — so a second
    // client, one that never did step one, holds nothing and cannot finish someone else's attempt by
    // guessing the code.
    [Fact]
    public async Task AClientWithoutTheStepOneCookie_CannotFinish()
    {
        var key = AccountPhoneKey.Create("+380681110004");
        using var starter = NewClient();
        await Start(starter, key.Value);

        using var stranger = NewClient();
        var confirm = await Confirm(stranger, SoleCodeSentTo(key));

        Assert.Contains("phone_session_expired", confirm.Headers.Location!.OriginalString);
        Assert.Null(await FindByPhoneAsync(key));
    }

    // The way out of the code step: cancels the attempt, drops the payload, comes back with the number
    // still filled — the point of it existing, since the sheet key is gone on that step.
    [Fact]
    public async Task Restart_DropsThePayload_AndReturnsToTheNumberStep()
    {
        var key = AccountPhoneKey.Create("+380681110009");
        using var client = NewClient();
        await Start(client, key.Value);

        var restart = await client.GetAsync("/account/sign-in/phone/restart");
        var location = restart.Headers.Location!.OriginalString;

        Assert.StartsWith("/account/sign-in", location);
        Assert.DoesNotContain("phase=code", location);
        Assert.Contains(Uri.EscapeDataString(key.Value), location);

        // The payload is gone, so the code already sent can no longer finish this attempt.
        var confirm = await Confirm(client, SoleCodeSentTo(key));
        Assert.Contains("phone_session_expired", confirm.Headers.Location!.OriginalString);
        Assert.Null(await FindByPhoneAsync(key));
    }

    private async Task<FlowOSUser?> FindByPhoneAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByNameAsync(key.Value);
    }

    private string SoleCodeSentTo(AccountPhoneKey key)
    {
        var message = Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code in the message body: {message.Text}");
        return match.Value;
    }

    // One HttpClient per test, with its own caller address (the door and the OTP endpoints are both
    // IP-partitioned) and its own cookie jar — which is what makes the cookie-binding test above a real
    // test rather than an accident of shared state.
    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"198.51.100.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static int _callerSeed;

    private static Task<HttpResponseMessage> Start(HttpClient client, string phone) =>
        client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("PhoneNumber", phone)]));

    private static Task<HttpResponseMessage> Confirm(HttpClient client, string code) =>
        client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", code)]));
}
