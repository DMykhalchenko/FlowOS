// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

public sealed record SendPhoneVerificationCodeCommand(string PhoneNumber, PhoneOtpPurpose Purpose);

public sealed class SendPhoneVerificationCodeHandler
{
    private readonly IPhoneVerificationCodeRepository _repository;
    private readonly ISmsSender _sender;
    private readonly TimeProvider _clock;
    private readonly ISmsAutofillDomain? _autofillDomain;

    public SendPhoneVerificationCodeHandler(
        IPhoneVerificationCodeRepository repository, ISmsSender sender, TimeProvider? clock = null, ISmsAutofillDomain? autofillDomain = null)
    {
        _repository = repository;
        _sender = sender;
        _clock = clock ?? TimeProvider.System;
        _autofillDomain = autofillDomain;
    }

    public async Task HandleAsync(SendPhoneVerificationCodeCommand command, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(command.PhoneNumber, out var phone))
            throw new InvalidOperationException("account.phone_key_invalid");

        // Fail loudly BEFORE minting a code nobody can receive — an unconfigured provider is an
        // operational gap, not something to hide behind a code the person will wait on forever.
        if (!_sender.IsConfigured)
            throw new InvalidOperationException("auth.sms_provider_not_configured");

        var otp = await IssueAsync(phone, command.Purpose, cancellationToken).ConfigureAwait(false);

        await SendIssuedAsync(otp, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// #5299 — texts a code that has ALREADY been issued, instead of minting one. The other half of
    /// <see cref="IssueAsync"/>: a caller that issued a code for a different channel and could not
    /// deliver it there has a persisted, unspent code in hand, and the only correct thing to do with it
    /// is to send THAT one. Minting a second is what this exists to stop — two rows for one phone, of
    /// which only the later-sent one ever reached anybody, while
    /// <see cref="IPhoneVerificationCodeRepository.FindLatestAsync"/> can only order them by
    /// <see cref="PhoneVerificationCode.CreatedAtUtc"/> and a random <c>Id</c> tiebreak. When the two
    /// share an instant that tiebreak can pick the undelivered one, and the person's real code is then
    /// refused AND charged an attempt against a ceiling of five.
    ///
    /// Guarded on <see cref="ISmsSender.IsConfigured"/> like <see cref="HandleAsync"/>, but for the
    /// other reason: there the check protects the ORDERING (never mint what cannot be sent), here the
    /// code already exists and the check simply sits next to the send it guards.
    /// </summary>
    public Task SendIssuedAsync(PhoneVerificationCode otp, CancellationToken cancellationToken)
        => SendIssuedAsync(otp, code => SmsTemplates.Code(code, _autofillDomain?.Domain), cancellationToken);

    // #6362 — a caller whose recipient did not ask for a code (a teacher typed their number) names WHY it
    // arrived, so an unexpected one can be recognised and ignored. The code itself is still minted here.
    public async Task SendIssuedAsync(
        PhoneVerificationCode otp, Func<string, string> composeMessage, CancellationToken cancellationToken)
    {
        // Whether the code is still usable is checked HERE rather than left to the caller, for the same
        // reason PhoneVerificationCode.Verify refuses a spent code instead of trusting the caller to
        // look first. Today's only caller hands over a code issued microseconds earlier, but "deliver a
        // code that already exists" is an invitation to a resend or retry caller, and the failure that
        // caller would produce is silent and paid for: an SMS carrying a code the confirm step refuses
        // on arrival.
        if (!otp.IsRedeemable(_clock.GetUtcNow()))
            throw new InvalidOperationException("auth.phone_otp_not_redeemable");

        if (!_sender.IsConfigured)
            throw new InvalidOperationException("auth.sms_provider_not_configured");

        var sent = await _sender
            .SendAsync(new SmsMessage(otp.Phone.Value, composeMessage(otp.Code)), cancellationToken)
            .ConfigureAwait(false);

        if (!sent)
            throw new InvalidOperationException("auth.phone_otp_send_failed");
    }

    /// <summary>
    /// Issues and persists a code WITHOUT choosing a delivery channel — the half of <see cref="HandleAsync"/>
    /// that has nothing to do with SMS specifically, pulled out so <see cref="PhoneVerificationCode"/>'s own
    /// invariants (lifetime, code shape, persist-before-send ordering) live in exactly one place regardless
    /// of which channel ends up delivering it. #5290 reuses this from
    /// <c>FlowOS.Web.Account.AccountEndpoints.HandleForgotPasswordPhone</c> for the Telegram channel; the
    /// caller owns delivering <see cref="PhoneVerificationCode.Code"/> on whatever channel it chose.
    ///
    /// Persisted BEFORE the caller sends anything, for the same reason <see cref="HandleAsync"/> always
    /// has: a process death between issuing and sending leaves an orphan row that simply expires unused,
    /// never a code the person actually received that Verify can't find.
    /// </summary>
    public async Task<PhoneVerificationCode> IssueAsync(
        AccountPhoneKey phone, PhoneOtpPurpose purpose, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        // #7496/DEC-282 item 4 — the resend interval is the SERVER's, per number and purpose, and it sits here because
        // every channel (SMS, Telegram, the page, the widget, the JSON door) mints its code through this method; a
        // counter in one page would leave the others free to resend at will. A purpose with no interval skips the read.
        if (PhoneOtpPolicy.ResendIntervalFor(purpose) > TimeSpan.Zero)
        {
            var latest = await _repository.FindLatestAsync(phone, purpose, cancellationToken).ConfigureAwait(false);
            var wait = latest?.SecondsUntilResend(now) ?? 0;
            if (wait > 0)
                throw PhoneOtpRefusedException.ResendTooSoon(wait);
        }

        var otp = PhoneVerificationCode.Issue(phone, purpose, PhoneVerificationCode.GenerateCode(), now);

        await _repository.AddAsync(otp, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return otp;
    }
}
