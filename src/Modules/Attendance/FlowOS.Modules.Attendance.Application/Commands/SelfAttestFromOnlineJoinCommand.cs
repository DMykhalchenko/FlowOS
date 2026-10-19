// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #7369 (DEC-233) — a participant opened the online class through FlowOS, which is their self-attestation.
// TenantId is null for a class with no studio (DEC-364) and only scopes the LOOKUP of the occurrence; presence,
// not tenancy, is what authorises the write (#2595) — the aggregate resolves only `Self`'s own expected part.
public sealed record SelfAttestFromOnlineJoinCommand(
    TenantId? TenantId,
    SlotId SlotId,
    TrustSubjectRef Self,
    DateTimeOffset JoinedAtUtc);

// Answers whether anything was written. Every "nothing to do" — no occurrence yet, no expected part, sealed,
// redelivered — is a quiet false: this runs under an outbox consumer, which must not throw over a state it can decline.
public sealed class SelfAttestFromOnlineJoinHandler
{
    private readonly IActOccurrenceRepository _repository;

    public SelfAttestFromOnlineJoinHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<bool> HandleAsync(SelfAttestFromOnlineJoinCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (occurrence is null || !occurrence.TrySelfAttestFromOnlineJoin(command.Self, command.JoinedAtUtc))
            return false;

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
