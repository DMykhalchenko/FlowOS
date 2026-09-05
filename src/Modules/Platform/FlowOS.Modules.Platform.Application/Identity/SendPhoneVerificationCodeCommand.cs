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

        var now = _clock.GetUtcNow();
        var otp = PhoneVerificationCode.Issue(phone, PhoneVerificationCode.GenerateCode(), now);

        // Persisted BEFORE the send, not after: if the process dies between the two, the worst case is
        // an orphan row that simply expires unused. The reverse order risks the opposite — a code the
        // person actually received that Verify can never find, because the row recording it never made
        // it to the database.
        await _repository.AddAsync(otp, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var sent = await _sender
            .SendAsync(new SmsMessage(phone.Value, BuildMessage(otp.Code)), cancellationToken)
            .ConfigureAwait(false);

        if (!sent)
            throw new InvalidOperationException("auth.phone_otp_send_failed");
    }

    private static string BuildMessage(string code) =>
        $"FlowOS: {code} — код підтвердження, дійсний {(int)PhoneVerificationCode.Lifetime.TotalMinutes} хв.";
}
