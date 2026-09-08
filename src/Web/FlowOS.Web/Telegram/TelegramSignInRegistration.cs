// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Telegram;

/// #5136 — completes a registration that began at `/start`, when the shared contact finally brings the
/// number. Behind a narrow interface for the same reason <see cref="IActorPhoneVerification"/> is: the
/// Telegram module must not reference Platform identity, so the host composes this.
public interface ITelegramSignInRegistration
{
    /// <summary>Creates the account this Telegram user claimed a code for and resolves that code.
    /// Returns false when there was no claim to complete — which is the ORDINARY case for a contact
    /// shared by someone who is merely verifying a phone, not registering.</summary>
    Task<bool> TryCompleteAsync(long telegramUserId, long chatId, string vouchedPhone, CancellationToken cancellationToken);
}

public sealed class TelegramSignInRegistration : ITelegramSignInRegistration
{
    private readonly ITelegramSignInCodeRepository _codes;
    private readonly IPlatformTelegramBindingRepository _bindings;
    private readonly UserManager<FlowOSUser> _userManager;
    private readonly RoleManager<FlowOSRole> _roleManager;
    private readonly ActivateStudentFacetHandler _activateStudent;
    private readonly TimeProvider _clock;
    private readonly ILogger<TelegramSignInRegistration> _logger;

    public TelegramSignInRegistration(
        ITelegramSignInCodeRepository codes,
        IPlatformTelegramBindingRepository bindings,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        ActivateStudentFacetHandler activateStudent,
        TimeProvider clock,
        ILogger<TelegramSignInRegistration> logger)
    {
        _codes = codes;
        _bindings = bindings;
        _userManager = userManager;
        _roleManager = roleManager;
        _activateStudent = activateStudent;
        _clock = clock;
        _logger = logger;
    }

    public async Task<bool> TryCompleteAsync(
        long telegramUserId, long chatId, string vouchedPhone, CancellationToken cancellationToken)
    {
        var code = await _codes.FindClaimedUnresolvedAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        if (code is null)
            return false;

        // The number Telegram vouched for is the key, and it must be canonical BEFORE anything is
        // created — an account whose key could not be parsed would be an account nobody can sign into.
        // Refusing here leaves the claimed code unresolved, so the person can start again rather than
        // owning a broken account (#5149 covers the plus-less shape this can arrive in).
        if (!AccountPhoneKey.TryCreate(vouchedPhone, out var phoneKey))
        {
            _logger.LogWarning(
                "Telegram vouched for a number that is not a usable account key; registration not completed");
            return false;
        }

        // #5397 — the key being taken is not a refusal, it is the OTHER case. DEC-116/117 make the phone
        // the account's identifier and Telegram one of several authenticators, so a person whose account
        // is keyed by this number and who has never linked Telegram must be able to link it now; there is
        // no other door that creates that first binding. Refusing here closed the loop instead: sign-in
        // needs a binding, registration needs a free key, and an existing account has neither — which
        // locked out every pre-existing account on prod the moment the phone door replaced the email one.
        if (await _userManager.FindByNameAsync(phoneKey.Value).ConfigureAwait(false) is { } existing)
            return await AdoptAsync(existing, code, telegramUserId, chatId, cancellationToken).ConfigureAwait(false);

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
            .FindAsync(_userManager, phoneKey, cancellationToken)
            .ConfigureAwait(false);

        if (conflicting is not null)
        {
            _logger.LogWarning(
                "A Telegram sign-in vouched for a number already held by account {AccountId}, whose key is "
                + "not that number (confirmed: {Confirmed}); refusing rather than creating a second "
                + "account. That account predates #5135 and needs its UserName migrated to the phone key",
                conflicting.AccountId,
                conflicting.Confirmed);
            return false;
        }

        var user = FlowOSUser.CreatePlatformUser(phoneKey);
        user.PhoneNumberConfirmed = true;

        var created = await _userManager.CreateAsync(user).ConfigureAwait(false);
        if (!created.Succeeded)
        {
            _logger.LogWarning(
                "Creating an account from a Telegram sign-in failed: {Errors}",
                string.Join("; ", created.Errors.Select(e => e.Description)));
            return false;
        }

        // Human-first Student, like every other sign-up door (#3225) — not a studio. Display name is the
        // phone until the person says otherwise: Telegram's own name is theirs to give, not ours to take.
        await AccountEndpoints.ProvisionStudentForNewUserAsync(
            user, phoneKey.Value, _userManager, _roleManager, _activateStudent, cancellationToken)
            .ConfigureAwait(false);

        var actorId = PlatformActorId.From(user.Id);
        var now = _clock.GetUtcNow();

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
        return true;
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
