// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// DEC-365 (#7378) — a number proved by SMS that an email-keyed account holds is claimed by a LETTER to that account's email, not refused (a real studio
/// client could not get in from an in-app browser that shares no session with the one they use every day).
///
/// The assertions that matter are the ones a browser cannot make: the account is unchanged until the owner of the email answers; opening a link changes
/// nothing (a mail scanner opens every link in a letter); an answer works once; and the three ways a link fails are three answers.
/// </summary>
public sealed class PhoneClaimDoorTests : IClassFixture<PhoneRecoveryWebFactory>
{
    private static int _callerSeed;
    private static int _seedNumber = 1000;

    private readonly PhoneRecoveryWebFactory _factory;

    public PhoneClaimDoorTests(PhoneRecoveryWebFactory factory)
    {
        _factory = factory;
        _factory.Sms.Sent.Clear();
        _factory.Email.Sent.Clear();
        _factory.Email.Configured = true;
        _factory.Clock.FixedNow = null;
        _factory.Deferred.Clear();
    }

    [Fact]
    public async Task TheDoor_SendsALetterToTheAccountsEmail_AndOnlySaysWhereItWent_AndChangesNoAccount()
    {
        var (key, email, accountId) = await SeedLegacyAccountAsync();

        var confirm = await ProveTheNumberAsync(key);

        var location = confirm.Headers.Location!.OriginalString;
        Assert.Contains("claim=sent", location);
        Assert.DoesNotContain("error=", location);
        // The address is masked, never whole.
        Assert.Contains(Uri.EscapeDataString("•••@example.com"), location);
        Assert.DoesNotContain(Uri.EscapeDataString(email), location);
        Assert.DoesNotContain(SetCookies(confirm), c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal));

        var letter = Assert.Single(_factory.Email.Sent);
        Assert.Equal(email, letter.To);
        Assert.Contains("/account/phone-claim?token=", letter.Body);
        Assert.Contains("answer=yes", letter.Body);
        Assert.Contains("answer=no", letter.Body);
        // What the letter says about the number is as masked as what the screen says.
        Assert.Contains("+380 •• ••• ", letter.Body);
        Assert.DoesNotContain(key.Value, letter.Body);

        // Nothing about the account moved: still keyed by its email, the number still only claimed.
        var account = await FindAsync(accountId);
        Assert.Equal(email, account.UserName);
        Assert.False(account.PhoneNumberConfirmed);
        Assert.Equal(1, await CountAccountsHoldingAsync(key));
    }

    [Fact]
    public async Task OpeningEitherLink_ChangesNothing_ItOnlyAsks()
    {
        var (key, email, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (yes, no) = LinksOfTheLetter();
        using var client = NewClient();

        var asked = await client.GetAsync(yes);
        var askedNo = await client.GetAsync(no);

        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        var yesPage = WebUtility.HtmlDecode(await asked.Content.ReadAsStringAsync());
        Assert.Contains("+380 •• ••• ", yesPage);
        Assert.Contains("name=\"answer\" value=\"yes\"", yesPage);
        var noPage = WebUtility.HtmlDecode(await askedNo.Content.ReadAsStringAsync());
        Assert.Contains("name=\"answer\" value=\"no\"", noPage);

        var account = await FindAsync(accountId);
        Assert.Equal(email, account.UserName);
        Assert.False(account.PhoneNumberConfirmed);
        Assert.True(account.HoldsPhone(key));
    }

    [Fact]
    public async Task Yes_MakesTheNumberTheConfirmedKey_AndTheNextPhoneSignInResolvesThatAccount()
    {
        var (key, email, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (yes, _) = LinksOfTheLetter();
        using var client = NewClient();

        var answered = await Answer(client, yes, "yes");

        Assert.Equal("/account/phone-claim?result=adopted", answered.Headers.Location!.OriginalString);
        var account = await FindAsync(accountId);
        Assert.Equal(key.Value, account.UserName);
        Assert.True(account.PhoneNumberConfirmed);
        Assert.Equal(email, account.Email);
        Assert.Equal(1, await CountAccountsHoldingAsync(key));

        // The point of it all: the same door, from a browser with no session, now SIGNS THE ACCOUNT IN — not a refusal, not a second account.
        _factory.Sms.Sent.Clear();
        _factory.Email.Sent.Clear();
        using var fresh = NewClient();
        await Start(fresh, key.Value);
        var signIn = await Confirm(fresh, SoleCodeSentTo(key));
        Assert.DoesNotContain("error=", signIn.Headers.Location!.OriginalString);
        Assert.DoesNotContain("gate=new-account", signIn.Headers.Location!.OriginalString);
        Assert.Contains(SetCookies(signIn), c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal));
        Assert.Equal(1, await CountAccountsHoldingAsync(key));
        Assert.Empty(_factory.Email.Sent);
    }

    [Fact]
    public async Task No_TakesTheNumberOutOfTheProfile_AndFreesIt_ButLeavesTheAccountItsKeyAndEmail()
    {
        var (key, email, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (_, no) = LinksOfTheLetter();
        using var client = NewClient();

        var answered = await Answer(client, no, "no");

        Assert.Equal("/account/phone-claim?result=declined", answered.Headers.Location!.OriginalString);
        var account = await FindAsync(accountId);
        Assert.Null(account.PhoneNumber);
        Assert.False(account.PhoneNumberConfirmed);
        Assert.Equal(email, account.UserName);
        Assert.Equal(email, account.Email);
        Assert.Equal(0, await CountAccountsHoldingAsync(key));

        // Free again: the same door now treats it as a NEW number.
        _factory.Sms.Sent.Clear();
        using var fresh = NewClient();
        await Start(fresh, key.Value);
        var registered = await Confirm(fresh, SoleCodeSentTo(key));
        Assert.Contains("gate=new-account", registered.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task AnAnswer_WorksOnce_EitherLinkAfterwardsSaysUsed_AndTheAccountIsNotMovedAgain()
    {
        var (key, _, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (yes, no) = LinksOfTheLetter();
        using var client = NewClient();

        await Answer(client, yes, "yes");
        var again = await Answer(client, yes, "yes");
        var otherAnswer = await Answer(client, no, "no");

        Assert.Equal("/account/phone-claim?result=used", again.Headers.Location!.OriginalString);
        Assert.Equal("/account/phone-claim?result=used", otherAnswer.Headers.Location!.OriginalString);
        var account = await FindAsync(accountId);
        Assert.Equal(key.Value, account.UserName);
        Assert.True(account.PhoneNumberConfirmed);
        Assert.True(account.HoldsPhone(key));

        // And the page for the same link says so, instead of asking again.
        var page = WebUtility.HtmlDecode(await (await client.GetAsync(yes)).Content.ReadAsStringAsync());
        Assert.Contains("Це посилання вже використано", page);
        Assert.DoesNotContain("name=\"answer\"", page);
    }

    [Fact]
    public async Task AfterTwentyFourHours_TheLinkIsExpired_NotInvalid_AndNothingMoves()
    {
        var (key, email, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (yes, _) = LinksOfTheLetter();
        using var client = NewClient();

        _factory.Clock.FixedNow = DateTimeOffset.UtcNow + PhoneClaim.Lifetime + TimeSpan.FromMinutes(5);
        var answered = await Answer(client, yes, "yes");
        var page = WebUtility.HtmlDecode(await (await client.GetAsync(yes)).Content.ReadAsStringAsync());

        Assert.Equal("/account/phone-claim?result=expired", answered.Headers.Location!.OriginalString);
        Assert.Contains("Посилання застаріло", page);
        var account = await FindAsync(accountId);
        Assert.Equal(email, account.UserName);
        Assert.False(account.PhoneNumberConfirmed);
    }

    [Fact]
    public async Task JustInsideTheLifetime_TheLinkStillWorks()
    {
        var (key, _, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (yes, _) = LinksOfTheLetter();
        using var client = NewClient();

        _factory.Clock.FixedNow = DateTimeOffset.UtcNow + PhoneClaim.Lifetime - TimeSpan.FromMinutes(5);
        var answered = await Answer(client, yes, "yes");

        Assert.Equal("/account/phone-claim?result=adopted", answered.Headers.Location!.OriginalString);
        Assert.Equal(key.Value, (await FindAsync(accountId)).UserName);
    }

    [Fact]
    public async Task ALinkThatIsNotThisOne_IsInvalid_WhateverIsWrongWithIt()
    {
        var (key, email, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (yes, _) = LinksOfTheLetter();
        var token = Uri.UnescapeDataString(Regex.Match(yes, @"token=([^&]+)").Groups[1].Value);
        var userPart = token[..32];
        using var client = NewClient();

        foreach (var bad in new[]
                 {
                     $"{userPart}.not-the-nonce",
                     $"{Guid.NewGuid():N}.{token[33..]}",
                     "garbage",
                     string.Empty,
                     $"{userPart}.",
                 })
        {
            var answered = await client.PostAsync("/account/phone-claim/resolve", new FormUrlEncodedContent(
                [new KeyValuePair<string, string>("token", bad), new KeyValuePair<string, string>("answer", "yes")]));
            Assert.Equal("/account/phone-claim?result=invalid", answered.Headers.Location!.OriginalString);
        }

        // A good token with an answer that is neither yes nor no is no answer either.
        var odd = await client.PostAsync("/account/phone-claim/resolve", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("token", token), new KeyValuePair<string, string>("answer", "maybe")]));
        Assert.Equal("/account/phone-claim?result=invalid", odd.Headers.Location!.OriginalString);

        var account = await FindAsync(accountId);
        Assert.Equal(email, account.UserName);
        Assert.False(account.PhoneNumberConfirmed);
    }

    [Fact]
    public async Task ANewerLetter_ReplacesTheOlder_AndTheOlderLinkIsInvalid()
    {
        var (key, _, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (oldYes, _) = LinksOfTheLetter();

        // Past the resend floor, the same person tries again: a second letter, and only the second counts.
        _factory.Clock.FixedNow = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(5);
        _factory.Sms.Sent.Clear();
        _factory.Email.Sent.Clear();
        await ProveTheNumberAsync(key);
        var (newYes, _) = LinksOfTheLetter();
        using var client = NewClient();

        var old = await Answer(client, oldYes, "yes");
        var current = await Answer(client, newYes, "yes");

        Assert.Equal("/account/phone-claim?result=invalid", old.Headers.Location!.OriginalString);
        Assert.Equal("/account/phone-claim?result=adopted", current.Headers.Location!.OriginalString);
        Assert.Equal(key.Value, (await FindAsync(accountId)).UserName);
    }

    [Fact]
    public async Task TheSamePersonPressingTwice_GetsOneLetter()
    {
        var (key, _, _) = await SeedLegacyAccountAsync();

        await ProveTheNumberAsync(key);
        _factory.Sms.Sent.Clear();
        var second = await ProveTheNumberAsync(key);

        Assert.Single(_factory.Email.Sent);
        Assert.Contains("claim=sent", second.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task AnAccountWithNoEmail_KeepsTheOldRefusal_AndNoLetterGoesAnywhere()
    {
        var (key, _, accountId) = await SeedLegacyAccountAsync(withEmail: false);

        var confirm = await ProveTheNumberAsync(key);

        Assert.Contains("error=phone_held_by_another_sign_in", confirm.Headers.Location!.OriginalString);
        Assert.DoesNotContain("claim=sent", confirm.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Email.Sent);
        Assert.False((await FindAsync(accountId)).PhoneNumberConfirmed);
    }

    // A person is never told a letter is on its way when it is not — and no claim is left lying around for a letter that was never sent.
    [Fact]
    public async Task WithNoMailTransport_TheDoorKeepsTheOldRefusal_AndLeavesNoPendingClaim()
    {
        _factory.Email.Configured = false;
        var (key, _, accountId) = await SeedLegacyAccountAsync();

        var confirm = await ProveTheNumberAsync(key);

        Assert.Contains("error=phone_held_by_another_sign_in", confirm.Headers.Location!.OriginalString);
        Assert.DoesNotContain("claim=sent", confirm.Headers.Location!.OriginalString);
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var account = await users.FindByIdAsync(accountId.ToString());
        Assert.Null(await users.GetAuthenticationTokenAsync(account!, "FlowOS", "PhoneClaim"));
    }

    [Fact]
    public async Task IfTheNumberBecameAnotherAccountsKeyMeanwhile_YesCannotAdopt_ButNoStillFreesIt()
    {
        var (key, email, accountId) = await SeedLegacyAccountAsync();
        await ProveTheNumberAsync(key);
        var (yes, no) = LinksOfTheLetter();

        // Somebody else registers the number between the letter and the click.
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var made = await users.CreateAsync(FlowOSUser.CreatePlatformUser(key));
            Assert.True(made.Succeeded);
        }

        using var client = NewClient();
        var adopted = await Answer(client, yes, "yes");

        Assert.Equal("/account/phone-claim?result=invalid", adopted.Headers.Location!.OriginalString);
        var account = await FindAsync(accountId);
        Assert.Equal(email, account.UserName);
        Assert.False(account.PhoneNumberConfirmed);

        var declined = await Answer(client, no, "no");
        Assert.Equal("/account/phone-claim?result=declined", declined.Headers.Location!.OriginalString);
        Assert.Null((await FindAsync(accountId)).PhoneNumber);
    }

    // The pair #5520 describes stays a refusal: a letter cannot choose between two accounts.
    [Fact]
    public async Task ANumberKeyedByOneAccountAndConfirmedByAnother_StillRefuses_AndSendsNoLetter()
    {
        var (key, _, _) = await SeedLegacyAccountAsync(confirmed: true, keyedShellToo: true);

        var confirm = await ProveTheNumberAsync(key);

        Assert.Contains("error=phone_split_across_accounts", confirm.Headers.Location!.OriginalString);
        Assert.Empty(_factory.Email.Sent);
    }

    [Fact]
    public async Task ThePage_AnswersTheSameWayForAnUnknownTokenAsForAWrongOne_AndNeverNamesAnAccount()
    {
        using var client = NewClient();

        var unknown = await (await client.GetAsync($"/account/phone-claim?token={Guid.NewGuid():N}.abc&answer=yes")).Content.ReadAsStringAsync();
        var garbage = await (await client.GetAsync("/account/phone-claim?token=garbage&answer=yes")).Content.ReadAsStringAsync();
        var none = await (await client.GetAsync("/account/phone-claim")).Content.ReadAsStringAsync();

        foreach (var page in new[] { unknown, garbage, none }.Select(WebUtility.HtmlDecode))
        {
            Assert.Contains("Посилання не діє", page);
            Assert.DoesNotContain("name=\"answer\"", page);
        }
    }

    [Theory]
    [InlineData("adopted", "Номер підтверджено")]
    [InlineData("declined", "Номер прибрано з профілю")]
    [InlineData("expired", "Посилання застаріло")]
    [InlineData("used", "Це посилання вже використано")]
    [InlineData("invalid", "Посилання не діє")]
    [InlineData("something-else", "Посилання не діє")]
    public async Task EachResult_HasItsOwnScreen_AndAnUnknownOneIsTheInvalidScreen(string result, string expected)
    {
        using var client = NewClient();

        var page = WebUtility.HtmlDecode(await (await client.GetAsync($"/account/phone-claim?result={result}")).Content.ReadAsStringAsync());

        Assert.Contains(expected, page);
        Assert.DoesNotContain("name=\"answer\"", page);
    }

    // ── helpers ─────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<(AccountPhoneKey Key, string Email, Guid AccountId)> SeedLegacyAccountAsync(
        bool withEmail = true, bool confirmed = false, bool keyedShellToo = false)
    {
        var n = Interlocked.Increment(ref _seedNumber);
        var key = AccountPhoneKey.Create($"+38068{n:D7}");
        var email = $"legacy-claim-{n}@example.com";
        var id = Guid.NewGuid();

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create($"+38050{n:D7}"));
        user.Id = id;
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        // The pre-#5135 shape, reached by editing: keyed by the email, carrying a number nobody proved.
        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.Email = withEmail ? email : null;
        user.NormalizedEmail = withEmail ? email.ToUpperInvariant() : null;
        user.PhoneNumber = key.Value;
        user.PhoneNumberConfirmed = confirmed;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("; ", updated.Errors.Select(e => e.Description)));

        if (keyedShellToo)
            Assert.True((await users.CreateAsync(FlowOSUser.CreatePlatformUser(key))).Succeeded);

        return (key, email, id);
    }

    private async Task<HttpResponseMessage> ProveTheNumberAsync(AccountPhoneKey key)
    {
        using var client = NewClient();
        await Start(client, key.Value);
        var message = _factory.Sms.Sent.Last(m => m.To == key.Value);
        var code = Regex.Match(message.Text, @"\d{4,8}").Value;
        return await Confirm(client, code);
    }

    private (string Yes, string No) LinksOfTheLetter()
    {
        var body = _factory.Email.Sent.Last().Body;
        string Link(string answer) => Regex.Match(body, @"https?://[^\s]*phone-claim\?token=[^\s&]+&answer=" + answer).Value;
        var yes = Link("yes");
        var no = Link("no");
        Assert.NotEmpty(yes);
        Assert.NotEmpty(no);
        return (ToPath(yes), ToPath(no));

        static string ToPath(string absolute) => new Uri(absolute).PathAndQuery;
    }

    private static Task<HttpResponseMessage> Answer(HttpClient client, string link, string answer)
    {
        var token = Uri.UnescapeDataString(Regex.Match(link, @"token=([^&]+)").Groups[1].Value);
        return client.PostAsync("/account/phone-claim/resolve", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("token", token), new KeyValuePair<string, string>("answer", answer)]));
    }

    private async Task<FlowOSUser> FindAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        return (await users.FindByIdAsync(id.ToString()))!;
    }

    private async Task<int> CountAccountsHoldingAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var forms = key.EquivalentStoredForms();
        return await Task.FromResult(users.Users.Count(u => u.PhoneNumber != null && forms.Contains(u.PhoneNumber)));
    }

    private string SoleCodeSentTo(AccountPhoneKey key)
    {
        var message = Assert.Single(_factory.Sms.Sent, m => m.To == key.Value);
        return Regex.Match(message.Text, @"\d{4,8}").Value;
    }

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [];

    private HttpClient NewClient()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"203.0.113.{Interlocked.Increment(ref _callerSeed) % 250 + 1}");
        return client;
    }

    private static Task<HttpResponseMessage> Start(HttpClient client, string phone) =>
        client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent([new KeyValuePair<string, string>("PhoneNumber", phone)]));

    private static Task<HttpResponseMessage> Confirm(HttpClient client, string code) =>
        client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent([new KeyValuePair<string, string>("Code", code)]));
}
