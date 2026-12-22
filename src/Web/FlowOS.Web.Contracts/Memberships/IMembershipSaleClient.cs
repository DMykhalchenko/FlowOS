// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Memberships;

// #8314 (D52-M4): the one fact the extension sheet needs besides the membership itself — what it was sold for.
public interface IMembershipSaleClient
{
    // The price of the completed purchase that issued the membership, in kopecks; null when the studio issued it by hand or nothing completed.
    Task<long?> GetSalePriceKopecksAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken);
}
