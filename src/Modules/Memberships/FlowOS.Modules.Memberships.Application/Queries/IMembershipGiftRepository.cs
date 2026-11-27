// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>Gifts of a space's plans (D52-X39, #11551). It shares the unit of work of the purchase repository: a gift is stored by the same save that completes the purchase that paid for it.</summary>
public interface IMembershipGiftRepository
{
    Task AddAsync(MembershipGift gift, CancellationToken cancellationToken);

    /// <summary>The gift a code opens, in ANY space (D52-X39a: the code is global and is the whole credential). Everything read after it is scoped by the gift's own tenant.</summary>
    Task<MembershipGift?> FindByCodeAsync(GiftCode code, CancellationToken cancellationToken);
}
