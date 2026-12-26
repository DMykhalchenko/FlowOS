// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Telegram;

/// #5136 — completes a registration that began at `/start`, when the shared contact finally brings the
/// number. Behind a narrow interface for the same reason <see cref="IActorPhoneVerification"/> is: the
/// Telegram module must not reference Platform identity, so the host composes this.
public interface ITelegramSignInRegistration
{
    /// <summary>Creates the account this Telegram user claimed a code for and resolves that code.</summary>
    /// <remarks>
    /// #5520 — this used to return <c>bool</c>, and the refusal added for a split number had to borrow
    /// <c>false</c>, which the caller reads as "not a registration" and answers by running ORDINARY phone
    /// verification. That verification confirms the vouched number onto the bound account — so a refusal
    /// expressed as <c>false</c> refused nothing and wrote the disputed number down as proved. Three
    /// outcomes, because there are three: carry on, done, and stop.
    /// </remarks>
    Task<TelegramSignInOutcome> TryCompleteAsync(long telegramUserId, long chatId, string vouchedPhone, CancellationToken cancellationToken);

    /// <summary>DEC-432 — with <c>Release.Account.KeyWithoutPhone</c> on, a new person who confirmed the sign-in number is given an account keyed by
    /// their Telegram id (<c>tg-&lt;id&gt;</c>), with no contact asked (item 8). <see cref="TelegramSignInOutcome.Refused"/> when that key is already an
    /// account's (item 9: one Telegram is the sign-in of one account; the operator merges).</summary>
    Task<TelegramSignInOutcome> BirthByIdAsync(long telegramUserId, long chatId, CancellationToken cancellationToken);

    /// <summary>#12209 — the same birth for a person Telegram itself vouched for through «Log In With Telegram» (OpenID Connect): no code to resolve. <paramref name="chatId"/> is the
    /// private chat the bot may write to (the user id), or null when the person did not grant `telegram:bot_access`, in which case no binding is written.
    /// <paramref name="name"/> is the usable name of Telegram's ID token (#12539, AccountEndpoints.UsableProviderName), or null for the placeholder and the name gate.</summary>
    Task<TelegramSignInOutcome> BirthByOidcAsync(long telegramUserId, long? chatId, string? name, CancellationToken cancellationToken);
}

public enum TelegramSignInOutcome
{
    /// There was no claim to complete — the ORDINARY case for a contact shared by someone merely
    /// verifying a phone. The caller carries on with verification.
    NotARegistration,

    /// The account was created or adopted and the code resolved; the person is signed in.
    Completed,

    /// Refused, and the caller must STOP rather than fall through to verification.
    Refused,
}

public sealed class TelegramSignInRegistration : ITelegramSignInRegistration
{
    private readonly ITelegramSignInCodeRepository _codes;
    private readonly IPlatformTelegramBindingRepository _bindings;
    private readonly UserManager<FlowOSUser> _userManager;
    private readonly RoleManager<FlowOSRole> _roleManager;
    private readonly ActivateStudentFacetHandler _activateStudent;
    private readonly TimeProvider _clock;
    private readonly FlowOS.Web.Booking.IPlatformConsentResolver _consent;
    private readonly ILogger<TelegramSignInRegistration> _logger;
    private readonly FlowOS.Web.Conversations.FounderWelcome _welcome;
    private readonly string _placeholderName;

    public TelegramSignInRegistration(
        ITelegramSignInCodeRepository codes,
        IPlatformTelegramBindingRepository bindings,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        ActivateStudentFacetHandler activateStudent,
        TimeProvider clock,
        FlowOS.Web.Booking.IPlatformConsentResolver consent,
        ILogger<TelegramSignInRegistration> logger,
        FlowOS.Web.Conversations.FounderWelcome welcome,
        IStringLocalizerFactory localizers)
    {
        // The webhook carries no person's language; the request culture is the platform's default. A factory, because PublicResource is internal.
        _placeholderName = localizers.Create(typeof(PublicResource))["Account.NewAccountPlaceholderName"].Value;
        _codes = codes;
        _bindings = bindings;
        _userManager = userManager;
        _roleManager = roleManager;
        _activateStudent = activateStudent;
        _clock = clock;
        _consent = consent;
        _logger = logger;
        _welcome = welcome;
    }

    public async Task<TelegramSignInOutcome> TryCompleteAsync(
        long telegramUserId, long chatId, string vouchedPhone, CancellationToken cancellationToken)
    {
        var code = await _codes.FindClaimedUnresolvedAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        if (code is null)
            return TelegramSignInOutcome.NotARegistration;

        // The number Telegram vouched for is the key, and it must be canonical BEFORE anything is
        // created — an account whose key could not be parsed would be an account nobody can sign into.
        // Refusing here leaves the claimed code unresolved, so the person can start again rather than
        // owning a broken account (#5149 covers the plus-less shape this can arrive in).
        if (!AccountPhoneKey.TryCreate(vouchedPhone, out var phoneKey))
        {
            _logger.LogWarning(
                "Telegram vouched for a number that is not a usable account key; registration not completed");
            return TelegramSignInOutcome.NotARegistration;
        }

        // #5397 — the key being taken is not a refusal, it is the OTHER case. DEC-116/117 make the phone
        // the account's identifier and Telegram one of several authenticators, so a person whose account
        // is keyed by this number and who has never linked Telegram must be able to link it now; there is
        // no other door that creates that first binding. Refusing here closed the loop instead: sign-in
        // needs a binding, registration needs a free key, and an existing account has neither — which
        // locked out every pre-existing account on prod the moment the phone door replaced the email one.
        if (await _userManager.FindByNameAsync(phoneKey.Value).ConfigureAwait(false) is { } existing)
        {
            // #5520 — the SAME question the guard below asks, asked before adopting, because a split that
            // already exists never reaches it: this branch returns first. Fixing only the phone/OTP door
            // would repeat this file's own history — #5401 gave this door the create-path guard and the
            // other door went without it for weeks, which is the "duplicated by omission" the comment
            // below is about. One door short is how that happened; it is not happening twice.
            //
            // Adopting into one of two accounts answering to one identifier is the worst available move:
            // it would bind Telegram to whichever the key happens to name, and Telegram is precisely the
            // authenticator the person would then be told to use.
            var split = await AccountPhoneConflictLookup
                .FindAsync(_userManager, phoneKey, excluding: existing.Id, cancellationToken)
                .ConfigureAwait(false);

            // Gated on CONFIRMED, and that is the whole difference between a split and a stale claim.
            // Confirmed means the other account PROVED this number. Unconfirmed means it merely typed it
            // — and Telegram has just vouched for the person holding it, which outranks a claim. Refusing
            // on an unconfirmed claim would let anyone lock the rightful owner out of their only key by
            // typing their number into a registration form, and a phone-keyed account has no password to
            // fall back on (DEC-116). Same claim-versus-proof rule the create path below states.
            if (split is { Confirmed: true })
            {
                _logger.LogWarning(
                    "A Telegram sign-in vouched for a number held by BOTH account {ResolvedAccountId} "
                    + "(keyed by it) and account {OtherAccountId}, which has CONFIRMED it. Refusing to "
                    + "adopt either; the pair needs a deliberate merge (#5520)",
                    existing.Id,
                    split.AccountId);
                return TelegramSignInOutcome.Refused;
            }

            return await AdoptAsync(existing, code, telegramUserId, chatId, cancellationToken).ConfigureAwait(false)
                ? TelegramSignInOutcome.Completed
                : TelegramSignInOutcome.NotARegistration;
        }

        // #5400 — the lookup above sees only accounts KEYED by the phone, which since #5135 means
        // `UserName`. An account created BEFORE that keeps an email-shaped UserName while still holding
        // the number in PhoneNumber — set either by ActorPhoneVerification (#4788, which confirms it) or
        // simply typed at registration (which does not) — so such an account is invisible above while
        // holding the very number Telegram has just vouched for.
        //
        // Creating a second account there is worse than refusing. The person lands in an empty account
        // while their real one still answers to the same number, and NOTHING reports it: there is no
        // unique constraint on PhoneNumber (#5135 relies on Identity's NormalizedUserName index instead),
        // and from the browser the sign-in simply succeeds. Refusing is recoverable — the account needs
        // its UserName migrated to the phone key, and until then this says so out loud.
        //
        // Deliberately NOT narrowed to PhoneNumberConfirmed, and this is the whole correction: an earlier
        // version of this guard required it and so fired on NOTHING. Measured on prod 2026-09-08 — all
        // six accounts carrying a phone under an email-shaped UserName have PhoneNumberConfirmed = false,
        // INCLUDING the one this defect had already duplicated. The confirmed/unconfirmed distinction is
        // real but does not change the answer: confirmed means the number is proven to be that account's,
        // unconfirmed means it is merely claimed and Telegram's evidence outranks the claim — yet in
        // neither case is "create a second account answering to the same identifier" the right move.
        // DEC-116/117 make the phone the IDENTIFIER, so an ambiguous identifier must be resolved by a
        // person, not silently duplicated. The cost of the wider guard is that a stale claim by someone
        // else can block a registration; that failure is loud, logged and fixable, which is exactly what
        // the duplicate it replaces was not.
        // #5403 — the check itself moved to AccountPhoneConflictLookup so the phone/OTP door asks the
        // IDENTICAL question. It was duplicated-by-omission before: this door got the guard in #5401
        // and that one never had it, so the same defect stayed open at the second door while the first
        // was reported fixed. #5405 then made the comparison canonical rather than by stored spelling.
        var conflicting = await AccountPhoneConflictLookup
            .FindAsync(_userManager, phoneKey, excluding: null, cancellationToken)
            .ConfigureAwait(false);

        if (conflicting is not null)
        {
            _logger.LogWarning(
                "A Telegram sign-in vouched for a number already held by account {AccountId}, whose key is "
                + "not that number (confirmed: {Confirmed}); refusing rather than creating a second "
                + "account. That account predates #5135 and needs its UserName migrated to the phone key",
                conflicting.AccountId,
                conflicting.Confirmed);
            return TelegramSignInOutcome.NotARegistration;
        }

        var user = FlowOSUser.CreatePlatformUser(phoneKey);
        user.PhoneNumberConfirmed = true;

        await user.AcceptDocumentsInForceAsync(_consent, _clock, cancellationToken).ConfigureAwait(false);
        var created = await _userManager.CreateAsync(user).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            _logger.LogWarning(
                "Creating an account from a Telegram sign-in failed: {Errors}",
                string.Join("; ", created.Errors.Select(e => e.Description)));
            return TelegramSignInOutcome.NotARegistration;
        }

        // Human-first Student, like every other sign-up door (#3225) — not a studio. Display name is the
        // phone until the person says otherwise: Telegram's own name is theirs to give, not ours to take.
        await AccountEndpoints.ProvisionStudentForNewUserAsync(
            user, phoneKey.Value, _userManager, _roleManager, _activateStudent, cancellationToken)
            .ConfigureAwait(false);

        var actorId = PlatformActorId.From(user.Id);
        var now = _clock.GetUtcNow();
        // D52-X60a — the bot's webhook, not the person's browser, carries this request: their language is unknown, so Ukrainian.
        _welcome.QueueStudent(actorId, personsOwnRequest: false);

        // The binding is created ALREADY ACTIVATED: the person has just proved this Telegram account is
        // theirs by sharing a contact from it, which is the same evidence Activate() records elsewhere.
        var binding = PlatformTelegramBinding.Issue(actorId, PlatformTelegramBinding.NewCode(), now);
        binding.Activate(telegramUserId, chatId, now);
        await _bindings.AddAsync(binding, cancellationToken).ConfigureAwait(false);

        // LAST, and only now: the code becomes spendable once there is an account to sign into. Every
        // step above could still have refused, and a browser waiting on the page must never be sent to
        // sign in to something that does not exist.
        code.Resolve(now);

        // #5138 — this resolution CREATED the account, unlike every other caller of Resolve. The
        // browser's completion endpoint reads this to route a fresh, backup-less account into the
        // "secure your account" nudge instead of straight into the feed.
        code.MarkAsNewAccountRegistration();

        await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TelegramSignInOutcome.Completed;
    }

    public async Task<TelegramSignInOutcome> BirthByIdAsync(long telegramUserId, long chatId, CancellationToken cancellationToken)
    {
        var code = await _codes.FindClaimedUnresolvedAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        if (code is null)
            return TelegramSignInOutcome.NotARegistration;

        var outcome = await BirthAsync(telegramUserId, chatId, name: null, cancellationToken).ConfigureAwait(false);
        if (outcome != TelegramSignInOutcome.Completed)
            return outcome;

        code.Resolve(_clock.GetUtcNow());
        code.MarkAsNewAccountRegistration();
        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TelegramSignInOutcome.Completed;
    }

    public Task<TelegramSignInOutcome> BirthByOidcAsync(long telegramUserId, long? chatId, string? name, CancellationToken cancellationToken) =>
        BirthAsync(telegramUserId, chatId, name, cancellationToken);

    private async Task<TelegramSignInOutcome> BirthAsync(long telegramUserId, long? chatId, string? name, CancellationToken cancellationToken)
    {
        // The caller reaches here only when this id has no active binding, so an account already keyed by it has lost its binding — revoked by an
        // operator, or never written. Signing in would hand it over on a binding nobody re-proved; a second account cannot exist (the key is unique).
        if (await _userManager.FindByNameAsync(FlowOSUser.TelegramKey(telegramUserId)).ConfigureAwait(false) is { } keyed)
        {
            _logger.LogWarning(
                "A Telegram sign-in by id {TelegramUserId} found account {AccountId} keyed by it with no active binding; refusing (DEC-432 item 9)",
                telegramUserId,
                keyed.Id);
            return TelegramSignInOutcome.Refused;
        }

        var user = FlowOSUser.CreateTelegramKeyedUser(telegramUserId);
        await user.AcceptDocumentsInForceAsync(_consent, _clock, cancellationToken).ConfigureAwait(false);
        var created = await _userManager.CreateAsync(user).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            _logger.LogWarning(
                "Creating a Telegram-keyed account failed: {Errors}",
                string.Join("; ", created.Errors.Select(e => e.Description)));
            return TelegramSignInOutcome.NotARegistration;
        }

        var actorId = PlatformActorId.From(user.Id);
        var now = _clock.GetUtcNow();
        try
        {
            // The code door's update carries no name: a placeholder until the new-account name gate. «Log In With Telegram» does — Telegram gives it with
            // the `profile` scope — and it names the account, as Google's and Facebook's do (#12539, owner 2026-12-10).
            await AccountEndpoints.ProvisionStudentForNewUserAsync(
                user, name ?? _placeholderName, _userManager, _roleManager, _activateStudent, cancellationToken)
                .ConfigureAwait(false);

            // Activated at once: the person has just typed, in this Telegram chat, the number shown on the screen that asked for the sign-in.
            if (chatId is { } chat)
            {
                var binding = PlatformTelegramBinding.Issue(actorId, PlatformTelegramBinding.NewCode(), now);
                binding.Activate(telegramUserId, chat, now);
                await _bindings.AddAsync(binding, cancellationToken).ConfigureAwait(false);
                await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // Review of #12176 — an account keyed by this id with no binding is one nobody can reach (a second attempt is refused as a key with
            // no binding), so a half-made birth is undone, as the e-mail birth undoes one whose provider login does not attach.
            _logger.LogError(ex, "A Telegram-keyed birth for {TelegramUserId} failed after the account was created; undoing it", telegramUserId);
            await _userManager.DeleteAsync(user).ConfigureAwait(false);
            return TelegramSignInOutcome.NotARegistration;
        }

        _welcome.QueueStudent(actorId, personsOwnRequest: false);
        return TelegramSignInOutcome.Completed;
    }

    /// <summary>#5397 — gives an EXISTING phone-keyed account its first Telegram authenticator, using the
    /// same evidence a registration uses: a contact shared from this Telegram account, which Telegram
    /// vouches for, naming the very number the account is keyed by. Nothing is created here, which is the
    /// whole difference from the path above — so the code resolves WITHOUT
    /// <see cref="TelegramSignInCode.MarkAsNewAccountRegistration"/> and the browser lands on the feed
    /// rather than on the "secure your account" nudge an account with authenticators does not need.</summary>
    private async Task<bool> AdoptAsync(
        FlowOSUser existing, TelegramSignInCode code, long telegramUserId, long chatId,
        CancellationToken cancellationToken)
    {
        var actorId = PlatformActorId.From(existing.Id);

        // Deliberately narrow: only an account with NO Telegram authenticator yet. An account that
        // already has one, reached by a DIFFERENT Telegram account (this method is only called when the
        // caller has no binding of its own), means the number has moved between Telegram accounts. That
        // may well be legitimate — but adopting silently would also be an account-takeover path for
        // anyone who acquires a recycled number, and which evidence should settle it is a decision to
        // take deliberately rather than a branch to fall into. Refused and logged until then.
        if (await _bindings.HasActiveBindingAsync(actorId, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogWarning(
                "A Telegram sign-in vouched for a number whose account already verifies with a different "
                + "Telegram account; not adopting");
            return false;
        }

        var now = _clock.GetUtcNow();

        // Activated on creation, for the same reason the registration path states: sharing the contact IS
        // the proof this Telegram account is theirs.
        var binding = PlatformTelegramBinding.Issue(actorId, PlatformTelegramBinding.NewCode(), now);
        binding.Activate(telegramUserId, chatId, now);
        await _bindings.AddAsync(binding, cancellationToken).ConfigureAwait(false);

        // Last, as above: spendable only once the binding that gives it meaning exists.
        code.Resolve(now);

        await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("An existing phone-keyed account gained its first Telegram authenticator");
        return true;
    }
}
