// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public interface IStudioPublicLinkClient
{
    Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken);
}
