// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;

namespace FlowOS.Modules.Platform.Application.Merges;

/// <summary>
/// DEC-315 item 3 (#7579): after an account merge the person is told once, by SMS to the phone of the account that survives — a merge
/// changes what they sign in with and nothing used to say so. The text carries no number and no name; the caller supplies the words.
/// </summary>
public sealed record NotifyMergeSurvivorCommand(Guid SurvivorAccountId, string Text);

public enum MergeSurvivorNotice
{
    Sent = 0,
    NoPhone = 1,
}

public sealed class NotifyMergeSurvivorHandler(IAccountMergeStore store, ISmsSender sms)
{
    /// <returns><see cref="MergeSurvivorNotice.NoPhone"/> for a survivor that holds no phone (an e-mail-keyed account): nothing to send to.</returns>
    /// <exception cref="InvalidOperationException">the provider could not send it now — the outbox retries, and nothing was sent.</exception>
    public async Task<MergeSurvivorNotice> HandleAsync(NotifyMergeSurvivorCommand command, CancellationToken cancellationToken)
    {
        var survivor = await store.FindAsync(command.SurvivorAccountId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("identity_repair.not_a_pair");

        if (string.IsNullOrWhiteSpace(survivor.PhoneNumber) || !AccountPhoneKey.TryCreate(survivor.PhoneNumber, out var phone))
            return MergeSurvivorNotice.NoPhone;

        if (!await sms.SendAsync(new SmsMessage(phone.Value, command.Text), cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("identity_repair.merge_sms_not_sent");

        return MergeSurvivorNotice.Sent;
    }
}
