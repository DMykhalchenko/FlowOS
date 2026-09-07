// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

public sealed record SendPhoneVerificationCodeCommand(string PhoneNumber);

public sealed class SendPhoneVerificationCodeHandler
{
    private readonly IPhoneVerificationCodeRepository _repository;
    private readonly ISmsSender _sender;
    private readonly TimeProvider _clock;

    public SendPhoneVerificationCodeHandler(
        IPhoneVerificationCodeRepository repository, ISmsSender sender, TimeProvider? clock = null)
    {
        _repository = repository;
        _sender = sender;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(SendPhoneVerificationCodeCommand command, CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(command.PhoneNumber, out var phone))
            throw new InvalidOperationException("account.phone_key_invalid");

        // Fail loudly BEFORE minting a code nobody can receive — an unconfigured provider is an
        // operational gap, not something to hide behind a code the person will wait on forever.
        if (!_sender.IsConfigured)
            throw new InvalidOperationException("auth.sms_provider_not_configured");

        var otp = await IssueAsync(phone, cancellationToken).ConfigureAwait(false);

        var sent = await _sender
            .SendAsync(new SmsMessage(phone.Value, BuildMessage(otp.Code)), cancellationToken)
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
    public async Task<PhoneVerificationCode> IssueAsync(AccountPhoneKey phone, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var otp = PhoneVerificationCode.Issue(phone, PhoneVerificationCode.GenerateCode(), now);

        await _repository.AddAsync(otp, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return otp;
    }

    private static string BuildMessage(string code) =>
        $"FlowOS: {code} — код підтвердження, дійсний {(int)PhoneVerificationCode.Lifetime.TotalMinutes} хв.";
}
