// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>Gifts of a space's plans (D52-X39, #11551). It shares the unit of work of the purchase repository: a gift is stored by the same save that completes the purchase that paid for it.</summary>
public interface IMembershipGiftRepository
{
    Task AddAsync(MembershipGift gift, CancellationToken cancellationToken);
}
