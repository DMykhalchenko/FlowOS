// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record WebhookDeliveryAttempted(
    WebhookDeliveryId DeliveryId, TenantId TenantId, AppInstallationId InstallationId, int Attempt, DateTimeOffset OccurredAt);
