// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #9826 (D52-M5): the bank has confirmed the payment of one extension. Idempotent on the extension id — the outbox delivers at least once, so the same settlement
// arrives twice and the second finds the record and stops; a refusal of a membership that is not this tenant's is silence, not an error (the handler of a
// settlement sees every payment).
public sealed record RecordMembershipExtensionPaymentCommand(
    TenantId TenantId, MembershipId MembershipId, MembershipExtensionId ExtensionId, long AmountKopecks, DateTimeOffset PaidAt);

public sealed class RecordMembershipExtensionPaymentHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly IMembershipExtensionPaymentRepository _payments;

    public RecordMembershipExtensionPaymentHandler(IMembershipRepository memberships, IMembershipExtensionPaymentRepository payments)
    {
        _memberships = memberships;
        _payments = payments;
    }

    // True when this call recorded the payment, false when it was already recorded or the membership is not this tenant's.
    public async Task<bool> HandleAsync(RecordMembershipExtensionPaymentCommand command, CancellationToken cancellationToken)
    {
        if (await _memberships.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false) is null)
            return false;

        if (await _payments.FindAsync(command.ExtensionId, command.TenantId, cancellationToken).ConfigureAwait(false) is not null)
            return false;

        await _payments.AddAsync(
            MembershipExtensionPayment.Record(command.TenantId, command.MembershipId, command.ExtensionId, command.AmountKopecks, command.PaidAt),
            cancellationToken).ConfigureAwait(false);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
