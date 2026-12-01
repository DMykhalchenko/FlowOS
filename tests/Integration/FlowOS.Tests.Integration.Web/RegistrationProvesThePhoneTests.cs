// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Web.Account;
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
        Assert.Contains("gate=new-account", confirm.Headers.Location!.OriginalString);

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
        Assert.DoesNotContain("gate=new-account", confirm.Headers.Location!.OriginalString);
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

    // The way out of the code step: cancels the attempt and drops the payload. The number is not in the address
    // (#11915): the number step gets it back from the browser's own memory of the last submit (auth-phone-memory.js).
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
        Assert.DoesNotContain("phone=", location);
        Assert.DoesNotContain(Uri.EscapeDataString(key.Value), location);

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

    /// #5403 — the case <see cref="AKnownNumber_SignsInInsteadOfCreatingASecondAccount"/> cannot see.
    /// That test seeds an account KEYED by the number, which `FindByNameAsync` finds. An account made
    /// before #5135 keeps an email-shaped UserName while still holding the number in PhoneNumber, so it
    /// is invisible to that lookup while holding the very number the code has just proved — and the
    /// door then created a SECOND account and signed the person into the empty one. Already realised on
    /// production.
    ///
    /// Asserted by COUNTING accounts, not by reading the redirect: a duplicate is invisible from the
    /// browser, which is exactly how this shipped and stayed unreported.
    ///
    /// Three cases, and the third is the one that matters most. Both confirmation states occur (prod
    /// carried only the unconfirmed one, so a confirmed-only guard fires on nothing — #5400 shipped
    /// exactly that and it was inert). The LOCAL-FORMAT case is the #5405 correction: the number is the
    /// same number, stored as 0XXXXXXXXX, and a guard comparing the canonical SPELLING misses it while
    /// looking like it works.
    [Theory]
    [InlineData("+380681110020", true, false)]
    [InlineData("+380681110021", false, false)]
    [InlineData("+380681110022", false, true)]
    public async Task ANumberHeldByAnEmailKeyedAccount_IsRefusedRatherThanDuplicated(
        string phone, bool confirmed, bool storedInLocalForm)
    {
        var key = AccountPhoneKey.Create(phone);
        var stored = storedInLocalForm ? "0" + key.Value[4..] : key.Value;
        var email = $"legacy{key.Value[^4..]}@example.com";

        await SeedEmailKeyedAccountHoldingAsync(email, stored, confirmed);

        // The premise, asserted rather than assumed: the row is NOT keyed by the number, it really
        // carries the confirmation state this case is about, and it really is stored in the spelling
        // this case is about. Without this a fixture whose update silently did not stick would make the
        // guard correctly do nothing, and the test would measure the fixture instead of the door.
        using (var check = _factory.Services.CreateScope())
        {
            var users = check.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var legacy = users.Users.Single(u => u.Email == email);
            Assert.Equal(email, legacy.UserName);
            Assert.Equal(stored, legacy.PhoneNumber);
            Assert.Equal(confirmed, legacy.PhoneNumberConfirmed);
            Assert.Null(await users.FindByNameAsync(key.Value));
        }

        Assert.Equal(1, await CountAccountsHoldingAsync(key));

        using var client = NewClient();
        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.Contains("error=phone_held_by_another_sign_in", confirm.Headers.Location!.OriginalString);

        // The assertion the browser cannot make: no second account, and nobody signed in.
        Assert.Equal(1, await CountAccountsHoldingAsync(key));
        Assert.DoesNotContain(
            confirm.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    /// #5520 — the pair that ALREADY EXISTS, which is the one case #5403's guard cannot reach: it runs
    /// on the CREATE path, and a split never gets there. FindByNameAsync resolves the phone-keyed
    /// account and the door signs the person in before any conflict question is asked.
    ///
    /// Measured on prod 2026-09-09: one number carried both a phone-keyed shell and the person's real
    /// email-keyed account, and the door signed them into the shell — while their email, password and
    /// activated Telegram binding sat on the other account. It SUCCEEDED, so nothing reported it and the
    /// person read it as "the code never came".
    ///
    /// The fixture seeds the pair directly instead of driving the door twice, deliberately: since #5403
    /// the door can no longer produce one. That is the point — this asserts the case the guard cannot
    /// reach, not the case it prevents.
    [Fact]
    public async Task ANumberHeldByBothAPhoneKeyedAndAnEmailKeyedAccount_IsRefusedRatherThanSigningIntoEither()
    {
        var key = AccountPhoneKey.Create("+380681110023");
        var email = $"split{key.Value[^4..]}@example.com";

        // Order matters and mirrors what actually happened on prod: the email-keyed account existed
        // first (2026-09-03), the phone-keyed shell was created five days later. It is also the only
        // order that BUILDS — SeedEmailKeyedAccountHolding mints through CreatePlatformUser, which keys
        // by the phone before renaming, so seeding the shell first makes that temporary key collide.
        await SeedEmailKeyedAccountHoldingAsync(email, key.Value, confirmed: true);
        await SeedPhoneKeyedAccountAsync(key);

        // The premise, asserted rather than assumed: this really is a SPLIT — one account keyed by the
        // number AND another holding it. A fixture that built only one of the two would leave the door
        // correctly signing someone in, and the test would pass for the wrong reason.
        Assert.Equal(2, await CountAccountsHoldingAsync(key));
        using (var check = _factory.Services.CreateScope())
        {
            var users = check.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            Assert.NotNull(await users.FindByNameAsync(key.Value));
            Assert.Equal(email, users.Users.Single(u => u.Email == email).UserName);
        }

        using var client = NewClient();
        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);

        // Its OWN code, not the create path's: that one's remedy is a UserName migration, this one's is
        // a merge, and one word for both would hide the difference from whoever reads the logs.
        Assert.Contains("error=phone_split_across_accounts", confirm.Headers.Location!.OriginalString);

        // The assertions the browser cannot make: nobody was signed in, and the door resolved nothing
        // on its own — which of the two accounts is the person's is not a question an OTP can answer.
        Assert.Equal(2, await CountAccountsHoldingAsync(key));
        Assert.DoesNotContain(
            confirm.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    /// #5520 — the source of a CONFIRMED split, closed at the write rather than only handled at the
    /// doors. ActorPhoneVerification overwrites an account's number with whatever Telegram vouched for,
    /// deliberately and for good reasons — but "this number is mine" and "this number is not already
    /// somebody's account key" are two claims, and Telegram vouches only for the first.
    ///
    /// This matters BECAUSE of the guard added in this change, not despite it: once the doors refuse a
    /// confirmed split, an unchecked write here becomes a way to lock the rightful owner out of an
    /// account whose only key is that number. The refusal below is what stops the guard from being a
    /// weapon.
    [Fact]
    public async Task ConfirmingANumberThatIsAnotherAccountsKey_IsRefused_ButAFreeNumberIsConfirmed()
    {
        var taken = AccountPhoneKey.Create("+380681110026");
        var free = AccountPhoneKey.Create("+380681110027");

        await SeedPhoneKeyedAccountAsync(taken);
        var sharer = await SeedEmailKeyedSharerAsync($"sharer{taken.Value[^4..]}@example.com");

        using var scope = _factory.Services.CreateScope();
        var phones = scope.ServiceProvider.GetRequiredService<IActorPhoneVerification>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        Assert.False(await phones.ConfirmAsync(sharer, taken.Value, CancellationToken.None));

        // The refusal did not merely return false — it wrote nothing. Asserting the return alone would
        // pass for a method that refused after already overwriting the number.
        var after = await users.FindByIdAsync(sharer.ToString());
        Assert.NotEqual(taken.Value, after!.PhoneNumber);

        // The control, and the reason the refusal means something: the SAME call on a number nobody is
        // keyed by still confirms. Without it, a method that refused everything would pass above.
        Assert.True(await phones.ConfirmAsync(sharer, free.Value, CancellationToken.None));
        var confirmed = await users.FindByIdAsync(sharer.ToString());
        Assert.Equal(free.Value, confirmed!.PhoneNumber);
        Assert.True(confirmed.PhoneNumberConfirmed);
    }

    /// #5552 — the shape the #5520 guard above cannot see, and the one prod actually carried
    /// (flowos-ops#1984). The conflicting account is EMAIL-KEYED and holds the number in PhoneNumber, so
    /// `FindByNameAsync(key)` — which reads UserName — finds nothing and the write goes through,
    /// manufacturing the confirmed split the sign-in doors then refuse for both accounts.
    ///
    /// The test above cannot fail for this: its conflicting account is phone-keyed, which is precisely
    /// what the narrow lookup does find. Two tests, because one guard's coverage passing over another
    /// guard's gap is exactly how this shipped green.
    ///
    /// The control is the second half and is not optional: an account that merely CLAIMS the number
    /// (unconfirmed) must NOT block the write. Refusing on a claim would hand any stranger a way to
    /// freeze the rightful owner's Telegram verification from an unrelated form — and the Telegram
    /// evidence outranks a typed claim. Without this half, a guard that refused every non-keyed holder
    /// would pass the refusal above.
    [Fact]
    public async Task ConfirmingANumberAnEmailKeyedAccountHoldsCONFIRMED_IsRefused_ButAMereClaimIsNot()
    {
        var proved = AccountPhoneKey.Create("+380681110028");
        var claimed = AccountPhoneKey.Create("+380681110029");

        await SeedEmailKeyedAccountHoldingAsync($"held{proved.Value[^4..]}@example.com", proved.Value, confirmed: true);
        await SeedEmailKeyedAccountHoldingAsync($"held{claimed.Value[^4..]}@example.com", claimed.Value, confirmed: false);
        var sharer = await SeedEmailKeyedSharerAsync($"sharer{proved.Value[^4..]}@example.com");

        using var scope = _factory.Services.CreateScope();
        var phones = scope.ServiceProvider.GetRequiredService<IActorPhoneVerification>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        Assert.False(await phones.ConfirmAsync(sharer, proved.Value, CancellationToken.None));

        // Refused BEFORE writing, not after — the return value alone would pass for a method that
        // overwrote the number and then reported failure.
        var after = await users.FindByIdAsync(sharer.ToString());
        Assert.NotEqual(proved.Value, after!.PhoneNumber);

        Assert.True(await phones.ConfirmAsync(sharer, claimed.Value, CancellationToken.None));
        var confirmed = await users.FindByIdAsync(sharer.ToString());
        Assert.Equal(claimed.Value, confirmed!.PhoneNumber);
        Assert.True(confirmed.PhoneNumberConfirmed);
    }

    /// #5552, found in review — one holder MASKING another, which is the shape the two halves above
    /// cannot reach because each seeds a single other holder.
    ///
    /// `AccountPhoneConflictLookup` answers with ONE account, and the guard reads `is { Confirmed: true }`.
    /// So while the lookup was ordered by Id alone, a merely CLAIMED holder that sorted first hid a PROVED
    /// one that sorted later, and the guard passed on the strength of the account it did not need to know
    /// about — the lookup answering honestly about the wrong row. Three accounts holding one number is not
    /// hypothetical; the lookup's own remarks say so, and prod carried two (flowos-ops#1984).
    ///
    /// The Ids are FIXED rather than random on purpose: with random ones this passes half the time by
    /// coincidence, which is the same as not testing it. The claimed holder is given the Id that sorts
    /// FIRST, so the masking really is set up and the refusal cannot come from ordering luck.
    [Fact]
    public async Task AClaimedHolderSortingFirst_DoesNotMaskAConfirmedOne()
    {
        var key = AccountPhoneKey.Create("+380681110030");

        await SeedEmailKeyedAccountHoldingAsync(
            $"claim{key.Value[^4..]}@example.com", key.Value, confirmed: false,
            id: new Guid("00000000-0000-0000-0000-000000000001"));
        await SeedEmailKeyedAccountHoldingAsync(
            $"held{key.Value[^4..]}@example.com", key.Value, confirmed: true,
            id: new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"));

        var sharer = await SeedEmailKeyedSharerAsync($"sharer{key.Value[^4..]}@example.com");

        using var scope = _factory.Services.CreateScope();
        var phones = scope.ServiceProvider.GetRequiredService<IActorPhoneVerification>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        Assert.False(await phones.ConfirmAsync(sharer, key.Value, CancellationToken.None));

        var after = await users.FindByIdAsync(sharer.ToString());
        Assert.NotEqual(key.Value, after!.PhoneNumber);

        // Named the PROVED holder, not the one that merely sorted first — this is the half that fails
        // when the ordering regresses, and the log line a merge would be driven from.
        var conflict = await AccountPhoneConflictLookup.FindAsync(
            users, key, excluding: sharer, CancellationToken.None);
        Assert.Equal(new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"), conflict!.AccountId);
    }

    /// An account that shares a contact: email-keyed, carrying no number of its own yet.
    private async Task<Guid> SeedEmailKeyedSharerAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(
            // A throwaway key this helper immediately renames away from. It must be UNIQUE, not
            // unpredictable — Random.Shared is neither needed nor allowed here (CA5394, and CI builds
            // warnings-as-errors), so it counts instead of guessing.
            AccountPhoneKey.Create($"+38068111{9000 + Interlocked.Increment(ref _sharerSeed):D4}"));
        var created = await users.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.Email = email;
        user.PhoneNumber = null;
        user.PhoneNumberConfirmed = false;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("; ", updated.Errors.Select(e => e.Description)));
        return user.Id;
    }

    /// #5520 — the control for the refusal above, and the rule it enforces: the guard fires on a PROVED
    /// second holder, never on a claimed one.
    ///
    /// Without this the guard is a lock-out. A phone-keyed account has no password (DEC-116 — email and
    /// password are added later, from settings), so its ONLY key is the number; refusing its sign-in
    /// because some other account merely typed that number would hand any stranger a way to lock the
    /// rightful owner out, permanently, from a registration form. Confirmed means proved; unconfirmed
    /// means claimed, and the OTP this person just spent outranks a claim.
    [Fact]
    public async Task ANumberOnlyCLAIMEDByAnotherAccount_StillSignsTheKeyHolderIn()
    {
        var key = AccountPhoneKey.Create("+380681110025");
        var email = $"claim{key.Value[^4..]}@example.com";

        await SeedEmailKeyedAccountHoldingAsync(email, key.Value, confirmed: false);
        await SeedPhoneKeyedAccountAsync(key);

        using var client = NewClient();
        await Start(client, key.Value);
        var confirm = await Confirm(client, SoleCodeSentTo(key));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.DoesNotContain("error=", confirm.Headers.Location!.OriginalString);

        // Signed in — the positive half. Asserting only the absence of an error would also pass for a
        // door that redirected somewhere harmless without authenticating anyone.
        Assert.Contains(
            confirm.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.Contains(".AspNetCore.Identity.Application", StringComparison.Ordinal));
    }

    /// #5520 — the new primitive both doors now share, tested where it is decided rather than twice
    /// through two front doors. `excluding` is what makes the sign-in question answerable at all: on the
    /// CREATE path nothing is keyed by the number yet, so every match is somebody else; on the SIGN-IN
    /// path the resolved account holds the number too and would match ITSELF, turning "does somebody else
    /// hold this" into "always yes" — a guard that refuses every sign-in.
    ///
    /// Both directions are asserted in one test on purpose. Either alone passes for the wrong reason: the
    /// exclusion alone passes if the lookup finds nothing at all, and the inclusion alone passes if it
    /// excludes nothing.
    [Fact]
    public async Task TheConflictLookup_ExcludesTheNamedAccount_AndStillFindsTheOtherHolder()
    {
        var key = AccountPhoneKey.Create("+380681110024");
        var email = $"split{key.Value[^4..]}@example.com";

        await SeedEmailKeyedAccountHoldingAsync(email, key.Value, confirmed: true);
        await SeedPhoneKeyedAccountAsync(key);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var phoneKeyed = await users.FindByNameAsync(key.Value);
        var emailKeyed = users.Users.Single(u => u.Email == email);
        Assert.NotNull(phoneKeyed);

        // Excluding the phone-keyed account still finds the email-keyed holder — this is the split.
        var seenFromSignIn = await AccountPhoneConflictLookup.FindAsync(
            users, key, excluding: phoneKeyed!.Id, CancellationToken.None);
        Assert.NotNull(seenFromSignIn);
        Assert.Equal(emailKeyed.Id, seenFromSignIn!.AccountId);

        // Excluding the email-keyed one finds the phone-keyed one — so the exclusion really is an
        // exclusion of the named account, not a filter that happens to drop one shape.
        var mirrored = await AccountPhoneConflictLookup.FindAsync(
            users, key, excluding: emailKeyed.Id, CancellationToken.None);
        Assert.NotNull(mirrored);
        Assert.Equal(phoneKeyed.Id, mirrored!.AccountId);
    }

    /// The half the door still builds normally: an account KEYED by the number. CreatePlatformUser sets
    /// both UserName and PhoneNumber from the key, so nothing needs editing here — unlike its
    /// email-keyed sibling below.
    private async Task SeedPhoneKeyedAccountAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var created = await users.CreateAsync(FlowOSUser.CreatePlatformUser(key), Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
    }

    /// The legacy shape, reached by EDITING rather than building: CreatePlatformUser cannot construct a
    /// non-phone UserName at all, which is #5135 working as intended.
    /// <param name="id">
    /// Fixed only where the ORDER between two seeded accounts is what the test is about (#5552); left
    /// null everywhere else, so nothing accidentally depends on an Id a test did not choose.
    /// </param>
    private async Task SeedEmailKeyedAccountHoldingAsync(
        string email, string stored, bool confirmed, Guid? id = null)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(stored));
        if (id is { } fixedId)
            user.Id = fixedId;

        var created = await users.CreateAsync(user, Password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));

        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.Email = email;
        user.PhoneNumber = stored;
        user.PhoneNumberConfirmed = confirmed;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("; ", updated.Errors.Select(e => e.Description)));
    }

    // Counts CANONICALLY — every spelling that resolves to this key, plus an account keyed by it —
    // because a count that only matched the canonical spelling would miss the very row the
    // local-format case is about and report 0 where the truth is 1.
    private async Task<int> CountAccountsHoldingAsync(AccountPhoneKey key)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var forms = key.EquivalentStoredForms();
        return await Task.FromResult(
            users.Users.Count(u => (u.PhoneNumber != null && forms.Contains(u.PhoneNumber)) || u.UserName == key.Value));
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

    private static int _sharerSeed;

    private static int _callerSeed;

    private static Task<HttpResponseMessage> Start(HttpClient client, string phone) =>
        client.PostAsync("/account/sign-in/phone", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("PhoneNumber", phone)]));

    private static Task<HttpResponseMessage> Confirm(HttpClient client, string code) =>
        client.PostAsync("/account/sign-in/phone/confirm", new FormUrlEncodedContent(
            [new KeyValuePair<string, string>("Code", code)]));
}
