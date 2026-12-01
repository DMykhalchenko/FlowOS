// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>
/// D52-X39 / D52-X39c (#11551) — the recipient presses «Активувати». Anyone signed in who holds the link may, the buyer too: the name on the gift is a label, never a check. The terms are the purchase's
/// (what was paid for), the term starts on <paramref name="ActivationDay"/>.
/// </summary>
/// <param name="TenantId">The space the caller made <paramref name="ClientId"/> in; it must be the gift's, so a client of one space can never receive another's membership.</param>
/// <param name="ClientId">The recipient's client record in that space. Resolving it, and refusing a blocked client or a suspended space, is the caller's: both facts live outside this module.</param>
/// <param name="ActivationDay">The space's calendar day, which only the caller knows how to compute.</param>
public sealed record ActivateMembershipGiftCommand(string Code, TenantId TenantId, PlatformActorId Recipient, MembershipClientId ClientId, DateOnly ActivationDay);

public sealed class ActivateMembershipGiftHandler
{
    private readonly IMembershipGiftRepository _gifts;
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IMembershipRepository _memberships;
    private readonly TimeProvider _clock;

    public ActivateMembershipGiftHandler(IMembershipGiftRepository gifts, IMembershipPurchaseRepository purchases, IMembershipRepository memberships, TimeProvider clock)
    {
        _gifts = gifts;
        _purchases = purchases;
        _memberships = memberships;
        _clock = clock;
    }

    /// <summary>Returns the recipient's membership. A second press by the same person answers with the one already made; anyone else is told the gift is spent.</summary>
    public Task<MembershipId> HandleAsync(ActivateMembershipGiftCommand command, CancellationToken cancellationToken)
    {
        if (!GiftCode.TryParse(command.Code, out var code))
            throw new InvalidOperationException("gift.not_found");

        // The gift and its membership are one unit of work. The gift's row version refuses the second of two presses; the retry then reads the winner's state.
        return MembershipConflict.RunAsync(async () =>
        {
            var gift = await _gifts.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
            if (gift is null || gift.TenantId != command.TenantId)
                throw new InvalidOperationException("gift.not_found");

            if (gift.State == GiftState.Activated && gift.ActivatedBy == command.Recipient && gift.ActivatedMembershipId is { } made)
                return made;

            var purchase = await _purchases.FindAsync(new MembershipPurchaseId(gift.PurchaseId), gift.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("gift.invalid");

            var now = _clock.GetUtcNow();
            var membership = purchase.CreateMembership(command.ClientId, command.ActivationDay, now);
            gift.Activate(command.Recipient, membership.Id, now);

            await _memberships.AddAsync(membership, cancellationToken).ConfigureAwait(false);
            await _memberships.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return membership.Id;
        });
    }
}
