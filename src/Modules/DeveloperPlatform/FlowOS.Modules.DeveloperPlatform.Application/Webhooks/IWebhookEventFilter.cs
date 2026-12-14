// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.DeveloperPlatform.Application.Webhooks;

// Events a studio's apps must not see although they carry its tenant; only the host can tell, from other modules.
public interface IWebhookEventFilter
{
    Task<bool> IsHiddenAsync(TenantId tenantId, string payload, CancellationToken cancellationToken);
}
