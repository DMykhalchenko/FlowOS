// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.DeveloperPlatform.Application.Webhooks;

public sealed record WebhookRequest(string Url, TenantId TenantId, AppRegistrationId AppId, string Body);
