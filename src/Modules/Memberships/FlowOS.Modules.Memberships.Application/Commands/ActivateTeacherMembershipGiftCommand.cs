// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>
/// D52-X88 (#12603) — the recipient presses «Активувати» on a gift of a teacher with no space. Anyone signed in who holds the link may, the buyer too; the teacher may not (a sale to oneself).
/// </summary>
/// <param name="ActivationDay">The calendar day the term starts on, which only the caller knows how to compute.</param>
public sealed record ActivateTeacherMembershipGiftCommand(string Code, PlatformActorId Recipient, DateOnly ActivationDay);

public sealed class ActivateTeacherMembershipGiftHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public ActivateTeacherMembershipGiftHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    /// <summary>Returns the recipient's membership. A second press by the same person answers with the one already made; a concurrent press loses with <see cref="MembershipConflict.Code"/>.</summary>
    public async Task<MembershipId> HandleAsync(ActivateTeacherMembershipGiftCommand command, CancellationToken cancellationToken)
    {
        if (!GiftCode.TryParse(command.Code, out var code))
            throw new InvalidOperationException("gift.not_found");

        var gift = await _repository.FindGiftByCodeAsync(code, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("gift.not_found");

        if (gift.State == GiftState.Activated && gift.ActivatedBy == command.Recipient && gift.ActivatedMembershipId is { } made)
            return made;

        var order = await _repository.FindGiftOrderAsync(new TeacherGiftOrderId(gift.PurchaseId), gift.Buyer, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("gift.invalid");

        var now = _time.GetUtcNow();
        var membership = order.CreateMembership(command.Recipient, command.ActivationDay, now);
        gift.Activate(command.Recipient, membership.Id, now);

        // The gift and its membership are one unit of work: the gift's row version refuses the second of two presses, and nothing of that press is stored.
        await _repository.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        if (!await _repository.TrySaveConcurrentlyAsync(gift, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(MembershipConflict.Code);

        return membership.Id;
    }
}
