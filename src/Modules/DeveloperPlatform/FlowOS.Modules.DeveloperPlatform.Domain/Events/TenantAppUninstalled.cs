// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Events;

public sealed record TenantAppUninstalled(
    AppInstallationId InstallationId, TenantId TenantId, AppRegistrationId AppId, PlatformActorId ActorId, DateTimeOffset OccurredAt);
