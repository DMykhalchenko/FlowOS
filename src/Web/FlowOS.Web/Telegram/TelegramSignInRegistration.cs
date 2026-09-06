// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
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

        // The key must be free. Telegram vouches for the number, not for the absence of an account
        // already holding it — someone who registered earlier and then unbound would otherwise get a
        // duplicate-key failure from the database instead of an answer.
        if (await _userManager.FindByNameAsync(phoneKey.Value).ConfigureAwait(false) is not null)
        {
            _logger.LogInformation("A sign-in registration named a phone key that already has an account");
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
        var binding = PlatformTelegramBinding.Issue(actorId, code.Code, now);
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
}
